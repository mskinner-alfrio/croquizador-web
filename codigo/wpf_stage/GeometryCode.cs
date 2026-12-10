using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CroquizadorWpf;

/// <summary>Portable geometry only: compact JSON arrays, millimetres, zlib, RFC4648 base32.
/// No GUIDs, catalog codes, labels, photographs, materials or other document metadata.</summary>
public static class GeometryCode
{
    public const string Prefix="CEP1-";
    public const string PrefixV2="CEP2-";
    public const string PrefixV3="CEP3-";
    public const string PrefixV4="CEP4-";
    public const string PrefixV5="CEP5-";
    const string Alphabet="ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    public const int MaxCharacters=16000,MaxJsonBytes=65536,MaxElements=128;

    public static string Encode(Part part)
    {
        Validate(part);
        bool v5=part.Edges.Count>0||part.Grooves.Count>0||part.ExtraHoles.Any(h=>h.ThroughWholePart||h.ThreadPitch>0||h.ThreadLength>0||h.ThreadLeftHand);
        bool v2=v5||part.Elements.Any(e=>e.FlatEnabled||e.ExternalThread);
        bool v4=part.ExtraHoles.Any(MachiningGeometry.IsRadial);
        bool v3=v5||v4||part.Elements.Any(e=>e.ExternalThread&&e.ThreadLeftHand);
        int Index(string id){int i=part.Elements.ToList().FindIndex(e=>e.Id==id);if(i<0)throw new InvalidDataException("Un mecanizado no está asociado a un elemento de la pieza.");return i;}
        object[] elements=part.Elements.Select(e=>e.Type=="body"?
            (object)(v3?new object[]{0,e.Section=="square"?1:0,e.Diameter,e.Length,e.AxialBoreDiameter,e.FlatEnabled?1:0,e.FlatEnabled?e.FlatRemaining:0,e.FlatEnabled?e.FlatAngle:0,e.ExternalThread?1:0,e.ExternalThread?e.ThreadPitch:0,e.ExternalThread?e.ThreadKind:"",e.ExternalThread&&e.ThreadLeftHand?1:0}:v2?new object[]{0,e.Section=="square"?1:0,e.Diameter,e.Length,e.AxialBoreDiameter,e.FlatEnabled?1:0,e.FlatEnabled?e.FlatRemaining:0,e.FlatEnabled?e.FlatAngle:0,e.ExternalThread?1:0,e.ExternalThread?e.ThreadPitch:0,e.ExternalThread?e.ThreadKind:""}:new object[]{0,e.Section=="square"?1:0,e.Diameter,e.Length,e.AxialBoreDiameter}):
            e.Family=="gear"?new object[]{1,e.Module,e.Teeth,e.Width,e.OuterDiameter}:
            e.Family=="mesh"?new object[]{2,e.Pitch,e.MeshWire,e.MeshPitchDiameter,e.Teeth,e.Width,e.OuterDiameter}:
            new object[]{3,e.ChainCode,e.Pitch,e.RollerDiameter,e.Rows,e.Teeth,e.Width,e.OuterDiameter}).ToArray();
        object[] root=[v5?5:v4?4:v3?3:v2?2:1,part.DocumentType=="shaft"?1:0,part.Bore,part.ShaftSingleBore?1:0,
            part.Keyway?1:0,part.ShaftInternalKeyway?1:0,part.KeyWidth,part.KeyDepth,elements,
            part.SetScrews.Select(s=>new object[]{Index(s.ElementId),s.Thread,s.Angle,s.LocalAxial}).ToArray(),
            part.ExtraHoles.Select(h=>v5?new object[]{Index(h.ElementId),h.Kind,h.Size,h.Direction,h.Depth,h.LocalAxial,h.Angle,h.Radius,h.Side,h.ThroughWholePart?1:0,h.ThreadPitch,h.ThreadKind,h.ThreadLeftHand?1:0,h.ThreadLength}:new object[]{Index(h.ElementId),h.Kind,h.Size,h.Direction,h.Depth,h.LocalAxial,h.Angle,h.Radius,h.Side}).ToArray(),
            part.Recesses.Select(r=>new object[]{r.Side,r.EntranceDiameter,r.BottomDiameter,r.Depth}).ToArray(),
            part.ShaftKeyways.Select(k=>new object[]{Index(k.ElementId),k.Width,k.Depth,k.Length,k.LocalAxial,k.Angle}).ToArray()];
        if(v5)root=[..root,part.Edges.Select(e=>new object[]{Index(e.ElementId),e.Side,e.Target,e.Kind,e.Size}).ToArray(),part.Grooves.Select(g=>new object[]{Index(g.ElementId),g.Target,g.LocalAxial,g.Width,g.Depth}).ToArray()];
        byte[] json=JsonSerializer.SerializeToUtf8Bytes(root);if(json.Length>MaxJsonBytes)throw new InvalidDataException("La geometría es demasiado extensa para este formato de intercambio.");
        using var stream=new MemoryStream();using(var zipper=new ZLibStream(stream,CompressionLevel.SmallestSize,true))zipper.Write(json);
        byte[] compressed=stream.ToArray();return (v5?PrefixV5:v4?PrefixV4:v3?PrefixV3:v2?PrefixV2:Prefix)+Base32(compressed)+"-"+Convert.ToHexString(SHA256.HashData(compressed).AsSpan(0,4));
    }

    public static Part Decode(string text)
    {
        if(text.Length>MaxCharacters*2)throw new InvalidDataException("El código supera el tamaño máximo permitido.");
        string code=new(text.Where(c=>!char.IsWhiteSpace(c)).Select(char.ToUpperInvariant).ToArray());
        string prefix=code.StartsWith(PrefixV5,StringComparison.Ordinal)?PrefixV5:code.StartsWith(PrefixV4,StringComparison.Ordinal)?PrefixV4:code.StartsWith(PrefixV3,StringComparison.Ordinal)?PrefixV3:code.StartsWith(PrefixV2,StringComparison.Ordinal)?PrefixV2:Prefix;
        if(code.Length>MaxCharacters||!code.StartsWith(prefix,StringComparison.Ordinal))throw new InvalidDataException("No es un código de geometría CEP1/CEP2/CEP3/CEP4/CEP5. Copia únicamente el código completo del plano.");
        int dash=code.LastIndexOf('-');if(dash<=Prefix.Length||code.Length-dash-1!=8)throw new InvalidDataException("El código está incompleto.");
        byte[] compressed=Unbase32(code[Prefix.Length..dash]);string checksum=Convert.ToHexString(SHA256.HashData(compressed).AsSpan(0,4));
        if(!string.Equals(checksum,code[(dash+1)..],StringComparison.Ordinal))throw new InvalidDataException("El código está dañado o incompleto. Vuelve a copiarlo del PDF.");
        try
        {
            using var input=new MemoryStream(compressed);using var zipper=new ZLibStream(input,CompressionMode.Decompress);using var output=new MemoryStream();
            byte[] buffer=new byte[2048];int count;while((count=zipper.Read(buffer))>0){if(output.Length+count>MaxJsonBytes)throw new InvalidDataException("La geometría descomprimida supera el límite de seguridad.");output.Write(buffer,0,count);}
            using var document=JsonDocument.Parse(output.ToArray(),new JsonDocumentOptions{MaxDepth=16});var a=document.RootElement;bool v5=prefix==PrefixV5;Array(a,v5?15:13);
            bool v4=prefix==PrefixV4,v3=v5||prefix==PrefixV3||prefix==PrefixV4,v2=prefix!=Prefix;
            if(a[0].GetInt32()!=(v5?5:v4?4:v3?3:v2?2:1))throw new InvalidDataException("Versión de geometría no compatible. Actualiza la aplicación.");int type=a[1].GetInt32();if(type is not (0 or 1))throw new InvalidDataException("Tipo de pieza no compatible.");
            var part=new Part{DocumentType=type==1?"shaft":"sprocket",Bore=Number(a[2]),ShaftSingleBore=Flag(a[3]),Keyway=Flag(a[4]),ShaftInternalKeyway=Flag(a[5]),KeyWidth=Number(a[6]),KeyDepth=Number(a[7]),Material="",Tolerance="",Code=""};
            if(a[8].ValueKind!=JsonValueKind.Array||a[8].GetArrayLength()>MaxElements)throw new InvalidDataException("Número de elementos no válido.");
            foreach(var e in a[8].EnumerateArray())
            {
                int kind=e[0].GetInt32();var item=new AxialElement();
                if(kind==0){Array(e,v3?12:v2?11:5);int section=e[1].GetInt32();if(section is not (0 or 1))throw new InvalidDataException("Sección no compatible.");item.Section=section==1?"square":"round";item.Diameter=Number(e[2]);item.Length=Number(e[3]);item.AxialBoreDiameter=Number(e[4]);item.Label=$"Tramo {part.Elements.Count+1}";if(v2){item.FlatEnabled=Flag(e[5]);if(item.FlatEnabled){item.FlatRemaining=Number(e[6]);item.FlatAngle=Number(e[7]);}item.ExternalThread=Flag(e[8]);if(item.ExternalThread){item.ThreadPitch=Number(e[9]);item.ThreadKind=Token(e[10]);if(v3)item.ThreadLeftHand=Flag(e[11]);}}}
                else
                {
                    item.Type="crown";item.Label=$"Corona {part.Elements.Count(x=>x.Type=="crown")+1}";
                    if(kind==1){Array(e,5);item.Family="gear";item.Module=Number(e[1]);item.Teeth=e[2].GetInt32();item.Width=Number(e[3]);item.OuterDiameter=Number(e[4]);}
                    else if(kind==2){Array(e,7);item.Family="mesh";item.Pitch=Number(e[1]);item.MeshWire=Number(e[2]);item.MeshPitchDiameter=Number(e[3]);item.Teeth=e[4].GetInt32();item.Width=Number(e[5]);item.OuterDiameter=Number(e[6]);item.MeshIndex=System.Array.FindIndex(MainWindow.MeshStandards,m=>m.Pitch==item.Pitch&&m.Wire==item.MeshWire&&m.Teeth==item.Teeth&&m.Outer==item.OuterDiameter&&m.PitchDiameter==item.MeshPitchDiameter);if(item.MeshIndex>=0)item.MeshShaft=MainWindow.MeshStandards[item.MeshIndex].Shaft;}
                    else if(kind==3){Array(e,8);item.Family="chain";item.ChainCode=Token(e[1]);item.Pitch=Number(e[2]);item.RollerDiameter=Number(e[3]);item.Rows=e[4].GetInt32();item.Teeth=e[5].GetInt32();item.Width=Number(e[6]);item.OuterDiameter=Number(e[7]);}
                    else throw new InvalidDataException("Familia geométrica no compatible.");
                }
                part.Elements.Add(item);
            }
            string Id(JsonElement value){int i=value.GetInt32();if(i<0||i>=part.Elements.Count)throw new InvalidDataException("Mecanizado sin elemento válido.");return part.Elements[i].Id;}
            CheckList(a[9]);foreach(var s in a[9].EnumerateArray()){Array(s,4);part.SetScrews.Add(new SetScrew{ElementId=Id(s[0]),Thread=Token(s[1]),Angle=Number(s[2]),LocalAxial=Number(s[3])});}
            CheckList(a[10]);foreach(var h in a[10].EnumerateArray()){Array(h,v5?14:9);var hole=new ExtraHole{ElementId=Id(h[0]),Kind=Token(h[1]),Size=Token(h[2]),Direction=Token(h[3]),Depth=Number(h[4]),LocalAxial=Number(h[5]),Angle=Number(h[6]),Radius=Number(h[7]),Side=Token(h[8])};if(v5){hole.ThroughWholePart=Flag(h[9]);hole.ThreadPitch=Number(h[10]);hole.ThreadKind=Token(h[11]);hole.ThreadLeftHand=Flag(h[12]);hole.ThreadLength=Number(h[13]);}part.ExtraHoles.Add(hole);}
            CheckList(a[11]);foreach(var r in a[11].EnumerateArray()){Array(r,4);part.Recesses.Add(new Recess{Side=Token(r[0]),EntranceDiameter=Number(r[1]),BottomDiameter=Number(r[2]),Depth=Number(r[3])});}
            CheckList(a[12]);foreach(var k in a[12].EnumerateArray()){Array(k,6);part.ShaftKeyways.Add(new ShaftKeyway{ElementId=Id(k[0]),Width=Number(k[1]),Depth=Number(k[2]),Length=Number(k[3]),LocalAxial=Number(k[4]),Angle=Number(k[5])});}
            if(v5){CheckList(a[13]);foreach(var e in a[13].EnumerateArray()){Array(e,5);part.Edges.Add(new EdgeTreatment{ElementId=Id(e[0]),Side=Token(e[1]),Target=Token(e[2]),Kind=Token(e[3]),Size=Number(e[4])});}CheckList(a[14]);foreach(var g in a[14].EnumerateArray()){Array(g,5);part.Grooves.Add(new RetainingGroove{ElementId=Id(g[0]),Target=Token(g[1]),LocalAxial=Number(g[2]),Width=Number(g[3]),Depth=Number(g[4])});}}
            Validate(part);return part;
        }
        catch(Exception ex)when(ex is JsonException or InvalidOperationException or IndexOutOfRangeException or FormatException or ArgumentException or OverflowException){throw new InvalidDataException("El código no contiene una geometría válida o compatible.",ex);}
    }

    public static void Validate(Part p)
    {
        foreach(var h in p.ExtraHoles)InternalThreads.NormalizeInactive(h);
        void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
        bool Positive(double d)=>double.IsFinite(d)&&d>0&&d<=100000;
        bool Nonnegative(double d)=>double.IsFinite(d)&&d>=0&&d<=100000;
        Require(p.DocumentType is "sprocket" or "shaft","Tipo de documento no compatible.");Require(p.Elements.Count is >0 and <=MaxElements,"La pieza debe contener entre 1 y 128 elementos.");
        Require(p.Elements.Select(e=>e.Id).Distinct().Count()==p.Elements.Count,"Identificadores de elementos repetidos.");Require(Nonnegative(p.Bore)&&Nonnegative(p.KeyWidth)&&Nonnegative(p.KeyDepth),"Dimensiones del agujero/chavetero no válidas.");
        foreach(var e in p.Elements)
        {
            var surface=ShaftSurfaceGeometry.Validate(p,e);Require(surface.IsValid,surface.Message);
            Require(e.Type is "body" or "crown","Tipo de elemento no compatible.");Require(Positive(e.AxialLength)&&Nonnegative(e.OuterDiameter),"Longitud o diámetro exterior no válido.");
            if(e.Type=="body"){Require(e.Section is "round" or "square","Sección no compatible.");Require(Positive(e.Diameter)&&Nonnegative(e.AxialBoreDiameter),"Dimensión del tramo no válida.");}
            else
            {
                Require(p.DocumentType!="shaft","Un eje no puede contener coronas.");Require(e.Family is "chain" or "gear" or "mesh","Familia no compatible.");Require(e.Teeth is >=6 and <=120,"El motor CAD admite entre 6 y 120 dientes. El valor introducido no se ha sustituido.");
                Require(e.Family=="gear"?Positive(e.Module):Positive(e.Pitch),"Módulo o paso no válido.");
                if(e.Family=="chain")Require(Positive(e.RollerDiameter)&&e.Rows is >=1 and <=3&&!string.IsNullOrWhiteSpace(e.ChainCode)&&e.ChainCode.Length<=32,"Datos de cadena no válidos.");
                if(e.Family=="mesh")Require(Positive(e.MeshWire)&&Nonnegative(e.MeshPitchDiameter),"Datos de banda metálica no válidos.");
            }
            if(p.DocumentType=="shaft")Require(MachiningGeometry.ValidateShaftBore(p,e,MachiningGeometry.ShaftBoreDiameter(p,e)).IsValid,"Agujero axial incompatible con el tramo.");
            else Require(p.Bore<(e.Type=="body"?e.Diameter:MachiningGeometry.MachinableOuterRadius(e,0)*2),"El agujero principal alcanza el material de la raíz del dentado o supera la sección del cuerpo.");
        }
        Require(p.SetScrews.Count+p.ExtraHoles.Count+p.Recesses.Count+p.ShaftKeyways.Count+p.Edges.Count+p.Grooves.Count<=256,"Demasiados mecanizados para este formato.");
        foreach(var edge in p.Edges){var v=FinishingGeometry.Validate(p,edge);Require(v.IsValid,v.Message);}
        foreach(var groove in p.Grooves){var v=FinishingGeometry.Validate(p,groove);Require(v.IsValid,v.Message);}
        foreach(var s in p.SetScrews){Require(double.IsFinite(s.Angle)&&Nonnegative(s.LocalAxial)&&new[]{"M4","M5","M6","M8","M10","M12","M16","M20"}.Contains(s.Thread),"Prisionero no válido.");var v=MachiningGeometry.ValidateScrew(p,s);Require(v.IsValid,v.Message);}
        foreach(var h in p.ExtraHoles){Require(h.Kind is "Pasante" or "Ciego" or "Rosca" or "Avellanado","Tipo de taladro no compatible.");Require(h.Direction is "Cara izquierda" or "Cara derecha" or MachiningGeometry.LateralEntry,"Dirección de taladro no compatible.");Require(h.Side is "Ambos" or "Izquierda" or "Derecha" or "Izq." or "Der.","Cara de taladro no compatible.");Require(double.IsFinite(h.Angle)&&Nonnegative(h.Depth)&&Nonnegative(h.LocalAxial)&&Nonnegative(h.Radius),"Taladro no válido.");var v=MachiningGeometry.ValidateHole(p,h);Require(v.IsValid,v.Message);}
        foreach(var r in p.Recesses){Require(r.Side is "Izquierda" or "Derecha"&&Positive(r.Depth)&&Positive(r.EntranceDiameter)&&Positive(r.BottomDiameter),"Cajeado no válido.");Require(r.Depth<=MachiningGeometry.TotalLength(p),"Cajeado fuera de la pieza.");double x=r.Side=="Izquierda"?0:MachiningGeometry.TotalLength(p);var face=r.Side=="Izquierda"?p.Elements.First():p.Elements.Last();Require(r.EntranceDiameter<(face.Type=="body"?face.Diameter:DrawingMetrics.Outer(face)),"Cajeado sin material exterior.");var v=MachiningGeometry.ValidateRecess(p,r);Require(v.IsValid,v.Message);}
        foreach(var k in p.ShaftKeyways){Require(double.IsFinite(k.Angle)&&Positive(k.Width)&&Positive(k.Depth)&&Positive(k.Length)&&Nonnegative(k.LocalAxial),"Chavetero no válido.");var v=MachiningGeometry.ValidateShaftKeyway(p,k);Require(v.IsValid,v.Message);}
        var interior=MainWindow.ValidateInteriorKeyway(p);Require(interior.IsValid,interior.Message);
    }
    static void Array(JsonElement e,int length){if(e.ValueKind!=JsonValueKind.Array||e.GetArrayLength()!=length)throw new InvalidDataException("Estructura de geometría no válida.");}
    static void CheckList(JsonElement e){if(e.ValueKind!=JsonValueKind.Array||e.GetArrayLength()>256)throw new InvalidDataException("Lista de mecanizados no válida.");}
    static double Number(JsonElement e){double d=e.GetDouble();if(!double.IsFinite(d)||Math.Abs(d)>100000)throw new InvalidDataException("Dimensión no válida.");return d;}
    static bool Flag(JsonElement e)=>e.GetInt32() switch{0=>false,1=>true,_=>throw new InvalidDataException("Indicador geométrico no válido.")};
    static string Token(JsonElement e){string s=e.GetString()??"";if(s.Length>32||s.Any(char.IsControl))throw new InvalidDataException("Parámetro geométrico no válido.");return s;}
    static string Base32(byte[] bytes){var s=new StringBuilder();uint bits=0;int count=0;foreach(byte b in bytes){bits=(bits<<8)|b;count+=8;while(count>=5){count-=5;s.Append(Alphabet[(int)((bits>>count)&31)]);}}if(count>0)s.Append(Alphabet[(int)((bits<<(5-count))&31)]);return s.ToString();}
    static byte[] Unbase32(string text){using var stream=new MemoryStream();uint bits=0;int count=0;foreach(char c in text){int value=Alphabet.IndexOf(c);if(value<0)throw new InvalidDataException("Carácter no válido en el código.");bits=(bits<<5)|(uint)value;count+=5;if(count>=8){count-=8;stream.WriteByte((byte)(bits>>count));}}if(count>=5||(count>0&&(bits&((1u<<count)-1))!=0))throw new InvalidDataException("Código incompleto.");return stream.ToArray();}
}
