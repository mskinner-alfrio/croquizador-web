using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

namespace CroquizadorWpf;

public sealed class CatalogEnvelope
{
    public int SchemaVersion { get; set; } = 7;
    public string Application { get; set; } = "Croquizador de Ejes y Piñones";
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public int LastSprocketNumber { get; set; }
    public int LastShaftNumber { get; set; }
    public Dictionary<string,int> ReservedNumbers { get; set; }=[];
    public List<Part> Documents { get; set; } = [];
    /// <summary>Conjuntos de piñones: solo en los paquetes .cecatalogo; el catálogo local los guarda en su propio archivo.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<SprocketAssembly>? Assemblies { get; set; }
}

/// <summary>No se guarda porque en el catálogo hay algo más nuevo (o, con <paramref name="codeTaken"/>, otra pieza con ese código).</summary>
public sealed class StaleDocumentException(bool codeTaken,string message):Exception(message){public bool CodeTaken=>codeTaken;}

public sealed class CatalogStore
{
    readonly string path;
    public string FilePath => Path.GetFullPath(path);
    readonly string? backupFolder;
    readonly PhotoStorage? photos;
    public const int BackupLimit = 30;
    public string? RecoverySource { get; private set; }
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        IgnoreReadOnlyProperties = true
    };

    /// <summary>Se ha escrito un catálogo (ruta completa). Puede llegar desde otro hilo.</summary>
    public static event Action<string>? Changed;
    public CatalogStore(string path,string? backupFolder=null,PhotoStorage? photos=null) { this.path=path;this.backupFolder=backupFolder;this.photos=photos; }

    public List<Part> Load()
    {
        using var lease=Acquire();RecoverySource=null;
        if (!File.Exists(path)) {if(File.Exists(path+".bak")){var recovered=Read(path+".bak");RecoverySource=path+".bak";return recovered;}return [];}
        try { return Read(path); }
        catch(Exception primary)
        {
            if(primary is NotSupportedException)throw;
            var backup = path + ".bak";
            try{if(File.Exists(backup)){var recovered=Read(backup);RecoverySource=backup;return recovered;}}catch(Exception backupError){throw new InvalidDataException("No se pudo leer ni el catálogo ni su copia de seguridad.",new AggregateException(primary,backupError));}throw new InvalidDataException("No se pudo leer el catálogo y no existe una copia de seguridad válida.",primary);
        }
    }

    List<Part> Read(string source)
    {
        string json = File.ReadAllText(source);
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true });
        if(document.RootElement.ValueKind==JsonValueKind.Object&&document.RootElement.TryGetProperty("SchemaVersion",out var schema)&&schema.GetInt32()>7)throw new NotSupportedException("Este catálogo pertenece a una versión posterior. Actualiza la aplicación; no se ha modificado.");
        List<Part> items = document.RootElement.ValueKind == JsonValueKind.Array
            ? JsonSerializer.Deserialize<List<Part>>(json, JsonOptions) ?? []
            : JsonSerializer.Deserialize<CatalogEnvelope>(json, JsonOptions)?.Documents ?? [];
        var nodes=document.RootElement.ValueKind==JsonValueKind.Array?document.RootElement:document.RootElement.EnumerateObject().FirstOrDefault(p=>p.Name.Equals("Documents",StringComparison.OrdinalIgnoreCase)).Value;
        if(nodes.ValueKind!=JsonValueKind.Array)throw new InvalidDataException("El catálogo no contiene una lista de documentos válida.");
        if(nodes.ValueKind==JsonValueKind.Array)for(int i=0;i<Math.Min(nodes.GetArrayLength(),items.Count);i++)
        {
            bool Has(JsonElement node,string name)=>node.EnumerateObject().Any(p=>p.Name.Equals(name,StringComparison.OrdinalIgnoreCase));
            if(!Has(nodes[i],"SchemaVersion"))items[i].SchemaVersion=1;
            if(items[i].SchemaVersion>=7)continue;
            // Stable migration identities: rereading a legacy file must not invalidate an import review.
            if(!Has(nodes[i],"DocumentId")||string.IsNullOrWhiteSpace(items[i].DocumentId))items[i].DocumentId=LegacyIdentity($"document:{items[i].Code}:{i}");
            var elements=nodes[i].EnumerateObject().FirstOrDefault(p=>p.Name.Equals("Elements",StringComparison.OrdinalIgnoreCase)).Value;
            if(elements.ValueKind==JsonValueKind.Array&&items[i].Elements is not null)for(int j=0;j<Math.Min(elements.GetArrayLength(),items[i].Elements.Count);j++)if(!Has(elements[j],"Id")||string.IsNullOrWhiteSpace(items[i].Elements[j].Id))items[i].Elements[j].Id=LegacyIdentity($"element:{items[i].DocumentId}:{j}");
        }
        Normalize(items);
        return items;
    }

    public void Save(IEnumerable<Part> documents)
    {
        using var lease=Acquire();
        var list = documents.Select(Clone).ToList();
        if(photos is not null)foreach(var part in list)part.PhotoPath=photos.Import(part.PhotoPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var previous=ReadCounters();int maxP=Math.Max(previous.sprocket,MaxCode(list,"P")),maxE=Math.Max(previous.shaft,MaxCode(list,"E"));
        var envelope = new CatalogEnvelope { UpdatedUtc = DateTime.UtcNow, LastSprocketNumber=maxP, LastShaftNumber=maxE, Documents = list };
        WriteEnvelope(envelope);
    }

    void WriteEnvelope(CatalogEnvelope envelope)
    {
        var reserved=ReadReservedNumbers();foreach(var prefix in new[]{"P","E","PM","EM"})reserved[prefix]=Math.Max(Math.Max(reserved.GetValueOrDefault(prefix),envelope.ReservedNumbers.GetValueOrDefault(prefix)),envelope.Documents.Where(p=>p.Code.StartsWith(prefix+"-",StringComparison.OrdinalIgnoreCase)).Select(p=>CatalogTransfer.CodeNumber(p.Code)).DefaultIfEmpty().Max());
        reserved["P"]=Math.Max(reserved["P"],envelope.LastSprocketNumber);reserved["E"]=Math.Max(reserved["E"],envelope.LastShaftNumber);envelope.ReservedNumbers=reserved;envelope.LastSprocketNumber=reserved["P"];envelope.LastShaftNumber=reserved["E"];
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        bool readable=false;
        if(File.Exists(path))try{_=Read(path);readable=true;}catch(NotSupportedException){throw;}catch{ }
        if (readable)
        {
            AtomicFile.Write(path+".bak",s=>{using var source=File.OpenRead(path);source.CopyTo(s);});
            if(backupFolder is not null){Directory.CreateDirectory(backupFolder);File.Copy(path,Path.Combine(backupFolder,$"documents-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}.json"),false);}
        }
        var bytes=Encoding.UTF8.GetBytes(JsonSerializer.Serialize(envelope,JsonOptions));
        AtomicFile.Write(path,s=>s.Write(bytes));
        Changed?.Invoke(FilePath);
        // Only app-created snapshots are bounded. Other files and migration copies stay untouched.
        if(backupFolder is not null)foreach(var old in ListBackups().Skip(BackupLimit))
            try{Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(old,Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);}catch(IOException){ }catch(UnauthorizedAccessException){ }
    }

    public void Upsert(Part document)
    {
        using var lease=Acquire();GeometryCode.Validate(document);
        var documents = Load();
        var stored=documents.FirstOrDefault(x=>string.Equals(x.Code,document.Code,StringComparison.OrdinalIgnoreCase));
        if(documents.Any(x=>CatalogTransfer.Identity(x.DocumentId)==CatalogTransfer.Identity(document.DocumentId)&&!x.Code.Equals(document.Code,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("La misma pieza ya existe con otro código. Usa Duplicar para crear una copia con identidad y código nuevos.");
        if(stored is not null && (stored.DocumentId!=document.DocumentId || stored.UpdatedUtc>document.UpdatedUtc))
            throw new StaleDocumentException(stored.DocumentId!=document.DocumentId,"Esta pieza ya existe o se ha guardado una versión más reciente. Ábrela de nuevo desde el catálogo; no se ha sobrescrito.");
        var copy=Clone(document);copy.SchemaVersion=7;copy.UpdatedUtc=DateTime.UtcNow;
        documents.RemoveAll(x=>string.Equals(x.Code,document.Code,StringComparison.OrdinalIgnoreCase));
        documents.Add(copy);Save(documents);
        document.SchemaVersion = 7;
        document.UpdatedUtc = copy.UpdatedUtc;
    }

    /// <summary>Cambio atómico (bloqueo + lectura + escritura) para la sincronización: se guarda solo si devuelve true.</summary>
    public void Mutate(Func<List<Part>,bool> change)
    {
        using var lease=Acquire();var documents=Load();if(change(documents))Save(documents);
    }
    /// <summary>Copia de seguridad explícita (aparece en Restaurar) antes de un cambio grande, como la primera sincronización.</summary>
    public string? SaveRestorePoint()
    {
        using var lease=Acquire();if(!File.Exists(path))return null;
        string folder=backupFolder??Path.GetDirectoryName(FilePath)!;Directory.CreateDirectory(folder);
        string snapshot=Path.Combine(folder,$"documents-antes-importar-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        File.Copy(path,snapshot,false);return snapshot;
    }

    public bool Delete(string code)
    {
        using var lease=Acquire();
        var documents = Load();
        int removed = documents.RemoveAll(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
        if (removed > 0) Save(documents);
        return removed > 0;
    }

    public string NextCode(string documentType)
    {
        using var lease=Acquire();
        string prefix = documentType == "shaft" ? "E" : "P";var documents=Load();var counters=ReadCounters();int last=prefix=="E"?counters.shaft:counters.sprocket;
        int next = Math.Max(last,MaxCode(documents,prefix)) + 1;
        WriteEnvelope(new CatalogEnvelope{Documents=documents,LastSprocketNumber=prefix=="P"?next:counters.sprocket,LastShaftNumber=prefix=="E"?next:counters.shaft});
        return $"{prefix}-{next:0000}";
    }

    (int sprocket,int shaft) ReadCounters()
    {
        var numbers=ReadReservedNumbers();return(numbers.GetValueOrDefault("P"),numbers.GetValueOrDefault("E"));
    }
    Dictionary<string,int> ReadReservedNumbers()
    {
        var numbers=new Dictionary<string,int>();foreach(var source in new[]{path,path+".bak"})try{if(!File.Exists(source))continue;string json=File.ReadAllText(source);using var node=JsonDocument.Parse(json);if(node.RootElement.ValueKind!=JsonValueKind.Object)continue;var envelope=JsonSerializer.Deserialize<CatalogEnvelope>(json,JsonOptions);if(envelope is null)continue;foreach(var prefix in new[]{"P","E","PM","EM"})numbers[prefix]=Math.Max(numbers.GetValueOrDefault(prefix),envelope.ReservedNumbers?.GetValueOrDefault(prefix)??0);numbers["P"]=Math.Max(numbers.GetValueOrDefault("P"),envelope.LastSprocketNumber);numbers["E"]=Math.Max(numbers.GetValueOrDefault("E"),envelope.LastShaftNumber);}catch{}return numbers;
    }
    static int MaxCode(IEnumerable<Part> documents,string prefix)=>documents.Where(x=>x.Code.StartsWith(prefix+"-",StringComparison.OrdinalIgnoreCase)).Select(x=>int.TryParse(x.Code.AsSpan(2),out int value)?value:0).DefaultIfEmpty().Max();

    public static string SerializeDocument(Part part){foreach(var h in part.ExtraHoles)InternalThreads.NormalizeInactive(h);return JsonSerializer.Serialize(part,JsonOptions);}
    public static Part DeserializeDocument(string json){var part=JsonSerializer.Deserialize<Part>(json,JsonOptions)??new Part();using var node=JsonDocument.Parse(json);if(!node.RootElement.EnumerateObject().Any(p=>p.Name.Equals("SchemaVersion",StringComparison.OrdinalIgnoreCase)))part.SchemaVersion=1;var list=new List<Part>{part};Normalize(list);return list[0];}
    public static Part Clone(Part part) => JsonSerializer.Deserialize<Part>(SerializeDocument(part),JsonOptions)!;
    static string LegacyIdentity(string seed)=>new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("CEP-legacy:"+seed)).AsSpan(0,16)).ToString("N");

    public CatalogEnvelope Snapshot()
    {
        using var lease=Acquire();var documents=Load();var counters=ReadCounters();
        return new(){Documents=documents,LastSprocketNumber=counters.sprocket,LastShaftNumber=counters.shaft,ReservedNumbers=ReadReservedNumbers()};
    }
    public void CommitImport(IEnumerable<Part> planned,string expectedState,int importedP,int importedE,IReadOnlyDictionary<string,int> importedNumbers,Action installPhotos)
    {
        using var lease=Acquire();var before=Snapshot();
        if(CatalogTransfer.State(before)!=expectedState)throw new InvalidDataException("El catálogo cambió durante la revisión. Vuelve a importar para revisar los conflictos actuales; no se ha sustituido ninguna pieza.");
        var list=planned.Select(Clone).ToList();CatalogTransfer.ValidateDocuments(list);
        // Explicit recovery point, not subject to rolling automatic snapshot retention.
        string folder=backupFolder??Path.GetDirectoryName(FilePath)!;Directory.CreateDirectory(folder);
        string snapshot=Path.Combine(folder,$"documents-antes-importar-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        AtomicFile.Write(snapshot,s=>s.Write(JsonSerializer.SerializeToUtf8Bytes(before,JsonOptions)));
        installPhotos();
        WriteEnvelope(new(){Documents=list,LastSprocketNumber=Math.Max(Math.Max(before.LastSprocketNumber,importedP),MaxCode(list,"P")),LastShaftNumber=Math.Max(Math.Max(before.LastShaftNumber,importedE),MaxCode(list,"E")),ReservedNumbers=importedNumbers.ToDictionary(x=>x.Key,x=>x.Value)});
    }

    // Transfer one coherent recovered envelope, including all reserved prefixes.
    public void CopySnapshotTo(CatalogStore target,string recoveryPoint,Action<CatalogEnvelope> prepare)
    {
        using var originLease=Acquire();using var targetLease=target.Acquire();
        bool same=FilePath.Equals(target.FilePath,StringComparison.OrdinalIgnoreCase);
        if(!same&&(File.Exists(target.FilePath)||File.Exists(target.FilePath+".bak")))throw new InvalidDataException("El catálogo de destino contiene datos o una copia recuperable. Elige una carpeta vacía.");
        var snapshot=Snapshot();
        AtomicFile.Write(recoveryPoint,s=>s.Write(JsonSerializer.SerializeToUtf8Bytes(snapshot,JsonOptions)));
        prepare(snapshot);target.WriteEnvelope(snapshot);
    }

    public string[] ListBackups()=>backupFolder is null||!Directory.Exists(backupFolder)?[]:Directory.GetFiles(backupFolder,"documents-*.json").Where(f=>System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f),@"^documents-\d{8}-\d{6}-[0-9a-f]{8}\.json$")).OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
    public string[] ListRestorePoints()
    {
        string folder=backupFolder??Path.GetDirectoryName(FilePath)!;var explicitCopies=Directory.Exists(folder)?Directory.GetFiles(folder,"documents-antes-importar-*.json").Where(f=>System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f),@"^documents-antes-importar-\d{8}-\d{6}-[0-9a-f]{32}\.json$")):[];
        return ListBackups().Concat(explicitCopies).OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
    }
    public void RestoreBackup(string source)
    {
        using var lease=Acquire();source=Path.GetFullPath(source);
        if(!ListRestorePoints().Contains(source,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException("Selecciona una copia de este catálogo.");
        var restored=Read(source);foreach(var part in restored)GeometryCode.Validate(part);
        var counters=ReadCounters();var backupStore=new CatalogStore(source);var backup=backupStore.ReadCounters();
        foreach(var p in restored)p.UpdatedUtc=DateTime.UtcNow;
        WriteEnvelope(new CatalogEnvelope{Documents=restored,LastSprocketNumber=Math.Max(Math.Max(counters.sprocket,backup.sprocket),MaxCode(restored,"P")),LastShaftNumber=Math.Max(Math.Max(counters.shaft,backup.shaft),MaxCode(restored,"E")),ReservedNumbers=backupStore.ReadReservedNumbers()});
    }
    IDisposable Acquire()=>new CatalogLease(FilePath);
    internal static IDisposable Lease(string file)=>new CatalogLease(file);
    sealed class CatalogLease:IDisposable
    {
        readonly Mutex gate;
        public CatalogLease(string path)
        {
            string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
            gate=new Mutex(false,"Local\\CroquizadorCatalog-"+key);
            try{if(!gate.WaitOne(TimeSpan.FromSeconds(10))){gate.Dispose();throw new IOException("El catálogo está ocupado. Inténtalo de nuevo; no se ha modificado.");}}catch(AbandonedMutexException){ }
        }
        public void Dispose(){gate.ReleaseMutex();gate.Dispose();}
    }

    static void Normalize(List<Part> documents)
    {
        int nextP = 1, nextE = 1;
        foreach (var part in documents)
        {
            if(part.SchemaVersion>7)throw new NotSupportedException("La pieza pertenece a una versión posterior no compatible.");
            bool legacy=part.SchemaVersion<7;
            part.SchemaVersion = Math.Max(1, part.SchemaVersion);
            if(part.Elements?.Any(e=>e.FlatEnabled||e.ExternalThread)==true)part.SchemaVersion=Math.Max(5,part.SchemaVersion);
            if(part.Elements?.Any(e=>e.ThreadLeftHand)==true)part.SchemaVersion=Math.Max(6,part.SchemaVersion);
            if(string.IsNullOrWhiteSpace(part.DocumentId))part.DocumentId=Guid.NewGuid().ToString("N");
            if (string.IsNullOrWhiteSpace(part.DocumentType)) part.DocumentType = "sprocket";
            if (string.IsNullOrWhiteSpace(part.Code)) part.Code = part.DocumentType == "shaft" ? $"E-{nextE++:0000}" : $"P-{nextP++:0000}";
            part.Elements ??= new ObservableCollection<AxialElement>();
            part.SetScrews ??= new ObservableCollection<SetScrew>();
            part.ExtraHoles ??= new ObservableCollection<ExtraHole>();
            part.Recesses ??= new ObservableCollection<Recess>();
            part.ShaftKeyways ??= new ObservableCollection<ShaftKeyway>();
            part.Edges ??= [];
            part.Grooves ??= [];
            foreach (var element in part.Elements) if (string.IsNullOrWhiteSpace(element.Id)) element.Id = Guid.NewGuid().ToString("N");
            if(!legacy)continue;
            var bodies = part.Elements.Where(x => x.Type == "body").ToList();
            foreach (var screw in part.SetScrews)
            {
                if (part.Elements.All(x => x.Id != screw.ElementId) && bodies.FirstOrDefault() is { } fallback)
                {
                    double cursor = 0; var target = fallback;
                    foreach (var element in part.Elements)
                    {
                        if (element.Type == "body" && screw.Axial >= cursor && screw.Axial <= cursor + element.Length) { target = element; screw.LocalAxial = Math.Clamp(screw.Axial - cursor, 0, element.Length); break; }
                        cursor += element.AxialLength;
                    }
                    screw.ElementId = target.Id;
                    if (screw.LocalAxial <= 0) screw.LocalAxial = Math.Min(5, target.Length / 2);
                }
            }
            foreach (var hole in part.ExtraHoles)
            {
                if (part.Elements.All(x => x.Id != hole.ElementId) && (part.Elements.FirstOrDefault(x => x.Type == "crown") ?? bodies.FirstOrDefault()) is { } fallback) hole.ElementId = fallback.Id;
                if (hole.Direction is "Radial" or "Axial pasante" || string.IsNullOrWhiteSpace(hole.Direction)) hole.Direction = hole.Side.StartsWith("Der", StringComparison.OrdinalIgnoreCase) ? "Cara derecha" : "Cara izquierda";
                var element = part.Elements.FirstOrDefault(x => x.Id == hole.ElementId);
                if (hole.Depth <= 0 && element is not null) hole.Depth = Math.Min(5, element.AxialLength / 2);
            }
            foreach(var keyway in part.ShaftKeyways)if(part.Elements.All(x=>x.Id!=keyway.ElementId)&&bodies.FirstOrDefault(x=>x.Section=="round") is { } fallback){keyway.ElementId=fallback.Id;keyway.LocalAxial=Math.Clamp(keyway.LocalAxial,0,Math.Max(0,fallback.Length-keyway.Length));}
        }
    }
}

public sealed record NormalizedCatalogItem(string Family, string Reference, string Description);
