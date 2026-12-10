using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace CroquizadorWpf;

public sealed class CatalogPackageManifest
{
    public string Format { get; set; }="CEP-CATALOG";
    public int Version { get; set; }=1;
    public int DocumentSchemaVersion { get; set; }=7;
    public string Units { get; set; }="mm";
    public string Origin { get; set; }="Windows";
    public DateTime ExportedUtc { get; set; }=DateTime.UtcNow;
    public string ApplicationVersion { get; set; }=AppVersion.Current;
    public string CatalogSha256 { get; set; }="";
    public Dictionary<string,int> ReservedNumbers { get; set; }=[];
    public Dictionary<string,string> Photos { get; set; }=[];
}
public sealed record CatalogPackage(CatalogPackageManifest Manifest,CatalogEnvelope Catalog,IReadOnlyDictionary<string,byte[]> Photos);
public enum ImportChoice { KeepLocal,Replace,KeepBoth,Add,SkipIdentical }
public sealed class CatalogImportRow
{
    public Part Incoming { get; }
    public Part? Local { get; }
    public string Status { get; }
    public ImportChoice? Choice { get; set; }
    public IReadOnlyList<ImportChoice> Options { get; }
    public IReadOnlyList<ImportOption> DecisionOptions=>Options.Select(c=>new ImportOption(c,c switch{ImportChoice.KeepLocal=>"Conservar local · no importar esta pieza",ImportChoice.Replace=>"Sustituir la pieza local indicada",ImportChoice.KeepBoth=>"Conservar ambas · nuevo código local P-/E-",ImportChoice.Add=>"Añadir · conservar código original",_=>"Omitir · ya existe con contenido idéntico"})).ToArray();
    public CatalogImportRow(Part incoming,IReadOnlyList<Part> local)
    {
        Incoming=CatalogStore.Clone(incoming);var id=local.FirstOrDefault(p=>CatalogTransfer.Identity(p.DocumentId)==CatalogTransfer.Identity(incoming.DocumentId));var code=local.FirstOrDefault(p=>p.Code.Equals(incoming.Code,StringComparison.OrdinalIgnoreCase));Local=id??code;
        if(id is not null&&CatalogTransfer.Content(id)==CatalogTransfer.Content(incoming)){Status="Ya existe · contenido idéntico";Options=[ImportChoice.SkipIdentical];Choice=ImportChoice.SkipIdentical;}
        else if(id is null&&code is null){Status="Pieza nueva";Options=[ImportChoice.Add];Choice=ImportChoice.Add;}
        else
        {
            Status=id is not null?"Misma pieza · contenido diferente":"Mismo código · piezas diferentes";
            bool doubleConflict=id is not null&&code is not null&&CatalogTransfer.Identity(id.DocumentId)!=CatalogTransfer.Identity(code.DocumentId);
            if(doubleConflict)Status="Conflicto de identidad y código con dos piezas locales";
            Options=doubleConflict?[ImportChoice.KeepLocal,ImportChoice.KeepBoth]:[ImportChoice.KeepLocal,ImportChoice.Replace,ImportChoice.KeepBoth];
            // Never default a destructive choice. The user must resolve every conflict explicitly.
        }
    }
}
public sealed class CatalogImportPlan
{
    public CatalogEnvelope Baseline { get; }
    public CatalogPackage Package { get; }
    public List<CatalogImportRow> Rows { get; }
    public List<AssemblyImportRow> AssemblyRows { get; }
    /// <summary>Dónde ha quedado cada pieza entrante y por cuál se ha cambiado cada pieza local sustituida. Se rellenan en Build.</summary>
    public Dictionary<string,(string Id,string Code)> ImportedParts { get; }=[];
    public Dictionary<string,(string Id,string Code)> ReplacedParts { get; }=[];
    public CatalogImportPlan(CatalogEnvelope baseline,CatalogPackage package,IReadOnlyList<SprocketAssembly>? localAssemblies=null){Baseline=baseline;Package=package;AssemblyRows=(package.Catalog.Assemblies??[]).Select(a=>new AssemblyImportRow(a,localAssemblies??[])).ToList();Rows=package.Catalog.Documents.Select(p=>new CatalogImportRow(p,baseline.Documents)).ToList();}
    public (List<Part> documents,int added,int replaced,int skipped) Build()
    {
        var result=Baseline.Documents.Select(CatalogStore.Clone).ToList();foreach(var doc in result)if(doc.SchemaVersion<7)doc.SchemaVersion=7;int added=0,replaced=0,skipped=0;
        ImportedParts.Clear();ReplacedParts.Clear();int p=Baseline.LastSprocketNumber,e=Baseline.LastShaftNumber;
        foreach(var row in Rows)
        {
            if(row.Choice is not ImportChoice choice||!row.Options.Contains(choice))throw new InvalidDataException("Decide cómo resolver todos los conflictos antes de importar.");
            string key=CatalogTransfer.Identity(row.Incoming.DocumentId);
            if(choice is ImportChoice.KeepLocal or ImportChoice.SkipIdentical){skipped++;ImportedParts[key]=(row.Local!.DocumentId,row.Local.Code);continue;}
            var incoming=CatalogStore.Clone(row.Incoming);
            if(choice==ImportChoice.KeepBoth)
            {
                incoming.DocumentId=Guid.NewGuid().ToString("N");string prefix=incoming.DocumentType=="shaft"?"E":"P";
                int n=Math.Max(Math.Max(prefix=="E"?e:p,Math.Max(prefix=="E"?Package.Catalog.LastShaftNumber:Package.Catalog.LastSprocketNumber,Package.Manifest.ReservedNumbers.GetValueOrDefault(prefix))),Package.Catalog.Documents.Concat(result).Where(x=>x.Code.StartsWith(prefix+"-",StringComparison.OrdinalIgnoreCase)).Select(x=>CatalogTransfer.CodeNumber(x.Code)).DefaultIfEmpty().Max());
                do{n++;incoming.Code=$"{prefix}-{n:0000}";}while(result.Concat(Package.Catalog.Documents).Any(x=>x.Code.Equals(incoming.Code,StringComparison.OrdinalIgnoreCase)));
                if(prefix=="E")e=n;else p=n;incoming.UpdatedUtc=DateTime.UtcNow;added++;
            }
            else if(choice==ImportChoice.Replace){result.RemoveAll(x=>x.DocumentId==row.Local!.DocumentId);incoming.UpdatedUtc=DateTime.UtcNow;ReplacedParts[row.Local!.DocumentId]=(incoming.DocumentId,incoming.Code);replaced++;}
            else added++;
            ImportedParts[key]=(incoming.DocumentId,incoming.Code);result.Add(incoming);
        }
        CatalogTransfer.ValidateDocuments(result);return(result,added,replaced,skipped);
    }
}

/// <summary>Offline ZIP container: versioned JSON millimetre models + SHA256 photographs.
/// No absolute paths, executable content, synchronization or platform-specific serializer.</summary>
public static class CatalogTransfer
{
    public const string Extension=".cecatalogo";
    const long MaxPackage=512L*1024*1024,MaxJson=32L*1024*1024,MaxPhoto=32L*1024*1024;
    static readonly JsonSerializerOptions Json=new(){WriteIndented=true,IgnoreReadOnlyProperties=true,PropertyNameCaseInsensitive=false,MaxDepth=32};
    public static int CodeNumber(string code){int dash=code.IndexOf('-');return dash>0&&int.TryParse(code[(dash+1)..],out int n)?n:0;}
    public static string Identity(string id)=>Guid.TryParse(id,out var guid)?guid.ToString("N"):id;
    public static bool ValidCode(Part p)=>Regex.IsMatch(p.Code,p.DocumentType=="shaft"?@"^(E|EM)-\d{4,9}$":@"^(P|PM)-\d{4,9}$",RegexOptions.IgnoreCase)&&CodeNumber(p.Code)>0;
    public static void ValidateDocuments(IReadOnlyList<Part> docs)
    {
        if(docs.Count>10000)throw new InvalidDataException("El paquete admite hasta 10.000 piezas.");
        if(docs.Any(x=>x is null)||docs.Select(x=>Identity(x.DocumentId)).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=docs.Count||docs.Select(x=>x.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=docs.Count)throw new InvalidDataException("El catálogo contiene identidades o códigos repetidos.");
        foreach(var p in docs){if(p.SchemaVersion!=7||!Guid.TryParse(p.DocumentId,out _)||!ValidCode(p))throw new InvalidDataException("Identidad, código o versión del documento no válida: "+p.Code);GeometryCode.Validate(p);}
    }
    public static string Content(Part part){var p=CatalogStore.Clone(part);p.UpdatedUtc=default;p.DocumentId=Identity(p.DocumentId);return Hash(Encoding.UTF8.GetBytes(CatalogStore.SerializeDocument(p)));}
    public static string State(CatalogEnvelope e)=>Hash(Encoding.UTF8.GetBytes(e.LastSprocketNumber+":"+e.LastShaftNumber+"\n"+string.Join(";",e.ReservedNumbers.OrderBy(p=>p.Key).Select(p=>p.Key+":"+p.Value))+"\n"+string.Join("\n",e.Documents.OrderBy(p=>p.DocumentId,StringComparer.Ordinal).Select(CatalogStore.SerializeDocument))));
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static bool PhotoName(string name)=>Regex.IsMatch(name,@"^[0-9a-f]{64}\.(jpg|jpeg|png|bmp)$");
    public static void Export(string destination,CatalogEnvelope snapshot,IEnumerable<Part> selection,PhotoStorage? storage,IEnumerable<SprocketAssembly>? assemblies=null)
    {
        var docs=selection.Select(CatalogStore.Clone).ToList();foreach(var doc in docs)if(doc.SchemaVersion<7)doc.SchemaVersion=7;ValidateDocuments(docs);
        var manifest=new CatalogPackageManifest{ReservedNumbers=new(snapshot.ReservedNumbers)};manifest.ReservedNumbers["P"]=snapshot.LastSprocketNumber;manifest.ReservedNumbers["E"]=snapshot.LastShaftNumber;var photos=new Dictionary<string,byte[]>();long total=0;
        string Pack(string reference,string code)
        {
            if(string.IsNullOrWhiteSpace(reference))return reference;
            string path=storage?.Resolve(reference)??reference;
            if(!File.Exists(path))throw new InvalidDataException($"Falta la fotografía de {code}. Selecciónala de nuevo o quítala antes de exportar; no se ha creado un paquete incompleto.");
            if(new FileInfo(path).Length>MaxPhoto)throw new InvalidDataException("Una fotografía supera 32 MB.");
            byte[] bytes=File.ReadAllBytes(path);string ext=Path.GetExtension(path).ToLowerInvariant(),hash=Hash(bytes),name=hash+ext;
            if(!PhotoName(name))throw new InvalidDataException("Formato de fotografía no compatible.");ValidatePhoto(bytes);
            if(photos.TryAdd(name,bytes)){total+=bytes.Length;if(total>MaxPackage-MaxJson)throw new InvalidDataException("Las fotografías superan el límite del paquete (512 MB).");manifest.Photos.Add(name,hash);}return "photo:"+name;
        }
        foreach(var doc in docs)doc.PhotoPath=Pack(doc.PhotoPath,doc.Code);
        var sets=(assemblies??[]).Select(AssemblyStore.Clone).ToList();foreach(var a in sets){if(string.IsNullOrWhiteSpace(a.Photo?.Path))a.Photo=null;else a.Photo!.Path=Pack(a.Photo.Path,a.Code);}
        AssemblyTransfer.Validate(sets,manifest.Photos.Keys.ToHashSet());
        byte[] catalog=JsonSerializer.SerializeToUtf8Bytes(new CatalogEnvelope{Documents=docs,LastSprocketNumber=snapshot.LastSprocketNumber,LastShaftNumber=snapshot.LastShaftNumber,ReservedNumbers=new(manifest.ReservedNumbers),Assemblies=sets.Count==0?null:sets},Json);
        if(catalog.Length>MaxJson)throw new InvalidDataException("El catálogo supera 32 MB.");manifest.CatalogSha256=Hash(catalog);
        AtomicFile.Write(destination,s=>{using var zip=new ZipArchive(s,ZipArchiveMode.Create,true);Write(zip,"manifest.json",JsonSerializer.SerializeToUtf8Bytes(manifest,Json));Write(zip,"catalog.json",catalog);foreach(var photo in photos)Write(zip,"photos/"+photo.Key,photo.Value);});
    }
    public static CatalogPackage Read(string file)
    {
        if(new FileInfo(file).Length>MaxPackage)throw new InvalidDataException("El paquete supera el tamaño máximo (512 MB).");
        using var source=File.OpenRead(file);using var zip=new ZipArchive(source,ZipArchiveMode.Read);if(zip.Entries.Count>10002)throw new InvalidDataException("Demasiados archivos en el paquete.");
        if(zip.Entries.Select(x=>x.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=zip.Entries.Count)throw new InvalidDataException("El paquete contiene archivos duplicados.");
        byte[] manifestBytes=ReadEntry(zip,"manifest.json",1024*1024);using(var node=JsonDocument.Parse(manifestBytes))foreach(string field in new[]{"Format","Version","DocumentSchemaVersion","Units","Origin","CatalogSha256","Photos","ReservedNumbers"})if(!node.RootElement.TryGetProperty(field,out _))throw new InvalidDataException("Manifiesto incompleto: falta "+field);
        var manifest=JsonSerializer.Deserialize<CatalogPackageManifest>(manifestBytes,Json)??throw new InvalidDataException("Manifiesto vacío.");
        if(manifest.ReservedNumbers is null||manifest.Photos is null||manifest.ReservedNumbers.Any(x=>x.Key is not ("P" or "E" or "PM" or "EM")||x.Value<0||x.Value>=int.MaxValue))throw new InvalidDataException("Contadores o referencias de fotos no válidos.");
        if(manifest.Format!="CEP-CATALOG"||manifest.Version!=1||manifest.DocumentSchemaVersion!=7||manifest.Units!="mm"||manifest.Origin is not ("Windows" or "Android"))throw new InvalidDataException("Formato/versión del catálogo no compatible. Actualiza la aplicación; no se ha importado nada.");
        byte[] catalog=ReadEntry(zip,"catalog.json",MaxJson);if(Hash(catalog)!=manifest.CatalogSha256)throw new InvalidDataException("El catálogo está dañado: su comprobación de integridad no coincide.");
        using(var node=JsonDocument.Parse(catalog)){if(!node.RootElement.TryGetProperty("SchemaVersion",out var schema)||schema.GetInt32()!=7||!node.RootElement.TryGetProperty("Documents",out var documents)||documents.ValueKind!=JsonValueKind.Array||documents.GetArrayLength()>10000)throw new InvalidDataException("Estructura de catálogo no compatible.");foreach(var doc in documents.EnumerateArray())foreach(string field in new[]{"SchemaVersion","DocumentId","DocumentType","Code","Elements"})if(!doc.TryGetProperty(field,out _))throw new InvalidDataException("Documento incompleto: falta "+field);}
        var envelope=JsonSerializer.Deserialize<CatalogEnvelope>(catalog,Json)??throw new InvalidDataException("Catálogo vacío.");if(envelope.LastSprocketNumber<0||envelope.LastShaftNumber<0||envelope.ReservedNumbers is null||envelope.ReservedNumbers.Any(x=>x.Value<0||x.Key is not ("P" or "E" or "PM" or "EM")||x.Value>manifest.ReservedNumbers.GetValueOrDefault(x.Key))||envelope.LastSprocketNumber>manifest.ReservedNumbers.GetValueOrDefault("P")||envelope.LastShaftNumber>manifest.ReservedNumbers.GetValueOrDefault("E"))throw new InvalidDataException("Contadores no válidos o incoherentes con el manifiesto.");ValidateDocuments(envelope.Documents);
        var photos=new Dictionary<string,byte[]>();long total=catalog.Length;
        foreach(var photo in manifest.Photos)
        {
            if(!PhotoName(photo.Key)||photo.Value!=photo.Key[..64])throw new InvalidDataException("Nombre/referencia de foto no válida.");
            byte[] bytes=ReadEntry(zip,"photos/"+photo.Key,MaxPhoto);total+=bytes.Length;if(total>MaxPackage)throw new InvalidDataException("El paquete descomprimido supera 512 MB.");if(Hash(bytes)!=photo.Value)throw new InvalidDataException("Fotografía dañada: "+photo.Key);ValidatePhoto(bytes);photos.Add(photo.Key,bytes);
        }
        foreach(var entry in zip.Entries)if(entry.FullName is not ("manifest.json" or "catalog.json")&&!photos.ContainsKey(entry.FullName.StartsWith("photos/",StringComparison.Ordinal)?entry.FullName[7..]:""))throw new InvalidDataException("Archivo inesperado en el paquete: "+entry.FullName);
        foreach(var doc in envelope.Documents)if(doc.PhotoPath.Length>0&&(!doc.PhotoPath.StartsWith("photo:",StringComparison.Ordinal)||!photos.ContainsKey(doc.PhotoPath[6..])))throw new InvalidDataException("Falta una fotografía o contiene una ruta no portable: "+doc.Code);
        if(envelope.Assemblies is { } sets)AssemblyTransfer.Validate(sets,photos.Keys.ToHashSet());
        return new(manifest,envelope,photos);
    }
    /// <summary>Primero las piezas y después los conjuntos: si algo falla entre medias, nunca queda un conjunto sin sus piñones.</summary>
    public static (int added,int replaced,int skipped) Apply(CatalogStore store,PhotoStorage? target,CatalogImportPlan plan,AssemblyStore assemblies,string? backups,out (int Added,int Replaced,int Skipped) sets)
    {
        _=plan.Build();_=AssemblyTransfer.Merge(assemblies.Load(),plan);
        var result=Apply(store,target,plan);(int,int,int) done=default;
        InstallPhotos(target,plan.Package,plan.AssemblyRows.Where(r=>r.Choice is ImportChoice.Add or ImportChoice.Replace or ImportChoice.KeepBoth).Select(r=>r.Incoming.Photo?.Path??""));
        if(backups is not null&&File.Exists(assemblies.FilePath)&&plan.AssemblyRows.Any(r=>r.Choice==ImportChoice.Replace)){Directory.CreateDirectory(backups);File.Copy(assemblies.FilePath,Path.Combine(backups,$"conjuntos-antes-importar-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json"));}
        assemblies.Mutate(items=>{var m=AssemblyTransfer.Merge(items,plan);done=(m.Added,m.Replaced,m.Skipped);if(!m.Changed)return false;items.Clear();items.AddRange(m.Items);return true;});
        sets=done;return result;
    }
    static void InstallPhotos(PhotoStorage? target,CatalogPackage package,IEnumerable<string> references)
    {
        var wanted=references.Where(p=>p.StartsWith("photo:",StringComparison.Ordinal)).Select(p=>p[6..]).ToHashSet(StringComparer.Ordinal);
        foreach(var photo in package.Photos.Where(p=>wanted.Contains(p.Key)))
        {
            if(target is null)throw new InvalidDataException("No se ha configurado una carpeta de fotografías.");Directory.CreateDirectory(target.Folder);string destination=target.Resolve("photo:"+photo.Key);
            if(File.Exists(destination)){if(Hash(File.ReadAllBytes(destination))!=photo.Key[..64])throw new InvalidDataException("Una fotografía local está dañada. No se ha sustituido.");}
            else AtomicFile.Write(destination,s=>s.Write(photo.Value));
        }
    }
    public static (int added,int replaced,int skipped) Apply(CatalogStore store,PhotoStorage? target,CatalogImportPlan plan)
    {
        var result=plan.Build();
        bool countersChanged=plan.Package.Manifest.ReservedNumbers.Any(x=>x.Value>plan.Baseline.ReservedNumbers.GetValueOrDefault(x.Key))||plan.Package.Catalog.LastSprocketNumber>plan.Baseline.LastSprocketNumber||plan.Package.Catalog.LastShaftNumber>plan.Baseline.LastShaftNumber;
        if(result.added+result.replaced==0&&!countersChanged)return(0,0,result.skipped);
        store.CommitImport(result.documents,State(plan.Baseline),Math.Max(plan.Package.Catalog.LastSprocketNumber,plan.Package.Manifest.ReservedNumbers.GetValueOrDefault("P")),Math.Max(plan.Package.Catalog.LastShaftNumber,plan.Package.Manifest.ReservedNumbers.GetValueOrDefault("E")),plan.Package.Manifest.ReservedNumbers,()=>InstallPhotos(target,plan.Package,result.documents.Select(p=>p.PhotoPath)));return(result.added,result.replaced,result.skipped);
    }
    static void ValidatePhoto(byte[] bytes){using var s=new MemoryStream(bytes);try{var d=BitmapDecoder.Create(s,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);var f=d.Frames[0];if(f.PixelWidth>20000||f.PixelHeight>20000||(long)f.PixelWidth*f.PixelHeight>40000000)throw new InvalidDataException("Fotografía demasiado grande: máximo 40 megapíxeles.");}catch(Exception e)when(e is not InvalidDataException){throw new InvalidDataException("Fotografía no reconocible.",e);}}
    static byte[] ReadEntry(ZipArchive zip,string name,long max){var e=zip.GetEntry(name)??throw new InvalidDataException("Falta "+name);if(e.Length>max)throw new InvalidDataException(name+" supera el tamaño permitido.");using var stream=e.Open();using var result=new MemoryStream();var buffer=new byte[65536];int n;while((n=stream.Read(buffer))>0){if(result.Length+n>max)throw new InvalidDataException("Contenido descomprimido demasiado grande.");result.Write(buffer,0,n);}return result.ToArray();}
    static void Write(ZipArchive zip,string name,byte[] bytes){using var stream=zip.CreateEntry(name,CompressionLevel.Optimal).Open();stream.Write(bytes);}
}
