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

    public static async Task RunAsync(AssemblyStore store,PhotoStorage photos,IDriveRemote remote,SyncState state,SyncReport report,Func<IReadOnlySet<string>> open,CancellationToken ct)
    {
        for(int pass=0;pass<4;pass++)if(!await PassAsync(store,photos,remote,state,report,open,ct))break;
    }

    static async Task<bool> PassAsync(AssemblyStore store,PhotoStorage photos,IDriveRemote remote,SyncState state,SyncReport report,Func<IReadOnlySet<string>> open,CancellationToken ct)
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
                    var bytes=await remote.DownloadAsync(rf.Id,ct);rMd5=Md5(bytes);
                    // Dañado o guardado por una versión más nueva: no se toca ni aquí ni en Drive, para no perder lo que esta no entiende.
                    try
                    {
                        using var node=JsonDocument.Parse(bytes);
                        if(node.RootElement.TryGetProperty(TombstoneMark,out _))r=Deleted;
                        else
                        {
                            if(!node.RootElement.TryGetProperty("Nodes",out var nodes)||nodes.ValueKind!=JsonValueKind.Array||!node.RootElement.TryGetProperty("Code",out _))throw new InvalidDataException("No es un conjunto.");
                            ra=AssemblyStore.Deserialize(Encoding.UTF8.GetString(bytes));if(ra.SchemaVersion>1)throw new NotSupportedException("Versión posterior.");
                            ra.DocumentId=id;r=Hash(ra);
                        }
                    }
                    catch(Exception ex)when(ex is JsonException or NotSupportedException or InvalidDataException or InvalidOperationException or FormatException or NullReferenceException){report.Unreadable.Add(CatalogSync.FileTitle(rf.Name));continue;}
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
            if(b is null&&CatalogSync.SameInstant(ra.UpdatedUtc,la.UpdatedUtc)){pulls.Add(new(id,l,ra,r!,rf.Id,rMd5!));continue;} // el mismo, que vino por un .cecatalogo
            bool remoteNewer=ra.UpdatedUtc>=la.UpdatedUtc;if(remoteNewer&&open().Contains(CatalogSync.Key(id))){report.Waiting.Add(id);continue;}
            var older=AssemblyStore.Clone(remoteNewer?la:ra);
            if(remoteNewer)pulls.Add(new(id,l,ra,r!,rf.Id,rMd5!));else await Push(id,la,l!,rf,entry);
            older.DocumentId=Guid.NewGuid().ToString("N");older.Name=$"{older.CatalogName} (conflicto {older.UpdatedUtc.ToLocalTime():dd/MM/yyyy HH:mm})";copies.Add(older);
            report.Notices.Add($"El conjunto {la.Code} se modificó en este y en otro dispositivo. Se ha mantenido la versión más reciente y la otra queda como copia con «(conflicto …)» en el nombre.");
        }

        foreach(var a in pulls.Select(p=>p.Item).Concat(copies))if(a?.Photo is not null)await CatalogSync.DownloadPhoto(a.Photo.Path,photos,remote,remotePhotos,ct);
        if(pulls.Count==0&&copies.Count==0)return again;
        // Lo que se anota aquí solo vale si la lista llega a escribirse.
        var settled=new Dictionary<string,SyncEntry>();var news=new List<string>();var deferred=new List<string>();int down=0,gone=0;
        store.Mutate(items=>
        {
            bool changed=false;var busy=open();var reserved=state.Assemblies.Values.Select(e=>e.Code).Concat(pulls.Select(p=>p.Item?.Code??"")).ToList();
            string NewCode(){string code=AssemblyStore.NextCodeAfter(items.Select(a=>a.Code).Concat(reserved));reserved.Add(code);return code;}
            var ready=pulls.Where(pull=>
            {
                if(busy.Contains(CatalogSync.Key(pull.Id))){deferred.Add(pull.Id);return false;}
                var cur=items.FirstOrDefault(a=>a.DocumentId==pull.Id);string? now=cur is null?(state.Assemblies.TryGetValue(pull.Id,out var e)&&e.Base.Length>0?Deleted:null):Hash(cur);
                if(now==pull.ExpectedLocal)return true;again=true;return false; // se editó durante la sincronización
            }).ToList();
            // Primero se retiran todos los que cambian, para que un intercambio de códigos no parezca una repetición.
            var replaced=items.Where(a=>ready.Any(p=>p.Id==a.DocumentId)).Select(a=>a.DocumentId).ToHashSet();if(items.RemoveAll(a=>replaced.Contains(a.DocumentId))>0)changed=true;
            foreach(var pull in ready)
            {
                if(pull.Item is null){if(replaced.Contains(pull.Id))gone++;}
                else
                {
                    var incoming=pull.Item;var clash=items.FirstOrDefault(a=>a.Code.Equals(incoming.Code,StringComparison.OrdinalIgnoreCase));
                    if(clash is not null)
                    {
                        string old=clash.Code;
                        if((!state.Assemblies.ContainsKey(clash.DocumentId)||firstUpload.Contains(clash.DocumentId))&&!settled.ContainsKey(clash.DocumentId)&&!busy.Contains(CatalogSync.Key(clash.DocumentId))){clash.Code=NewCode();news.Add($"{old} ya existía en otro dispositivo con otro conjunto: el tuyo ({clash.CatalogName}) pasa a ser {clash.Code}.");}
                        else{incoming.Code=NewCode();news.Add($"{old} estaba repetido: el conjunto recibido ({incoming.CatalogName}) pasa a ser {incoming.Code}.");}
                        again=true;
                    }
                    items.Add(incoming);changed=true;down++;
                }
                settled[pull.Id]=new(){Base=pull.RemoteHash,RemoteId=pull.RemoteId,RemoteMd5=pull.RemoteMd5,Code=pull.Item?.Code??state.Assemblies.GetValueOrDefault(pull.Id)?.Code??""};
            }
            foreach(var copy in copies){copy.Code=NewCode();items.Add(copy);changed=again=true;}
            return changed;
        });
        foreach(var (id,entry) in settled)state.Assemblies[id]=entry;report.Waiting.UnionWith(deferred);report.Notices.AddRange(news);report.Downloaded+=down;report.DeletedHere+=gone;
        return again;
    }
}
