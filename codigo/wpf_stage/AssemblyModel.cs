using System.IO;
using System.Text;
using System.Text.Json;

namespace CroquizadorWpf;

// Conjunto de piñones: croquis 2D de una máquina. Los piñones son referencias al catálogo (DocumentId),
// nunca copias. Coordenadas en mm del croquis; el tamaño de cada piñón sale de su ficha.
public sealed class SprocketAssembly
{
    public int SchemaVersion { get; set; } = 1;
    public string DocumentId { get; set; } = Guid.NewGuid().ToString("N");
    public string DocumentType { get; set; } = "assembly";
    public string Code { get; set; } = "C-0001";
    public string Name { get; set; } = "";
    public string Machine { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateTime UpdatedUtc { get; set; }
    public List<AssemblyNode> Nodes { get; set; } = [];
    public string CatalogName => string.IsNullOrWhiteSpace(Name) ? "Sin nombre" : Name;
    public string CatalogMeta => $"{(string.IsNullOrWhiteSpace(Machine)?"Máquina sin indicar":Machine)} · {Nodes.Count} elemento{(Nodes.Count==1?"":"s")}";
    public string CatalogSummary => $"Conjunto · {CatalogMeta}";
    public string UpdatedDisplay => UpdatedUtc.Year<2000?"Sin guardar":$"Actualizado {UpdatedUtc.ToLocalTime():dd/MM/yyyy HH:mm}";
    public List<AssemblyChain> Chains { get; set; } = [];
    /// <summary>Foto de la máquina detrás del croquis; nula si no hay.</summary>
    public AssemblyPhoto? Photo { get; set; }
    /// <summary>Pieza que lleva el motor; nula si no se ha marcado.</summary>
    public AssemblyDrive? Drive { get; set; }
}

/// <summary>Cadena cerrada que recorre varios elementos en orden. Cada parada indica la corona por la que pasa.</summary>
public sealed class AssemblyChain
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "C1";
    public int ColorIndex { get; set; }
    public List<ChainStop> Stops { get; set; } = [];
}

public sealed class ChainStop
{
    public string NodeId { get; set; } = "";
    /// <summary>Id de la corona (AxialElement) en la ficha; vacío para tensores sin ficha.</summary>
    public string CrownId { get; set; } = "";
    /// <summary>Lado por el que pasa la cadena: "" automático, "out" la rueda queda dentro del lazo y estira la
    /// cadena hacia fuera, "in" la rueda queda fuera y empuja la cadena hacia dentro.</summary>
    public string Side { get; set; } = "";
}

public sealed class AssemblyNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>"part" (pieza del catálogo) o "idler" (tensor o rodillo sin ficha).</summary>
    public string Kind { get; set; } = "part";
    public string PartId { get; set; } = "";
    /// <summary>Código de la pieza en el momento de colocarla; solo para mostrar si la ficha ya no existe.</summary>
    public string PartCode { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>Montado al revés: delante queda la cara derecha de la ficha. Sin marcar, la izquierda.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Flipped { get; set; }
    /// <summary>Diámetro del tensor/rodillo (mm). Para piezas se usa el de la ficha.</summary>
    public double Diameter { get; set; } = 60;
    /// <summary>Material del tensor/rodillo (texto libre: Nylon, Acero...).</summary>
    public string Material { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    /// <summary>Desplazamiento de la marca numerada respecto al centro, en mm del croquis.</summary>
    public double MarkDx { get; set; } = -40;
    public double MarkDy { get; set; } = -40;
    public int Mark { get; set; }
}

/// <summary>Foto de fondo. Posición y ancho en mm del croquis; el recorte, en fracciones (0 a 1) de la foto completa.</summary>
public sealed class AssemblyPhoto
{
    /// <summary>Referencia en la carpeta de fotos ("photo:..."), igual que en las fichas de pieza.</summary>
    public string Path { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 400;
    /// <summary>Ancho que se enseña como 100 % en la barra de tamaño; 0 si aún no se ha fijado.</summary>
    public double BaseWidth { get; set; }
    public double Opacity { get; set; } = 0.5;
    public bool Visible { get; set; } = true;
    public double CropX { get; set; }
    public double CropY { get; set; }
    public double CropW { get; set; } = 1;
    public double CropH { get; set; } = 1;
    public AssemblyPhoto Copy()=>(AssemblyPhoto)MemberwiseClone();
}

public sealed class AssemblyEnvelope
{
    public int SchemaVersion { get; set; } = 1;
    public string Application { get; set; } = "Croquizador de Ejes y Piñones";
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public List<SprocketAssembly> Assemblies { get; set; } = [];
}

/// <summary>Conjuntos en <c>conjuntos.json</c>, junto al catálogo. Archivo aparte para que las versiones
/// y la app Android, que no conocen los conjuntos, sigan leyendo el catálogo sin cambios.</summary>
public sealed class AssemblyStore
{
    public const string FileName = "conjuntos.json";
    readonly string path;
    public string FilePath => path;
    static readonly JsonSerializerOptions Json = new() { WriteIndented=true, PropertyNameCaseInsensitive=true, AllowTrailingCommas=true, IgnoreReadOnlyProperties=true };
    public AssemblyStore(string folder) { path=Path.Combine(folder,FileName); }
    /// <summary>Se ha escrito la lista de conjuntos (ruta completa). Puede llegar desde otro hilo.</summary>
    public static event Action<string>? Changed;
    IDisposable Acquire()=>CatalogStore.Lease(Path.GetFullPath(path));

    public List<SprocketAssembly> Load()
    {
        using var lease=Acquire();
        foreach(var source in new[]{path,path+".bak"})
        {
            if(!File.Exists(source))continue;
            try
            {
                var env=JsonSerializer.Deserialize<AssemblyEnvelope>(File.ReadAllText(source),Json);
                if(env is null)continue;
                if(env.SchemaVersion>1)throw new NotSupportedException("Los conjuntos pertenecen a una versión posterior. Actualiza la aplicación.");
                foreach(var a in env.Assemblies)Sanitize(a);
                return env.Assemblies;
            }
            catch(NotSupportedException){throw;}
            catch when(source==path){ }
        }
        return [];
    }

    public static void Sanitize(SprocketAssembly a)
    {
        a.Name??="";a.Machine??="";a.Notes??="";a.Nodes??=[];a.Chains??=[];
        foreach(var n in a.Nodes){n.PartId??="";n.PartCode??="";n.Label??="";n.Material??="";}
        foreach(var c in a.Chains){c.Name??="";c.Stops??=[];c.ColorIndex=Math.Max(0,c.ColorIndex);foreach(var s in c.Stops){s.NodeId??="";s.CrownId??="";s.Side??="";}}
        if(a.Photo is not null)AssemblyPhotoGeometry.Sanitize(a.Photo);
    }
    public static string Serialize(SprocketAssembly a)=>JsonSerializer.Serialize(a,Json);
    public static SprocketAssembly Deserialize(string json){var a=JsonSerializer.Deserialize<SprocketAssembly>(json,Json)??throw new InvalidDataException("Conjunto vacío.");Sanitize(a);return a;}

    /// <summary>Cambio atómico (bloqueo + lectura + escritura): se guarda solo si devuelve true.</summary>
    public void Mutate(Func<List<SprocketAssembly>,bool> change){using var lease=Acquire();var items=Load();if(change(items))Save(items);}

    public void Save(List<SprocketAssembly> items)
    {
        using var lease=Acquire();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if(File.Exists(path))try{_=JsonSerializer.Deserialize<AssemblyEnvelope>(File.ReadAllText(path),Json);AtomicFile.Write(path+".bak",s=>{using var f=File.OpenRead(path);f.CopyTo(s);});}catch(JsonException){ }
        var bytes=Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new AssemblyEnvelope{Assemblies=items},Json));
        AtomicFile.Write(path,s=>s.Write(bytes));Changed?.Invoke(Path.GetFullPath(path));
    }

    public SprocketAssembly Upsert(SprocketAssembly a)
    {
        using var lease=Acquire();
        var all=Load();
        var stored=all.FirstOrDefault(x=>x.DocumentId==a.DocumentId);
        if(stored is not null&&stored.UpdatedUtc>a.UpdatedUtc)throw new StaleDocumentException(false,"Este conjunto se ha guardado después desde otra ventana. Ábrelo de nuevo desde el catálogo; no se ha sobrescrito.");
        if(all.Any(x=>x.DocumentId!=a.DocumentId&&x.Code.Equals(a.Code,StringComparison.OrdinalIgnoreCase)))throw new StaleDocumentException(true,$"Ya existe otro conjunto con el código {a.Code}.");
        var copy=Clone(a);copy.UpdatedUtc=DateTime.UtcNow;
        all.RemoveAll(x=>x.DocumentId==a.DocumentId);all.Add(copy);Save(all);
        a.UpdatedUtc=copy.UpdatedUtc;return copy;
    }

    public void Delete(string documentId){using var lease=Acquire();var all=Load();if(all.RemoveAll(x=>x.DocumentId==documentId)>0)Save(all);}

    public string NextCode()=>NextCode(Load());
    public static string NextCode(IEnumerable<SprocketAssembly> items)=>NextCodeAfter(items.Select(a=>a.Code));
    public static string NextCodeAfter(IEnumerable<string> codes)
    {
        int max=0;foreach(var code in codes)if(code.StartsWith("C-",StringComparison.OrdinalIgnoreCase)&&int.TryParse(code[2..],out var n))max=Math.Max(max,n);
        return $"C-{max+1:0000}";
    }

    public static SprocketAssembly Clone(SprocketAssembly a)=>JsonSerializer.Deserialize<SprocketAssembly>(JsonSerializer.Serialize(a,Json),Json)!;
}

/// <summary>Medidas de una pieza del catálogo vistas de frente, para dibujarla en el conjunto.</summary>
public readonly record struct AssemblyShape(double Outer,double Bore,int Teeth,double[] InnerCrowns,bool IsSprocket);

/// <summary>Un disco del piñón visto de frente: diámetro, dientes (0 si es liso) y si queda tapado por otro.</summary>
public sealed record AssemblyLayer(double Diameter,int Teeth,bool Crown,bool Hidden);

public static class AssemblyGeometry
{
    public static AssemblyShape Shape(Part part)
    {
        var crowns=part.Elements.Where(e=>e.Type=="crown").ToList();
        double bore=Math.Max(0,part.Bore);
        if(crowns.Count==0)
        {
            double d=part.Elements.Count>0?part.Elements.Max(e=>e.Diameter):40;
            return new(d,part.DocumentType=="shaft"?0:bore,0,[],false);
        }
        var outer=crowns.Select(c=>(c,d:DrawingMetrics.Outer(c))).OrderByDescending(x=>x.d).ToList();
        return new(outer[0].d,bore,outer[0].c.Family=="mesh"?0:outer[0].c.Teeth,outer.Skip(1).Select(x=>x.d).ToArray(),true);
    }

    /// <summary>Lo que se ve de frente, de atrás hacia delante. Una corona que queda tapada va aparte, marcada como oculta.</summary>
    public static List<AssemblyLayer> Layers(Part part,bool flipped)
    {
        var order=part.Elements.Select(e=>(e,d:e.Type=="crown"?DrawingMetrics.Outer(e):e.Diameter)).ToList();if(flipped)order.Reverse();
        double limit=Shape(part).Outer,front=0;var seen=new List<AssemblyLayer>();var hidden=new List<AssemblyLayer>();
        foreach(var (e,d) in order)
        {
            bool crown=e.Type=="crown";int teeth=crown&&e.Family!="mesh"?e.Teeth:0;
            if(d>front+1e-6&&d<=limit+1e-6){seen.Add(new(d,teeth,crown,false));front=d;}
            else if(crown)hidden.Add(new(d,teeth,true,true));
        }
        seen.Reverse();seen.AddRange(hidden);return seen;
    }

    static string CrownName(AxialElement c)=>c.Family=="chain"?$"{c.ChainCode} Z{c.Teeth}":c.Family=="gear"?$"M{c.Module:0.##} Z{c.Teeth}":"Banda";

    /// <summary>Sitio de una corona vista de frente: «Delante», «Detrás» o su número desde delante.</summary>
    public static string CrownPlace(int index,int count,bool flipped){int i=flipped?count-1-index:index;return count==2?(i==0?"Delante":"Detrás"):i==0?"Delante":i==count-1?"Detrás":$"{i+1}.ª desde delante";}

    /// <summary>Coronas tal como quedan montadas en el conjunto.</summary>
    public static string Describe(Part part,bool flipped)
    {
        var crowns=part.Elements.Where(e=>e.Type=="crown").ToList();if(flipped)crowns.Reverse();
        if(crowns.Count<2)return Describe(part)+(flipped?" · dado la vuelta":"");
        return (crowns.Count==2?$"Delante {CrownName(crowns[0])} · detrás {CrownName(crowns[1])}":"De delante a atrás: "+string.Join(", ",crowns.Select(CrownName)));
    }

    public static string Describe(Part part)
    {
        var crowns=part.Elements.Where(e=>e.Type=="crown").ToList();
        if(crowns.Count==0)return part.DocumentType=="shaft"?"Eje":"Sin corona";
        return string.Join(" + ",crowns.Select(CrownName));
    }

    public static void Renumber(SprocketAssembly a){int i=1;foreach(var n in a.Nodes.OrderBy(n=>n.Mark<=0?int.MaxValue:n.Mark))n.Mark=i++;}
}
