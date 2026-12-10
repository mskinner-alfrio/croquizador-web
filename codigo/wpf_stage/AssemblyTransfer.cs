using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CroquizadorWpf;

/// <summary>Decisión de importación de un conjunto. Mismos nombres de propiedades que <see cref="CatalogImportRow"/>,
/// para que la ventana de revisión los enseñe en la misma lista.</summary>
public sealed class AssemblyImportRow
{
    public SprocketAssembly Incoming { get; }
    public SprocketAssembly? Local { get; }
    public string Status { get; }
    public ImportChoice? Choice { get; set; }
    public IReadOnlyList<ImportChoice> Options { get; }
    public IReadOnlyList<ImportOption> DecisionOptions=>Options.Select(c=>new ImportOption(c,c switch{ImportChoice.KeepLocal=>"Conservar el local · no importar este conjunto",ImportChoice.Replace=>"Sustituir el conjunto local indicado",ImportChoice.KeepBoth=>"Conservar ambos · nuevo código local C-",ImportChoice.Add=>"Añadir · conservar código original",_=>"Omitir · ya existe con contenido idéntico"})).ToArray();

    public AssemblyImportRow(SprocketAssembly incoming,IReadOnlyList<SprocketAssembly> local)
    {
        Incoming=incoming;var id=local.FirstOrDefault(a=>a.DocumentId==incoming.DocumentId);var code=local.FirstOrDefault(a=>a.Code.Equals(incoming.Code,StringComparison.OrdinalIgnoreCase));Local=id??code;
        if(id is not null&&AssemblyTransfer.Content(id)==AssemblyTransfer.Content(incoming)){Status="Conjunto · contenido idéntico";Options=[ImportChoice.SkipIdentical];Choice=ImportChoice.SkipIdentical;}
        else if(Local is null){Status="Conjunto nuevo";Options=[ImportChoice.Add];Choice=ImportChoice.Add;}
        else
        {
            bool two=id is not null&&code is not null&&id!=code;
            Status=two?"Conflicto de identidad y código con dos conjuntos locales":id is not null?"Mismo conjunto · contenido diferente":"Mismo código · conjuntos diferentes";
            Options=two?[ImportChoice.KeepLocal,ImportChoice.KeepBoth]:[ImportChoice.KeepLocal,ImportChoice.Replace,ImportChoice.KeepBoth];
        }
    }
}

/// <summary>Conjuntos dentro de un paquete .cecatalogo. Viajan como un campo más de catalog.json: las versiones
/// que no los conocen lo pasan por alto y siguen importando las piezas.</summary>
public static class AssemblyTransfer
{
    public static string Content(SprocketAssembly a){var c=AssemblyStore.Clone(a);c.UpdatedUtc=default;return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AssemblyStore.Serialize(c)))).ToLowerInvariant();}

    /// <summary>Piezas del catálogo que necesita un conjunto.</summary>
    public static IEnumerable<Part> PartsOf(SprocketAssembly a,IEnumerable<Part> all)=>all.Where(p=>a.Nodes.Any(n=>n.Kind=="part"&&(n.PartId==p.DocumentId||string.IsNullOrEmpty(n.PartId)&&n.PartCode.Equals(p.Code,StringComparison.OrdinalIgnoreCase))));

    public static void Validate(List<SprocketAssembly> items,IReadOnlySet<string> photos)
    {
        static Exception Bad(string why)=>new InvalidDataException("Conjunto de piñones no válido: "+why);
        if(items.Count>2000||items.Any(a=>a is null))throw Bad("lista incorrecta.");
        if(items.Any(a=>a.SchemaVersion>1))throw new InvalidDataException("El archivo contiene conjuntos de una versión posterior. Actualiza la aplicación; no se ha importado nada.");
        if(items.Select(a=>a.DocumentId).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=items.Count||items.Select(a=>a.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=items.Count)throw Bad("identidades o códigos repetidos.");
        foreach(var a in items)
        {
            if(!Guid.TryParseExact(a.DocumentId,"N",out _)||a.Code is null||!Regex.IsMatch(a.Code,@"^C-\d{4,9}$"))throw Bad("identidad o código.");
            AssemblyStore.Sanitize(a);
            if(a.Nodes.Count>2000||a.Chains.Count>2000||a.Nodes.Any(n=>n is null||n.Id is null||n.Kind is not ("part" or "idler")||Math.Abs(n.X)>1e6||Math.Abs(n.Y)>1e6||n.Diameter is <0 or >1e5)||a.Nodes.Select(n=>n.Id).Distinct().Count()!=a.Nodes.Count)throw Bad(a.Code);
            if(a.Photo is { } p&&(!p.Path.StartsWith("photo:",StringComparison.Ordinal)||!photos.Contains(p.Path[6..])))throw new InvalidDataException("Falta la foto de fondo del conjunto "+a.Code);
        }
    }

    /// <summary>Aplica las decisiones sobre la lista local. Las piezas renumeradas o sustituidas se siguen por su nueva identidad.</summary>
    public static (List<SprocketAssembly> Items,int Added,int Replaced,int Skipped,bool Changed) Merge(List<SprocketAssembly> local,CatalogImportPlan plan)
    {
        var items=local.Select(AssemblyStore.Clone).ToList();int added=0,replaced=0,skipped=0;bool changed=false;
        foreach(var n in items.SelectMany(a=>a.Nodes))if(n.Kind=="part"&&plan.ReplacedParts.TryGetValue(n.PartId,out var now)&&now.Id!=n.PartId){n.PartId=now.Id;n.PartCode=now.Code;changed=true;}
        foreach(var row in plan.AssemblyRows)
        {
            if(row.Choice is not ImportChoice choice||!row.Options.Contains(choice))throw new InvalidDataException("Decide cómo resolver todos los conflictos antes de importar.");
            if(choice is ImportChoice.KeepLocal or ImportChoice.SkipIdentical){skipped++;continue;}
            var a=AssemblyStore.Clone(row.Incoming);foreach(var n in a.Nodes)if(n.Kind=="part"&&plan.ImportedParts.TryGetValue(CatalogTransfer.Identity(n.PartId),out var to)){n.PartId=to.Id;n.PartCode=to.Code;}
            if(choice==ImportChoice.KeepBoth){a.DocumentId=Guid.NewGuid().ToString("N");a.Code=AssemblyStore.NextCode(items.Concat(plan.AssemblyRows.Select(r=>r.Incoming)));added++;}
            else if(choice==ImportChoice.Replace)
            {
                var current=items.FirstOrDefault(x=>x.DocumentId==row.Local!.DocumentId);if(current is null||current.UpdatedUtc!=row.Local!.UpdatedUtc)throw new InvalidDataException($"El conjunto {row.Local!.Code} cambió durante la revisión. Vuelve a importar para revisarlo.");
                items.Remove(current);replaced++;
            }
            else added++;
            if(items.Any(x=>x.DocumentId==a.DocumentId||x.Code.Equals(a.Code,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Los conjuntos cambiaron durante la revisión. Vuelve a importar.");
            a.UpdatedUtc=DateTime.UtcNow;items.Add(a);changed=true;
        }
        return(items,added,replaced,skipped,changed);
    }
}
