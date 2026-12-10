using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace CroquizadorWpf;

/// <summary>Embedded, offline CAD distribution. Cache contains binaries, never documents.</summary>
public static class CadRuntimeService
{
    const string Payload="Croquizador.CadPayload.zip";
    const string Manifest="Croquizador.CadManifest.json";
    internal static string? VerificationCacheRoot;
    public static bool IsEmbedded => Assembly.GetExecutingAssembly().GetManifestResourceNames().Contains(Payload);
    sealed record Entry(string Path,long Length,string Sha256);
    public static string EnsureEngine()
    {
        if(!IsEmbedded)
        {
            // Development/test hosts may share one worker; published EXEs always ignore this.
            string? diagnostic=Environment.GetEnvironmentVariable("CEP_DIAGNOSTIC_ENGINE");
            if(!string.IsNullOrEmpty(diagnostic)&&Path.IsPathFullyQualified(diagnostic)&&File.Exists(diagnostic))return diagnostic;
            string external=Path.Combine(AppContext.BaseDirectory,"cad_engine","CroquizadorCad.exe");
            if(File.Exists(external))return external;
            throw new InvalidOperationException("Esta compilación de desarrollo no incluye el motor CAD. Publica usando el paquete integrado o coloca cad_engine junto al ejecutable.");
        }
        var assembly=Assembly.GetExecutingAssembly();
        using var manifestStream=assembly.GetManifestResourceStream(Manifest)??throw new InvalidDataException("Falta el manifiesto del motor CAD integrado.");
        using var memory=new MemoryStream();manifestStream.CopyTo(memory);byte[] manifestBytes=memory.ToArray();
        string identity=Convert.ToHexString(SHA256.HashData(manifestBytes)).ToLowerInvariant();
        var entries=JsonSerializer.Deserialize<Entry[]>(manifestBytes)??throw new InvalidDataException("Manifiesto CAD vacío.");
        string root=Path.GetFullPath(VerificationCacheRoot??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CroquizadorEjesYPinones","runtime"));
        Directory.CreateDirectory(root);RejectLinks(root);
        // Short content address avoids Windows' legacy native DLL path-length limit.
        string target=Path.Combine(root,identity[..20]),engine=Path.Combine(target,"cad_engine","CroquizadorCad.exe");
        using var mutex=new Mutex(false,"Local\\CroquizadorCAD-"+identity);
        bool locked=false;
        try
        {
            try{locked=mutex.WaitOne(TimeSpan.FromMinutes(3));}catch(AbandonedMutexException){locked=true;}
            if(!locked)throw new IOException("Otra ventana está preparando el motor 3D. Vuelve a intentarlo cuando termine.");
            if(Verify(target,entries))return engine;
            // Keep damaged/partial caches recoverable. Never overwrite or delete user data.
            if(Directory.Exists(target)){RejectLinks(target);Directory.Move(target,target+".incompleto-"+Guid.NewGuid().ToString("N"));}
            string staging=Path.Combine(root,"preparando-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(staging);
            using var payload=assembly.GetManifestResourceStream(Payload)??throw new InvalidDataException("Falta el motor CAD integrado.");
            using(var zip=new ZipArchive(payload,ZipArchiveMode.Read))
            {
                var expected=entries.ToDictionary(e=>e.Path,StringComparer.OrdinalIgnoreCase);
                foreach(var entry in zip.Entries)
                {
                    if(!expected.TryGetValue(entry.FullName,out var spec)||entry.Length!=spec.Length)throw new InvalidDataException("El paquete CAD contiene un archivo inesperado.");
                    string file=ContainedPath(staging,entry.FullName);Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    using var input=entry.Open();using var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);input.CopyTo(output);
                }
            }
            if(!Verify(staging,entries))throw new InvalidDataException("No se ha podido verificar el motor 3D. Comprueba el espacio libre o el antivirus.");
            Directory.Move(staging,target);return engine;
        }
        finally{if(locked)mutex.ReleaseMutex();}
    }
    static string ContainedPath(string root,string relative)
    {
        if(string.IsNullOrWhiteSpace(relative)||relative.Contains(':')||Path.IsPathRooted(relative))throw new InvalidDataException("Ruta CAD no válida.");
        string full=Path.GetFullPath(Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar)));
        if(!full.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Ruta CAD fuera de la caché.");
        return full;
    }
    static void RejectLinks(string path)
    {
        for(var directory=new DirectoryInfo(path);directory is not null;directory=directory.Parent)
            if(directory.Exists&&(directory.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("La caché del motor CAD no puede utilizar enlaces de carpetas: "+directory.FullName);
    }
    static bool Verify(string directory,Entry[] entries)
    {
        if(!Directory.Exists(directory))return false;
        RejectLinks(directory);
        foreach(var entry in entries)
        {
            string file=ContainedPath(directory,entry.Path);if(!File.Exists(file))return false;
            RejectLinks(Path.GetDirectoryName(file)!);
            var info=new FileInfo(file);if((info.Attributes&FileAttributes.ReparsePoint)!=0||info.Length!=entry.Length)return false;
            using var stream=File.OpenRead(file);if(!Convert.ToHexString(SHA256.HashData(stream)).Equals(entry.Sha256,StringComparison.OrdinalIgnoreCase))return false;
        }
        return entries.Length>0&&File.Exists(Path.Combine(directory,"cad_engine","CroquizadorCad.exe"));
    }
}
