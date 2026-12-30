using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CroquizadorWpf;

// Sincronización del catálogo con una carpeta remota (Google Drive). La copia local sigue siendo
// la de trabajo; la remota es el punto de encuentro entre dispositivos. Un archivo por pieza
// (clave = DocumentId) y las fotos por su nombre de contenido. Los borrados viajan como marca
// dentro del archivo de la pieza, para que lleguen a los demás dispositivos.

/// <summary>Archivo de la carpeta remota. Kind: "pieza" o "foto"; Key: DocumentId o nombre de la foto.</summary>
public sealed record RemoteFile(string Id,string Name,string Kind,string Key,string? Md5);

public interface IDriveRemote
{
    Task<List<RemoteFile>> ListAsync(CancellationToken ct);
    Task<byte[]> DownloadAsync(string id,CancellationToken ct);
    Task<RemoteFile> UploadAsync(string? existingId,string name,string kind,string key,byte[] content,string mime,CancellationToken ct);
}

public sealed class SyncEntry
{
    /// <summary>Huella del contenido común en la última sincronización ("BORRADA" si se borró).</summary>
    public string Base { get; set; }="";
    public string? RemoteId { get; set; }
    public string? RemoteMd5 { get; set; }
    public string Code { get; set; }="";
}

public sealed class SyncState
{
    public int Version { get; set; }=1;
    public string Account { get; set; }="";
    public DateTime? LastSyncUtc { get; set; }
    public Dictionary<string,SyncEntry> Documents { get; set; }=[];
    public Dictionary<string,SyncEntry> Assemblies { get; set; }=[];
    public static SyncState Load(string file)
    {
        try{if(File.Exists(file))return JsonSerializer.Deserialize<SyncState>(File.ReadAllText(file))??new();}catch(JsonException){}catch(IOException){}
        return new();
    }
    public void Save(string file)=>AtomicFile.Write(file,s=>s.Write(JsonSerializer.SerializeToUtf8Bytes(this,new JsonSerializerOptions{WriteIndented=true})));
}

public sealed class SyncReport
{
    public int Uploaded,Downloaded,DeletedHere,DeletedThere;
    public List<string> Notices { get; }=[];
    /// <summary>Cambios que esperan a que se cierre lo que está abierto, y archivos que esta versión no entiende (siguen intactos en Drive).</summary>
    public HashSet<string> Waiting { get; }=[];
    public SortedSet<string> Unreadable { get; }=[];
    public bool LocalChanged=>Downloaded+DeletedHere>0||Notices.Count>0;
    public string Summary()
    {
        var parts=new List<string>();
        if(Downloaded>0)parts.Add($"{Downloaded} recibida(s)");if(Uploaded>0)parts.Add($"{Uploaded} enviada(s)");
        if(DeletedHere+DeletedThere>0)parts.Add($"{DeletedHere+DeletedThere} borrado(s)");
        if(Waiting.Count>0)parts.Add($"{Waiting.Count} en espera");if(Unreadable.Count>0)parts.Add($"{Unreadable.Count} sin poder leer");
        return parts.Count==0?"sin cambios":string.Join(", ",parts);
    }
}

public static class CatalogSync
{
    public const string Deleted="BORRADA";
    const string TombstoneMark="CroquizadorPiezaBorrada";

    public static string Hash(Part part)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(CatalogStore.SerializeDocument(CatalogStore.Clone(part))))).ToLowerInvariant();
    /// <summary>Identidad sin guiones ni mayúsculas, para comparar con lo que está abierto.</summary>
    public static string Key(string id)=>id.Replace("-","").ToLowerInvariant();
    internal static string FileTitle(string name)=>name.EndsWith(".json",StringComparison.OrdinalIgnoreCase)?name[..^5]:name;
    internal static bool SameInstant(DateTime a,DateTime b)=>Math.Abs((a-b).TotalMilliseconds)<1;
    static string Md5(byte[] bytes)=>Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();

    public static async Task<SyncReport> RunAsync(CatalogStore store,PhotoStorage photos,IDriveRemote remote,SyncState state,CancellationToken ct=default,AssemblyStore? assemblies=null,Func<IReadOnlySet<string>>? open=null)
    {
        open??=()=>new HashSet<string>();
        var report=new SyncReport();
        // Una pasada puede dejar trabajo para la siguiente (copias de conflicto, renumeraciones).
        for(int pass=0;pass<4;pass++)if(!await PassAsync(store,photos,remote,state,report,open,ct))break;
        if(assemblies is not null)await AssemblySync.RunAsync(assemblies,photos,remote,state,report,open,ct);
        state.LastSyncUtc=DateTime.UtcNow;return report;
    }

    internal static async Task UploadPhoto(string reference,PhotoStorage photos,IDriveRemote remote,Dictionary<string,string> remotePhotos,CancellationToken ct)
    {
        if(!reference.StartsWith("photo:",StringComparison.Ordinal))return;string name=reference[6..];if(remotePhotos.ContainsKey(name))return;
        string file;try{file=photos.Resolve(reference);}catch(InvalidDataException){return;}if(!File.Exists(file))return;
        string mime=Path.GetExtension(name).ToLowerInvariant() switch{".png"=>"image/png",".bmp"=>"image/bmp",_=>"image/jpeg"};
        var up=await remote.UploadAsync(null,name,"foto",name,await File.ReadAllBytesAsync(file,ct),mime,ct);remotePhotos[name]=up.Id;
    }
    internal static async Task DownloadPhoto(string reference,PhotoStorage photos,IDriveRemote remote,Dictionary<string,string> remotePhotos,CancellationToken ct)
    {
        if(!reference.StartsWith("photo:",StringComparison.Ordinal))return;string name=reference[6..];string target;
        try{target=photos.Resolve(reference);}catch(InvalidDataException){return;}
        if(File.Exists(target)||!remotePhotos.TryGetValue(name,out var photoId))return;
        var bytes=await remote.DownloadAsync(photoId,ct);
        if(name.Length>64&&Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()!=name[..64])return;
        Directory.CreateDirectory(photos.Folder);AtomicFile.Write(target,s=>s.Write(bytes));
    }

    sealed record Pull(string Id,string? ExpectedLocal,Part? Part,string RemoteHash,string RemoteId,string RemoteMd5);

    static async Task<bool> PassAsync(CatalogStore store,PhotoStorage photos,IDriveRemote remote,SyncState state,SyncReport report,Func<IReadOnlySet<string>> open,CancellationToken ct)
    {
        var local=store.Load();
        var localById=local.GroupBy(p=>p.DocumentId).ToDictionary(g=>g.Key,g=>g.First());
        var files=await remote.ListAsync(ct);
        var remotePieces=files.Where(f=>f.Kind=="pieza").GroupBy(f=>f.Key).ToDictionary(g=>g.Key,g=>g.First());
        var remotePhotos=files.Where(f=>f.Kind=="foto").GroupBy(f=>f.Key).ToDictionary(g=>g.Key,g=>g.First().Id);
        var pulls=new List<Pull>();var copies=new List<Part>();bool again=false;var firstUpload=new HashSet<string>();

        async Task Push(string id,Part? part,string localHash,RemoteFile? existing,SyncEntry? entry)
        {
            if(part is null&&existing is null){state.Documents.Remove(id);return;}
            byte[] bytes;string name;string code=part?.Code??entry?.Code??"";
            if(part is null){bytes=JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string,object>{[TombstoneMark]=true,["DocumentId"]=id,["Code"]=code,["DeletedUtc"]=DateTime.UtcNow});name=$"{code} (borrada).json";report.DeletedThere++;}
            else{await UploadPhoto(part.PhotoPath,photos,remote,remotePhotos,ct);bytes=Encoding.UTF8.GetBytes(CatalogStore.SerializeDocument(CatalogStore.Clone(part)));name=$"{code}.json";report.Uploaded++;}
            if(existing is null&&entry is null)firstUpload.Add(id);
            var up=await remote.UploadAsync(existing?.Id,name,"pieza",id,bytes,"application/json",ct);
            state.Documents[id]=new(){Base=localHash,RemoteId=up.Id,RemoteMd5=Md5(bytes),Code=code};
        }

        foreach(string id in localById.Keys.Union(remotePieces.Keys).Union(state.Documents.Keys).ToList())
        {
            state.Documents.TryGetValue(id,out var entry);string? b=entry?.Base;
            localById.TryGetValue(id,out var lp);string? l=lp is null?(b is null?null:Deleted):Hash(lp);
            remotePieces.TryGetValue(id,out var rf);string? r=null;Part? rp=null;string? rMd5=null;
            if(rf is not null)
            {
                if(entry is not null&&rf.Md5 is not null&&rf.Md5==entry.RemoteMd5){r=b;rMd5=rf.Md5;}
                else
                {
                    var bytes=await remote.DownloadAsync(rf.Id,ct);rMd5=Md5(bytes);
                    // Dañado o guardado por una versión más nueva: no se toca ni aquí ni en Drive, y las demás piezas siguen.
                    try
                    {
                        using var node=JsonDocument.Parse(bytes);
                        if(node.RootElement.TryGetProperty(TombstoneMark,out _))r=Deleted;
                        else
                        {
                            if(!node.RootElement.TryGetProperty("Elements",out var elements)||elements.ValueKind!=JsonValueKind.Array||elements.GetArrayLength()==0||!node.RootElement.TryGetProperty("Code",out _))throw new InvalidDataException("No es una pieza.");
                            rp=CatalogStore.DeserializeDocument(Encoding.UTF8.GetString(bytes));rp.DocumentId=id;r=Hash(rp);
                        }
                    }
                    catch(Exception ex)when(ex is JsonException or NotSupportedException or InvalidDataException or InvalidOperationException or FormatException or NullReferenceException){report.Unreadable.Add(FileTitle(rf.Name));continue;}
                }
            }
            if(l==r)
            {
                if(l is null){state.Documents.Remove(id);continue;}
                state.Documents[id]=new(){Base=l,RemoteId=rf?.Id??entry?.RemoteId,RemoteMd5=rMd5??entry?.RemoteMd5,Code=lp?.Code??rp?.Code??entry?.Code??""};continue;
            }
            // Remoto sin cambios (o desaparecido de la carpeta): manda lo local.
            if(r==b||rf is null){await Push(id,lp,l!,rf,entry);continue;}
            // Local sin cambios: se recibe lo remoto.
            if(l==b){pulls.Add(new(id,l,rp,r!,rf.Id,rMd5!));continue;}
            // Cambiada en los dos lados.
            if(l==Deleted){pulls.Add(new(id,l,rp,r!,rf.Id,rMd5!));report.Notices.Add($"{rp?.Code} se borró aquí pero se modificó en otro dispositivo: se ha conservado la versión modificada.");continue;}
            if(r==Deleted){await Push(id,lp,l!,rf,entry);report.Notices.Add($"{lp!.Code} se borró en otro dispositivo pero se modificó aquí: se ha conservado la versión modificada.");continue;}
            if(rp is null||lp is null)continue;
            // Primera vez y guardada en el mismo instante: es la misma, que vino por un .cecatalogo. No hay nada que duplicar.
            if(b is null&&SameInstant(rp.UpdatedUtc,lp.UpdatedUtc)){pulls.Add(new(id,l,rp,r!,rf.Id,rMd5!));continue;}
            bool remoteNewer=rp.UpdatedUtc>=lp.UpdatedUtc;if(remoteNewer&&open().Contains(Key(id))){report.Waiting.Add(id);continue;}
            var older=CatalogStore.Clone(remoteNewer?lp:rp);
            if(remoteNewer)pulls.Add(new(id,l,rp,r!,rf.Id,rMd5!));else await Push(id,lp,l!,rf,entry);
            older.DocumentId=Guid.NewGuid().ToString("N");older.Name=$"{older.NameOrFallback()} (conflicto {older.UpdatedUtc.ToLocalTime():dd/MM/yyyy HH:mm})";
            copies.Add(older);report.Notices.Add($"{lp.Code} se modificó en este y en otro dispositivo. Se ha mantenido la versión más reciente y la otra queda como copia con «(conflicto …)» en el nombre.");
        }

        // Fotos que faltan aquí.
        foreach(var part in pulls.Select(p=>p.Part).Concat(copies).OfType<Part>())await DownloadPhoto(part.PhotoPath,photos,remote,remotePhotos,ct);

        if(pulls.Count==0&&copies.Count==0)return again;
        // Lo que se anota aquí solo vale si el catálogo llega a escribirse.
        var settled=new Dictionary<string,SyncEntry>();var news=new List<string>();var deferred=new List<string>();int down=0,gone=0;
        store.Mutate(docs=>
        {
            bool changed=false;var busy=open();
            var taken=new HashSet<string>(docs.Select(d=>d.Code).Concat(state.Documents.Values.Select(e=>e.Code)).Concat(pulls.Select(p=>p.Part?.Code??"")),StringComparer.OrdinalIgnoreCase);
            string NewCode(Part part)
            {
                int dash=part.Code.IndexOf('-');string prefix=dash>0?part.Code[..dash]:part.DocumentType=="shaft"?"E":"P";
                int n=taken.Where(c=>c.StartsWith(prefix+"-",StringComparison.OrdinalIgnoreCase)).Select(CatalogTransfer.CodeNumber).DefaultIfEmpty().Max();
                if(prefix is "P" or "E")n=Math.Max(n,CatalogTransfer.CodeNumber(store.NextCode(prefix=="E"?"shaft":"sprocket"))-1);
                string code=$"{prefix}-{n+1:0000}";taken.Add(code);return code;
            }
            var ready=pulls.Where(pull=>
            {
                if(busy.Contains(Key(pull.Id))){deferred.Add(pull.Id);return false;}
                var cur=docs.FirstOrDefault(d=>d.DocumentId==pull.Id);
                string? now=cur is null?(state.Documents.TryGetValue(pull.Id,out var e)&&e.Base.Length>0?Deleted:null):Hash(cur);
                if(now==pull.ExpectedLocal)return true;again=true;return false;// se editó durante la sincronización: en la siguiente pasada
            }).ToList();
            // Primero se retiran todas las que cambian, para que un intercambio de códigos no parezca una repetición.
            var replaced=docs.Where(d=>ready.Any(p=>p.Id==d.DocumentId)).Select(d=>d.DocumentId).ToHashSet();if(docs.RemoveAll(d=>replaced.Contains(d.DocumentId))>0)changed=true;
            foreach(var pull in ready)
            {
                if(pull.Part is null){if(replaced.Contains(pull.Id))gone++;}
                else
                {
                    var incoming=pull.Part;var clash=docs.FirstOrDefault(d=>d.Code.Equals(incoming.Code,StringComparison.OrdinalIgnoreCase));
                    if(clash is not null)
                    {
                        // Mismo código creado en dos dispositivos sin conexión: se renumera la que aún no estaba en Drive.
                        string old=clash.Code;
                        if((!state.Documents.ContainsKey(clash.DocumentId)||firstUpload.Contains(clash.DocumentId))&&!settled.ContainsKey(clash.DocumentId)&&!busy.Contains(Key(clash.DocumentId))){clash.Code=NewCode(clash);news.Add($"{old} ya existía en otro dispositivo con otra pieza: la tuya ({clash.NameOrFallback()}) pasa a ser {clash.Code}.");}
                        else{incoming.Code=NewCode(incoming);news.Add($"{old} estaba repetido: la pieza recibida ({incoming.NameOrFallback()}) pasa a ser {incoming.Code}.");}
                        again=true;
                    }
                    docs.Add(incoming);changed=true;down++;
                }
                settled[pull.Id]=new(){Base=pull.RemoteHash,RemoteId=pull.RemoteId,RemoteMd5=pull.RemoteMd5,Code=pull.Part?.Code??state.Documents.GetValueOrDefault(pull.Id)?.Code??""};
            }
            foreach(var copy in copies){copy.Code=NewCode(copy);docs.Add(copy);changed=true;again=true;}
            return changed;
        });
        foreach(var (id,entry) in settled)state.Documents[id]=entry;report.Waiting.UnionWith(deferred);report.Notices.AddRange(news);report.Downloaded+=down;report.DeletedHere+=gone;
        return again;
    }
}
