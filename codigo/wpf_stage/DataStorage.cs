using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace CroquizadorWpf;

public sealed class StoragePaths
{
    public int Version { get; set; }=1;
    public string Root { get; set; }="";
    public string Catalog { get; set; }="";
    public string Photos { get; set; }="";
    public string Plans { get; set; }="";
    public string Backups { get; set; }="";
    public string CatalogFile=>Path.Combine(Catalog,"documents.json");
    public static StoragePaths Under(string root)=>new(){Root=root,Catalog=Path.Combine(root,"Catalogo"),Photos=Path.Combine(root,"Fotos"),Plans=Path.Combine(root,"Planos"),Backups=Path.Combine(root,"Copias de seguridad")};
    public StoragePaths Copy()=>new(){Version=Version,Root=Root,Catalog=Catalog,Photos=Photos,Plans=Plans,Backups=Backups};
    public void Normalize()
    {
        if(Version!=1)throw new InvalidDataException("La configuración de rutas pertenece a una versión no compatible.");
        string Full(string value){if(string.IsNullOrWhiteSpace(value)||!Path.IsPathFullyQualified(value))throw new InvalidDataException("Selecciona rutas absolutas para todas las carpetas.");return Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;}
        Root=Full(Root);Catalog=Full(Catalog);Photos=Full(Photos);Plans=Full(Plans);Backups=Full(Backups);
    }
    public void EnsureWritable()
    {
        Normalize();foreach(string folder in new[]{Root,Catalog,Photos,Plans,Backups}.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Directory.CreateDirectory(folder);string probe=Path.Combine(folder,".croquizador-test-"+Guid.NewGuid().ToString("N"));
            try{using var stream=new FileStream(probe,FileMode.CreateNew,FileAccess.Write,FileShare.None);stream.WriteByte(0);}finally{if(File.Exists(probe))File.Delete(probe);}
        }
    }
}

public sealed class PhotoStorage
{
    const string Prefix="photo:";
    public string Folder { get; }
    public PhotoStorage(string folder)=>Folder=Path.GetFullPath(folder);
    public string Resolve(string reference)
    {
        if(!reference.StartsWith(Prefix,StringComparison.Ordinal))return reference;
        string name=reference[Prefix.Length..];if(name.Length==0||Path.GetFileName(name)!=name||name.Contains(':')||name is "." or "..")throw new InvalidDataException("Referencia de fotografía no válida.");return Path.Combine(Folder,name);
    }
    public string Import(string source)
    {
        if(string.IsNullOrWhiteSpace(source))return "";string path=Resolve(source);if(!File.Exists(path))return source;
        string ext=Path.GetExtension(path).ToLowerInvariant();if(ext is not (".jpg" or ".jpeg" or ".png" or ".bmp"))throw new InvalidDataException("Formato de fotografía no compatible.");
        using var stream=File.OpenRead(path);string name=Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant()+ext;Directory.CreateDirectory(Folder);string target=Path.Combine(Folder,name);
        if(!File.Exists(target))File.Copy(path,target,false);else{using var stored=File.OpenRead(target);if(Convert.ToHexString(SHA256.HashData(stored)).ToLowerInvariant()!=name[..64])throw new InvalidDataException("La fotografía almacenada está dañada. No se ha sustituido el archivo existente.");}return Prefix+name;
    }
}

/// <summary>Changing paths copies data; originals remain recoverable. No shared/network service.</summary>
public sealed class DataStorageService
{
    readonly string settingsFile,defaultRoot,legacyFile;
    public StoragePaths Paths { get; private set; }
    public string? InitializationNotice { get; private set; }
    public PhotoStorage Photos=>new(Paths.Photos);
    public CatalogStore Store()=>new(Paths.CatalogFile,Paths.Backups,Photos);
    public DataStorageService(string settingsFile,string defaultRoot,string legacyFile,bool loadExisting=true)
    {
        this.settingsFile=Path.GetFullPath(settingsFile);this.defaultRoot=Path.GetFullPath(defaultRoot);this.legacyFile=Path.GetFullPath(legacyFile);
        StoragePaths ReadSettings(string file){var p=JsonSerializer.Deserialize<StoragePaths>(File.ReadAllText(file))??throw new InvalidDataException("Configuración de rutas vacía.");p.Normalize();return p;}
        if(loadExisting&&(File.Exists(this.settingsFile)||File.Exists(this.settingsFile+".bak")))
        {
            try{Paths=ReadSettings(this.settingsFile);}
            catch(Exception primary){try{Paths=ReadSettings(this.settingsFile+".bak");InitializationNotice="Se han recuperado las rutas desde la copia válida de configuración. Tus carpetas de datos no han cambiado.";}catch(Exception backup){throw new InvalidDataException("No se pueden recuperar las rutas. Revisa la configuración antes de guardar; no se ha creado un catálogo vacío.",new AggregateException(primary,backup));}}
        }
        else Paths=StoragePaths.Under(this.defaultRoot);Paths.Normalize();
    }
    public static DataStorageService CreateDefault(bool loadExisting=true)
    {
        string local=TestMode.Active?TestMode.ConfigFolder:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CroquizadorEjesYPinones");
        string documents=TestMode.Active?TestMode.Root!:Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);if(string.IsNullOrWhiteSpace(documents))throw new InvalidDataException("Windows no proporciona la carpeta Documentos del usuario.");
        return new(Path.Combine(local,"settings.json"),Path.Combine(documents,"Croquizador ejes y piñones"),Path.Combine(local,"documents.json"),loadExisting);
    }
    public void Initialize()
    {
        Paths.EnsureWritable();
        if(!File.Exists(Paths.CatalogFile)&&!File.Exists(Paths.CatalogFile+".bak")&&File.Exists(legacyFile))
        {
            CopyCatalog(legacyFile,null,Paths);InitializationNotice="Tu catálogo anterior se ha copiado a la carpeta de datos configurada. El original se conserva.\n\n"+Paths.Root+(InitializationNotice is null?"":"\n\n"+InitializationNotice);
        }
        if(!File.Exists(Paths.CatalogFile)){var store=Store();var recovered=store.Load();store.Save(recovered);if(store.RecoverySource is not null)InitializationNotice="Se ha recuperado el catálogo principal desde su copia válida. "+InitializationNotice;}
        SaveSettings(Paths);
    }
    public void ChangePaths(StoragePaths requested)
    {
        InitializationNotice=null;
        var target=requested.Copy();target.EnsureWritable();
        bool sameCatalog=Same(Paths.CatalogFile,target.CatalogFile),samePhotos=Same(Paths.Photos,target.Photos);
        if(!sameCatalog&&(File.Exists(target.CatalogFile)||File.Exists(target.CatalogFile+".bak")||File.Exists(Path.Combine(target.Catalog,AssemblyStore.FileName))))throw new InvalidDataException("La carpeta de destino contiene un catálogo o una copia recuperable. Para no sustituir otras piezas, elige una carpeta de catálogo vacía.");
        string source=Paths.CatalogFile;
        if(!sameCatalog||!samePhotos||!File.Exists(Paths.CatalogFile))
        {
            if(!File.Exists(source)&&!File.Exists(source+".bak"))throw new InvalidDataException("No se encuentra el catálogo de origen ni su copia. No se han cambiado las rutas ni creado un catálogo vacío. Recupera los datos antes de trasladarlos.");
            CopyCatalog(source,Photos,target);CopyAssemblies(target,sameCatalog);
        }
        SaveSettings(target);Paths=target;
    }
    /// <summary>Los conjuntos viajan con el catálogo, y sus fotos de fondo con la carpeta de fotos.</summary>
    void CopyAssemblies(StoragePaths target,bool sameCatalog)
    {
        var items=new AssemblyStore(Paths.Catalog).Load();if(items.Count==0)return;
        var targetPhotos=new PhotoStorage(target.Photos);
        foreach(var a in items)if(a.Photo is { Path.Length:>0 } photo){string original=Photos.Resolve(photo.Path);if(File.Exists(original))photo.Path=targetPhotos.Import(original);}
        if(!sameCatalog)new AssemblyStore(target.Catalog).Save(items);
    }
    void CopyCatalog(string source,PhotoStorage? oldPhotos,StoragePaths target)
    {
        var oldStore=new CatalogStore(source);var targetPhotos=new PhotoStorage(target.Photos);int missing=0;
        string snapshot=Path.Combine(target.Backups,"documents-antes-cambio-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..8]+".json");
        oldStore.CopySnapshotTo(new CatalogStore(target.CatalogFile,target.Backups),snapshot,envelope=>
        {
            foreach(var part in envelope.Documents){if(string.IsNullOrWhiteSpace(part.PhotoPath))continue;string original=oldPhotos?.Resolve(part.PhotoPath)??part.PhotoPath;if(File.Exists(original))part.PhotoPath=targetPhotos.Import(original);else missing++;}
        });
        if(oldStore.RecoverySource is not null)InitializationNotice="Se ha trasladado el catálogo recuperado desde su copia válida, conservando sus contadores. Los originales permanecen en la carpeta anterior.";
        if(missing>0)InitializationNotice=$"Se ha conservado el catálogo, pero {missing} fotografía(s) ya no están en su ubicación original. Puedes seleccionarlas de nuevo. Los datos originales se mantienen.";
    }
    void SaveSettings(StoragePaths paths)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(settingsFile)!);
        if(File.Exists(settingsFile))try{var old=JsonSerializer.Deserialize<StoragePaths>(File.ReadAllText(settingsFile));old?.Normalize();if(old is not null)AtomicFile.Write(settingsFile+".bak",s=>{using var input=File.OpenRead(settingsFile);input.CopyTo(s);});}catch(JsonException){}catch(InvalidDataException){}
        var bytes=JsonSerializer.SerializeToUtf8Bytes(paths,new JsonSerializerOptions{WriteIndented=true,IgnoreReadOnlyProperties=true});AtomicFile.Write(settingsFile,s=>s.Write(bytes));
    }
    static bool Same(string a,string b)=>string.Equals(Path.GetFullPath(a).TrimEnd('\\','/'),Path.GetFullPath(b).TrimEnd('\\','/'),StringComparison.OrdinalIgnoreCase);
}
