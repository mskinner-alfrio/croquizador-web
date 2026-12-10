using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CroquizadorWpf;

/// <summary>Conjuntos de piñones en Google Drive: un archivo por conjunto (tipo «conjunto»), con las mismas reglas
/// que las piezas. Van detrás de ellas para que, al llegar un conjunto, sus piñones ya estén en el catálogo.</summary>
public static class AssemblySync
{
    const string Kind="conjunto",TombstoneMark="CroquizadorConjuntoBorrado",Deleted=CatalogSync.Deleted;
    public static string Hash(SprocketAssembly a)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AssemblyStore.Serialize(a)))).ToLowerInvariant();
    static string Md5(byte[] bytes)=>Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();
    sealed record Pull(string Id,string? ExpectedLocal,SprocketAssembly? Item,string RemoteHash,string RemoteId,string RemoteMd5);

    public static async Task RunAsync(AssemblyStore store,PhotoStorage photos,IDriveRemote remote,SyncState state,SyncReport report,CancellationToken ct)
    {
        for(int pass=0;pass<4;pass++)if(!await PassAsync(store,photos,remote,state,report,ct))break;
    }

    static async Task<bool> PassAsync(AssemblyStore store,PhotoStorage photos,IDriveRemote remote,SyncState state,SyncReport report,CancellationToken ct)
    {
        var localById=store.Load().GroupBy(a=>a.DocumentId).ToDictionary(g=>g.Key,g=>g.First());var files=await remote.ListAsync(ct);
        var remoteById=files.Where(f=>f.Kind==Kind).GroupBy(f=>f.Key).ToDictionary(g=>g.Key,g=>g.First());
        var remotePhotos=files.Where(f=>f.Kind=="foto").GroupBy(f=>f.Key).ToDictionary(g=>g.Key,g=>g.First().Id);
        var pulls=new List<Pull>();var copies=new List<SprocketAssembly>();var firstUpload=new HashSet<string>();bool again=false;

        async Task Push(string id,SprocketAssembly? item,string localHash,RemoteFile? existing,SyncEntry? entry)
        {
            if(item is null&&existing is null){state.Assemblies.Remove(id);return;}
            byte[] bytes;string code=item?.Code??entry?.Code??"",name;
            if(item is null){bytes=JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string,object>{[TombstoneMark]=true,["DocumentId"]=id,["Code"]=code,["DeletedUtc"]=DateTime.UtcNow});name=$"{code} (borrado).json";report.DeletedThere++;}
            else{if(item.Photo is not null)await CatalogSync.UploadPhoto(item.Photo.Path,photos,remote,remotePhotos,ct);bytes=Encoding.UTF8.GetBytes(AssemblyStore.Serialize(item));name=$"{code}.json";report.Uploaded++;}
            if(existing is null&&entry is null)firstUpload.Add(id);
            var up=await remote.UploadAsync(existing?.Id,name,Kind,id,bytes,"application/json",ct);state.Assemblies[id]=new(){Base=localHash,RemoteId=up.Id,RemoteMd5=Md5(bytes),Code=code};
        }

        foreach(string id in localById.Keys.Union(remoteById.Keys).Union(state.Assemblies.Keys).ToList())
        {
            state.Assemblies.TryGetValue(id,out var entry);string? b=entry?.Base;
            localById.TryGetValue(id,out var la);string? l=la is null?(b is null?null:Deleted):Hash(la);
            remoteById.TryGetValue(id,out var rf);string? r=null;SprocketAssembly? ra=null;string? rMd5=null;
            if(rf is not null)
            {
                if(entry is not null&&rf.Md5 is not null&&rf.Md5==entry.RemoteMd5){r=b;rMd5=rf.Md5;}
                else
                {
                    var bytes=await remote.DownloadAsync(rf.Id,ct);rMd5=Md5(bytes);using var node=JsonDocument.Parse(bytes);
                    if(node.RootElement.TryGetProperty(TombstoneMark,out _))r=Deleted;
                    else
                    {
                        ra=AssemblyStore.Deserialize(Encoding.UTF8.GetString(bytes));
                        // Guardado por una versión más nueva: no se toca ni aquí ni en Drive, para no perder lo que esta no entiende.
                        if(ra.SchemaVersion>1)continue;
                        ra.DocumentId=id;r=Hash(ra);
                    }
                }
            }
            if(l==r)
            {
                if(l is null){state.Assemblies.Remove(id);continue;}
                state.Assemblies[id]=new(){Base=l,RemoteId=rf?.Id??entry?.RemoteId,RemoteMd5=rMd5??entry?.RemoteMd5,Code=la?.Code??ra?.Code??entry?.Code??""};continue;
            }
            if(r==b||rf is null){await Push(id,la,l!,rf,entry);continue;}
            if(l==b||l==Deleted)
            {
                pulls.Add(new(id,l,ra,r!,rf.Id,rMd5!));
                if(l!=b)report.Notices.Add($"{ra?.Code} se borró aquí pero se modificó en otro dispositivo: se ha conservado la versión modificada.");continue;
            }
            if(r==Deleted){await Push(id,la,l!,rf,entry);report.Notices.Add($"{la!.Code} se borró en otro dispositivo pero se modificó aquí: se ha conservado la versión modificada.");continue;}
            if(ra is null||la is null)continue;
            bool remoteNewer=ra.UpdatedUtc>=la.UpdatedUtc;var older=AssemblyStore.Clone(remoteNewer?la:ra);
            if(remoteNewer)pulls.Add(new(id,l,ra,r!,rf.Id,rMd5!));else await Push(id,la,l!,rf,entry);
            older.DocumentId=Guid.NewGuid().ToString("N");older.Name=$"{older.CatalogName} (conflicto {older.UpdatedUtc.ToLocalTime():dd/MM/yyyy HH:mm})";copies.Add(older);
            report.Notices.Add($"El conjunto {la.Code} se modificó en este y en otro dispositivo. Se ha mantenido la versión más reciente y la otra queda como copia con «(conflicto …)» en el nombre.");
        }

        foreach(var a in pulls.Select(p=>p.Item).Concat(copies))if(a?.Photo is not null)await CatalogSync.DownloadPhoto(a.Photo.Path,photos,remote,remotePhotos,ct);
        if(pulls.Count==0&&copies.Count==0)return again;
        store.Mutate(items=>
        {
            bool changed=false;var reserved=state.Assemblies.Values.Select(e=>e.Code).Concat(pulls.Select(p=>p.Item?.Code??"")).ToList();
            string NewCode(){string code=AssemblyStore.NextCodeAfter(items.Select(a=>a.Code).Concat(reserved));reserved.Add(code);return code;}
            foreach(var pull in pulls)
            {
                var cur=items.FirstOrDefault(a=>a.DocumentId==pull.Id);string? now=cur is null?(state.Assemblies.TryGetValue(pull.Id,out var e)&&e.Base.Length>0?Deleted:null):Hash(cur);
                if(now!=pull.ExpectedLocal){again=true;continue;} // se editó durante la sincronización
                if(cur is not null){items.Remove(cur);changed=true;}
                if(pull.Item is null){if(cur is not null)report.DeletedHere++;}
                else
                {
                    var incoming=pull.Item;var clash=items.FirstOrDefault(a=>a.Code.Equals(incoming.Code,StringComparison.OrdinalIgnoreCase));
                    if(clash is not null)
                    {
                        string old=clash.Code;
                        if(!state.Assemblies.ContainsKey(clash.DocumentId)||firstUpload.Contains(clash.DocumentId)){clash.Code=NewCode();report.Notices.Add($"{old} ya existía en otro dispositivo con otro conjunto: el tuyo ({clash.CatalogName}) pasa a ser {clash.Code}.");}
                        else{incoming.Code=NewCode();report.Notices.Add($"{old} estaba repetido: el conjunto recibido ({incoming.CatalogName}) pasa a ser {incoming.Code}.");}
                        again=true;
                    }
                    items.Add(incoming);changed=true;report.Downloaded++;
                }
                state.Assemblies[pull.Id]=new(){Base=pull.RemoteHash,RemoteId=pull.RemoteId,RemoteMd5=pull.RemoteMd5,Code=pull.Item?.Code??state.Assemblies.GetValueOrDefault(pull.Id)?.Code??""};
            }
            foreach(var copy in copies){copy.Code=NewCode();items.Add(copy);changed=again=true;}
            return changed;
        });
        return again;
    }
}
