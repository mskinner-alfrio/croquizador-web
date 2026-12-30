using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace CroquizadorWpf;

public sealed class AxialElement
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Type { get; set; } = "body";
    public string Family { get; set; } = "chain";
    public string Label { get; set; } = "Tramo";
    public string Section { get; set; } = "round";
    public double Diameter { get; set; } = 45;
    public double AxialBoreDiameter { get; set; }
    public bool FlatEnabled { get; set; }
    public double FlatRemaining { get; set; } = 20;
    public double FlatAngle { get; set; }
    public bool ExternalThread { get; set; }
    public double ThreadPitch { get; set; } = 4.5;
    public string ThreadKind { get; set; } = "Paso normal";
    public bool ThreadLeftHand { get; set; }
    public double Length { get; set; } = 20;
    public double Width { get; set; } = 15;
    public double Module { get; set; } = 2;
    public int Teeth { get; set; } = 20;
    public double OuterDiameter { get; set; }
    public string ChainCode { get; set; } = "08B-1";
    public double Pitch { get; set; } = 12.7;
    public double RollerDiameter { get; set; } = 8.51;
    public int Rows { get; set; } = 1;
    public int MeshIndex { get; set; }
    public double MeshWire { get; set; }
    public double MeshPitchDiameter { get; set; }
    public string MeshShaft { get; set; } = "";
    public double AxialLength => Type == "crown" ? Width : Length;
    public string KindLabel => Type == "crown" ? "CORONA" : Section == "square" ? "TRAMO CUADRADO" : FlatEnabled ? "TRAMO PLANIFICADO" : ExternalThread ? "TRAMO ROSCADO" : "CUERPO / TRAMO";
    public string Display => Type == "crown" ? $"{FamilyName} · Z{Teeth} · {Width:0.#########} mm" : Section == "square" ? $"□{Diameter:0.#########} × {Length:0.#########} mm" : $"Ø{Diameter:0.#########} × {Length:0.#########} mm"+(FlatEnabled?$" · plano {FlatRemaining:0.#########}":"")+(ExternalThread?$" · M{Diameter:0.#########} × {ThreadPitch:0.#########}":"");
    public string FamilyName => Family == "gear" ? $"Módulo {Module:0.#########}" : Family == "mesh" ? "Banda metálica" : "Cadena";
    public string MachiningDisplay => Type == "crown" ? $"{Label} · {FamilyName} · Z{Teeth} × {Width:0.#########}" : Section == "square" ? $"{Label} · □{Diameter:0.#########} × {Length:0.#########}" : $"{Label} · Ø{Diameter:0.#########} × {Length:0.#########}";
}

public sealed class SetScrew { public string ElementId { get; set; } = ""; public string Thread { get; set; } = "M6"; public double Angle { get; set; } public double LocalAxial { get; set; } = 5; public double Axial { get; set; } }
public sealed class ExtraHole { public string ElementId { get; set; } = ""; public string Kind { get; set; } = "Pasante"; public string Size { get; set; } = "8"; public string Direction { get; set; } = "Cara izquierda"; public double Depth { get; set; } = 5; public double LocalAxial { get; set; } = 5; public double Angle { get; set; } public double Radius { get; set; } = 18; public string Side { get; set; } = "Ambos"; public bool ThroughWholePart { get; set; } public double ThreadPitch { get; set; } public string ThreadKind { get; set; } = "Paso normal"; public bool ThreadLeftHand { get; set; } public double ThreadLength { get; set; } }
public sealed class Recess { public string Side { get; set; } = "Izquierda"; public double EntranceDiameter { get; set; } = 40; public double BottomDiameter { get; set; } = 40; public double Depth { get; set; } = 6; }
public sealed class ShaftKeyway { public string ElementId { get; set; } = ""; public double Width { get; set; } = 8; public double Depth { get; set; } = 3.3; public double Length { get; set; } = 20; public double LocalAxial { get; set; } public double Angle { get; set; } }

public sealed class Part
{
    public int SchemaVersion { get; set; } = 7;
    public string DocumentId { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime UpdatedUtc { get; set; }
    public string DocumentType { get; set; } = "sprocket";
    public string Code { get; set; } = "P-0001";
    public string Name { get; set; } = "";
    public string Machine { get; set; } = "";
    public string Position { get; set; } = "";
    public string Notes { get; set; } = "";
    public double Bore { get; set; } = 25;
    public bool ShaftSingleBore { get; set; } = true;
    public bool ShaftInternalKeyway { get; set; }
    public string Tolerance { get; set; } = "H7";
    public bool Keyway { get; set; } = true;
    public double KeyWidth { get; set; } = 8;
    public double KeyDepth { get; set; } = 4;
    public string Material { get; set; } = "C45";
    public string Treatment { get; set; } = "";
    public string Hardness { get; set; } = "";
    public string Finish { get; set; } = "";
    public string PhotoPath { get; set; } = "";
    public ObservableCollection<SetScrew> SetScrews { get; set; } = [];
    public ObservableCollection<ExtraHole> ExtraHoles { get; set; } = [];
    public ObservableCollection<Recess> Recesses { get; set; } = [];
    public ObservableCollection<ShaftKeyway> ShaftKeyways { get; set; } = [];
    public ObservableCollection<EdgeTreatment> Edges { get; set; } = [];
    public ObservableCollection<RetainingGroove> Grooves { get; set; } = [];
    public ObservableCollection<AxialElement> Elements { get; set; } = [];
    public string CatalogTypeLabel => DocumentType=="shaft"?"EJE":"PIÑÓN";
    public string CatalogName => string.IsNullOrWhiteSpace(Name) ? "Sin nombre" : Name;
    public string CatalogMeta => $"{(string.IsNullOrWhiteSpace(Machine)?"Máquina sin indicar":Machine)} · {(string.IsNullOrWhiteSpace(Position)?"Posición sin indicar":Position)}";
    public string CatalogSummary { get { var crown=Elements?.FirstOrDefault(x=>x.Type=="crown");return DocumentType=="shaft"?$"{Elements?.Count??0} tramos · longitud {(Elements?.Sum(x=>x.AxialLength)??0):0.#########} mm · {ShaftKeyways?.Count??0} chaveteros":crown is null?$"{Elements?.Count??0} elementos · longitud {(Elements?.Sum(x=>x.AxialLength)??0):0.#########} mm":$"{crown.FamilyName} · Z{crown.Teeth} · Ø{DrawingMetrics.Outer(crown):0.###} · {Elements?.Count??0} elementos"; } }
    public string CatalogDetail => DocumentType=="shaft"?$"Código: {Code}\nTipo: Eje\nNombre: {CatalogName}\nMáquina: {(string.IsNullOrWhiteSpace(Machine)?"—":Machine)}\nPosición: {(string.IsNullOrWhiteSpace(Position)?"—":Position)}\n\n{CatalogSummary}\nSecciones cuadradas: {Elements?.Count(x=>x.Section=="square")??0}\nChaveteros: {ShaftKeyways?.Count??0}":$"Código: {Code}\nTipo: Piñón\nNombre: {CatalogName}\nMáquina: {(string.IsNullOrWhiteSpace(Machine)?"—":Machine)}\nPosición: {(string.IsNullOrWhiteSpace(Position)?"—":Position)}\n\n{CatalogSummary}\nAgujero: {(Bore>0?$"Ø{Bore:0.#########}{(Keyway?" + chavetero":"")}":"No aplica")}\nPrisioneros: {SetScrews?.Count??0}\nTaladros: {ExtraHoles?.Count??0}\nCajeados: {Recesses?.Count??0}";
    public string UpdatedDisplay => UpdatedUtc.Year<2000?"Guardado en una versión anterior":$"Actualizado {UpdatedUtc.ToLocalTime():dd/MM/yyyy HH:mm}";
}

public readonly record struct GeometryValidation(bool IsValid,string Message)
{
    public static GeometryValidation Ok(string message="Posición válida")=>new(true,message);
    public static GeometryValidation Error(string message)=>new(false,message);
}

public static class MachiningGeometry
{
    public const string LateralEntry = "Lateral (radial)";
    public static bool IsRadial(ExtraHole hole)=>hole.Direction==LateralEntry;
    // Basic external ISO metric root, not a tolerance or a strength calculation.
    public static double ThreadRootDiameter(AxialElement e)=>e.Diameter-17*Math.Sqrt(3)/24*e.ThreadPitch;
    public static double RadialTravel(AxialElement e,double angle)=>OuterRadius(e,angle)+OuterRadius(e,angle+180);
    public static AxialElement? Element(Part part,string id)=>part.Elements.FirstOrDefault(x=>x.Id==id);
    public static double TotalLength(Part part)=>part.Elements.Sum(x=>x.AxialLength);
    public static double ElementStart(Part part,string id){double x=0;foreach(var e in part.Elements){if(e.Id==id)return x;x+=e.AxialLength;}return double.NaN;}
    public static double GlobalAxial(Part part,string id,double local)=>ElementStart(part,id)+local;
    public static double ToolRadius(string size){string digits=size.Trim().TrimStart('M','m','Ø','ø').Trim();return NumericInput.TryParse(digits,out var d)&&d>0?d/2:0;}
    public static double OuterRadius(AxialElement e,double angle)
    {
        double half=e.Diameter/2;if(e.Section!="square"){double dot=Math.Cos((angle-e.FlatAngle)*Math.PI/180);return e.FlatEnabled&&dot>0?Math.Max(0,Math.Min(half,(e.FlatRemaining-half)/dot)):half;}double a=angle*Math.PI/180;double factor=Math.Max(Math.Abs(Math.Sin(a)),Math.Abs(Math.Cos(a)));return factor<.001?half:half/factor;
    }
    public static double InnerRadius(Part part,double globalAxial)
    {
        double total=TotalLength(part),inner=Math.Max(0,part.Bore/2);
        if(part.DocumentType=="shaft"){double at=0;inner=0;foreach(var e in part.Elements){if(globalAxial<=at+e.AxialLength+.001){inner=ShaftBoreDiameter(part,e)/2;break;}at+=e.AxialLength;}}
        foreach(var r in part.Recesses){double fromFace=r.Side.StartsWith("Izq")?globalAxial:total-globalAxial;if(fromFace<-.001||fromFace>r.Depth+.001)continue;double t=r.Depth<=.001?1:Math.Clamp(fromFace/r.Depth,0,1);double dia=r.EntranceDiameter+(r.BottomDiameter-r.EntranceDiameter)*t;inner=Math.Max(inner,dia/2);}return inner;
    }
    public static double ShaftBoreDiameter(Part part,AxialElement element)=>part.ShaftSingleBore?Math.Max(0,part.Bore):Math.Max(0,element.AxialBoreDiameter);
    public static GeometryValidation ValidateShaftBore(Part part,AxialElement element,double diameter)
    {
        if(!double.IsFinite(diameter)||diameter<0)return GeometryValidation.Error("El diámetro debe ser un número no negativo.");double limit=element.ExternalThread?ThreadRootDiameter(element):element.Diameter;if(limit<=0||diameter>=limit-.001)return GeometryValidation.Error(element.ExternalThread?$"El agujero alcanza el fondo teórico de la rosca (Ø{limit:0.#########}). Reduce el agujero o el paso.":$"El agujero debe ser menor que la sección de {limit:0.#########} mm.");if(element.FlatEnabled&&diameter>0&&diameter/2>=element.FlatRemaining-element.Diameter/2-.001)return GeometryValidation.Error("El planificado abriría el agujero axial: aumenta la medida restante o reduce el agujero.");return GeometryValidation.Ok(diameter<=0?"Tramo macizo":$"Agujero axial Ø{diameter:0.#########} mm");
    }
    public static GeometryValidation ValidateRecess(Part part,Recess recess)
    {
        if(part.Elements.Count==0)return GeometryValidation.Error("La pieza no tiene elementos.");
        if(recess.Side is not ("Izquierda" or "Derecha")||!double.IsFinite(recess.Depth)||!double.IsFinite(recess.EntranceDiameter)||!double.IsFinite(recess.BottomDiameter)||recess.Depth<=0||recess.Depth>TotalLength(part))return GeometryValidation.Error("Revisa la cara, profundidad y diámetros del cajeado.");
        bool left=recess.Side=="Izquierda";double at=0;foreach(var e in left?part.Elements:part.Elements.Reverse())
        {
            if(at>=recess.Depth)break;double end=Math.Min(at+e.AxialLength,recess.Depth),bore=FinishingGeometry.Bore(part,e),outer=MachinableOuterRadius(e,0)*2;
            double Diameter(double x)=>recess.EntranceDiameter+(recess.BottomDiameter-recess.EntranceDiameter)*x/recess.Depth;
            if(Math.Min(Diameter(at),Diameter(end))<bore-.001||Math.Max(Diameter(at),Diameter(end))>=outer-.001)return GeometryValidation.Error($"El cajeado debe respetar el agujero Ø{bore:0.#########} y el material exterior de {e.Label}.");at+=e.AxialLength;
        }
        return GeometryValidation.Ok($"Válido desde cara {(left?"izquierda":"derecha")} · profundidad {recess.Depth:0.#########} mm");
    }
    public static double MachinableOuterRadius(AxialElement e,double angle)
    {
        if(e.Type=="body")return OuterRadius(e,angle);if(e.Family=="gear")return Math.Max(0,e.Module*(e.Teeth-2.5)/2);if(e.Family=="mesh")return Math.Max(0,(e.MeshPitchDiameter>0?e.MeshPitchDiameter/2:DrawingMetrics.Outer(e)/2)-Math.Max(e.MeshWire,.5));return Math.Max(0,DrawingMetrics.Pitch(e)/2-e.RollerDiameter/2);
    }
    public static GeometryValidation ValidateScrew(Part part,SetScrew screw)
    {
        if(!double.IsFinite(screw.LocalAxial)||!double.IsFinite(screw.Angle)||ToolRadius(screw.Thread)<=0)return GeometryValidation.Error("Revisa posición, ángulo y métrica del prisionero.");
        var e=Element(part,screw.ElementId);if(e is null)return GeometryValidation.Error("Selecciona un cuerpo o tramo válido.");if(e.Type!="body")return GeometryValidation.Error("Los prisioneros solo pueden mecanizarse en cuerpos o tramos.");
        double tool=ToolRadius(screw.Thread);
        if(screw.LocalAxial-tool<-.001||screw.LocalAxial+tool>e.Length+.001)return GeometryValidation.Error($"El alojamiento completo debe quedar dentro del tramo: centro entre {tool:0.#########} y {e.Length-tool:0.#########} mm.");
        double start=ElementStart(part,e.Id);
        foreach(double local in FinishingGeometry.Samples(part,e).Concat(new[]{screw.LocalAxial-tool,screw.LocalAxial,screw.LocalAxial+tool}).Where(x=>x>=screw.LocalAxial-tool&&x<=screw.LocalAxial+tool))
        {
            double global=start+Math.Clamp(local,.001,e.Length-.001),outer=FinishingGeometry.ExteriorAt(part,e,local,OuterRadius(e,screw.Angle)),inner=FinishingGeometry.InteriorAt(part,e,local,InnerRadius(part,global));
            if(outer<=inner+.5)return GeometryValidation.Error("El alojamiento invade un hueco o no tiene pared suficiente después de cajeados/acabados.");
        }
        return GeometryValidation.Ok($"Válido · {screw.LocalAxial:0.#########} mm dentro de {e.Label}");
    }
    public static GeometryValidation ValidateHole(Part part,ExtraHole hole)
    {
        if(hole.ThroughWholePart&&(hole.Kind!="Pasante"||IsRadial(hole)))return GeometryValidation.Error("Pasante por toda la pieza solo se admite para un taladro Pasante desde una cara. Desactiva esa opción o corrige el tipo/entrada.");
        InternalThreads.NormalizeInactive(hole);
        var conflict=MechanicalChecks.HoleConflict(part,hole);if(!conflict.IsValid)return conflict;
        var thread=InternalThreads.Validate(hole);if(!thread.IsValid)return thread;
        var e=Element(part,hole.ElementId);if(e is null)return GeometryValidation.Error("Selecciona una corona, cuerpo o tramo válido.");
        double tool=ToolRadius(hole.Size),clearance=hole.Kind=="Avellanado"?tool*1.8:tool,length=e.AxialLength;
        if(!double.IsFinite(tool)||tool<=0)return GeometryValidation.Error("Indica un diámetro o rosca reconocible.");
        if(!double.IsFinite(hole.Angle)||!double.IsFinite(hole.Depth)||!double.IsFinite(hole.LocalAxial)||!double.IsFinite(hole.Radius)||hole.Radius<0)return GeometryValidation.Error("Revisa los valores de posición y profundidad.");
        if(IsRadial(hole))
        {
            if(e.Type!="body")return GeometryValidation.Error("La entrada lateral requiere un cuerpo/buje o tramo; para una corona selecciona su cara.");
            if(hole.LocalAxial-clearance<-.001||hole.LocalAxial+clearance>length+.001)return GeometryValidation.Error($"El taladro completo debe quedar dentro del tramo: centro entre {clearance:0.#########} y {length-clearance:0.#########} mm.");
            double outer=OuterRadius(e,hole.Angle),innerRadial=InnerRadius(part,GlobalAxial(part,e.Id,hole.LocalAxial)),travel=RadialTravel(e,hole.Angle);
            if(clearance>=e.Diameter/2||outer<=innerRadial+.001)return GeometryValidation.Error("No hay material exterior suficiente en la entrada lateral.");
            if(hole.Kind!="Pasante"&&(hole.Depth<=0||hole.Depth>travel+.001))return GeometryValidation.Error($"Profundidad radial fuera del tramo: mayor que 0 y hasta {travel:0.#########} mm.");
            if(part.ShaftKeyways.Any(k=>k.ElementId==e.Id&&Math.Abs(Math.IEEERemainder(k.Angle-hole.Angle,360))<.1&&hole.LocalAxial+tool>k.LocalAxial&&hole.LocalAxial-tool<k.LocalAxial+k.Length))return GeometryValidation.Error("La entrada coincide con un chavetero exterior. Cambia la posición o el ángulo.");
            var bottom=MaterialGeometry.BlindBottom(part,hole);if(!bottom.IsValid)return bottom;
            return GeometryValidation.Ok($"Entrada lateral · {hole.LocalAxial:0.#########} mm desde el inicio de {e.Label} · {hole.Angle:0.#########}°");
        }
        if(hole.Direction is not ("Cara izquierda" or "Cara derecha"))return GeometryValidation.Error("Selecciona una entrada válida.");
        if(!MechanicalChecks.ContainsDisk(e,hole.Angle,hole.Radius,clearance))return GeometryValidation.Error("El diámetro completo del taladro sale del material de la sección (incluido cuadrado/planificado). Reduce el radio o el diámetro.");
        if(hole.Kind!="Pasante"&&(hole.Depth<=0||hole.Depth>length))return GeometryValidation.Error($"Profundidad fuera del elemento: usa 0–{length:0.#########} mm.");
        if(hole.Kind=="Pasante"&&hole.ThroughWholePart)return ValidateWholeHole(part,hole,e,clearance,tool);
        double start=ElementStart(part,e.Id),cut=hole.Kind=="Pasante"?length:hole.Depth;
        // Sample every crossed bore/recess transition, not just two potentially ambiguous segment boundaries.
        double a=hole.Direction=="Cara derecha"?start+length-cut:start,b=hole.Direction=="Cara derecha"?start+length:start+cut;
        double inset=Math.Min(.002,cut/4);var samples=new List<double>{a+inset,b-inset};double total=TotalLength(part);
        foreach(var r in part.Recesses){double x=r.Side.StartsWith("Izq")?r.Depth:total-r.Depth;if(x>a&&x<b){samples.Add(x-.0001);samples.Add(x+.0001);}}
        foreach(double local in FinishingGeometry.Samples(part,e)){double x=start+local;if(x>=a&&x<=b)samples.Add(Math.Clamp(x,a+inset,b-inset));}
        double inner=samples.Max(x=>FinishingGeometry.InteriorAt(part,e,x-start,InnerRadius(part,x))),outerFace=samples.Min(x=>FinishingGeometry.ExteriorAt(part,e,x-start,MachinableOuterRadius(e,hole.Angle)));
        if(inner>0&&hole.Radius-tool<inner-.001)return GeometryValidation.Error($"Invade el agujero/cajeado existente: radio mínimo {inner+tool:0.#########} mm.");
        if(hole.Radius+clearance>outerFace+.001)return GeometryValidation.Error($"Alcanza dientes o queda fuera: radio máximo {Math.Max(0,outerFace-clearance):0.#########} mm.");
        if(e.FlatEnabled&&!ShaftSurfaceGeometry.ContainsDisk(e,hole.Angle,hole.Radius,clearance))return GeometryValidation.Error("El taladro queda fuera del material después del planificado.");
        if(e.ExternalThread&&hole.Radius+tool>=ThreadRootDiameter(e)/2-.001)return GeometryValidation.Error("El taladro alcanza el fondo teórico de la rosca exterior.");
        if(!hole.ThroughWholePart)
        {
            int index=part.Elements.IndexOf(e);var closer=hole.Direction=="Cara izquierda"?part.Elements.Take(index):part.Elements.Skip(index+1);
            foreach(var near in closer){double exterior=near.Type=="crown"?DrawingMetrics.Outer(near)/2:OuterRadius(near,hole.Angle),voidRadius=FinishingGeometry.Bore(part,near)/2;if(hole.Radius-clearance<exterior-.001&&hole.Radius+clearance>voidRadius+.001)return GeometryValidation.Error("La cara del elemento está tapada por otro cuerpo/corona. Selecciona una cara accesible o usa entrada lateral.");}
        }
        var floor=MaterialGeometry.BlindBottom(part,hole);if(!floor.IsValid)return floor;
        return GeometryValidation.Ok(hole.Radius==0?$"Centrado en la cara de {e.Label}":$"Válido en {e.Label} · zona radial {inner:0.#########}–{outerFace:0.#########} mm");
    }
    static GeometryValidation ValidateWholeHole(Part part,ExtraHole h,AxialElement selected,double clearance,double tool)
    {
        bool left=h.Direction=="Cara izquierda";if(selected!=(left?part.Elements.First():part.Elements.Last()))return GeometryValidation.Error("Un pasante por toda la pieza debe empezar en un elemento extremo.");
        double start=0;foreach(var e in part.Elements){foreach(double local in FinishingGeometry.Samples(part,e).Concat(new[]{.002,e.AxialLength/2,e.AxialLength-.002})){double inner=FinishingGeometry.InteriorAt(part,e,local,InnerRadius(part,start+Math.Clamp(local,.001,e.AxialLength-.001)));double outer=FinishingGeometry.ExteriorAt(part,e,local,MachinableOuterRadius(e,h.Angle));if(h.Radius+clearance>outer+.001||!MechanicalChecks.ContainsDisk(e,h.Angle,h.Radius,clearance)||inner>0&&h.Radius-tool<inner-.001)return GeometryValidation.Error($"El pasante invade un hueco o sale del material en {e.Label}.");}start+=e.AxialLength;}
        return GeometryValidation.Ok("Pasante validado a lo largo de todos los elementos de la pieza.");
    }
    public static GeometryValidation ValidateShaftKeyway(Part part,ShaftKeyway keyway)
    {
        if(new[]{keyway.LocalAxial,keyway.Angle,keyway.Length,keyway.Width,keyway.Depth}.Any(v=>!double.IsFinite(v)))return GeometryValidation.Error("Revisa los valores numéricos del chavetero.");
        var e=Element(part,keyway.ElementId);if(e is null)return GeometryValidation.Error("Selecciona un tramo válido.");if(e.Type!="body"||e.Section!="round")return GeometryValidation.Error("El chavetero solo puede asociarse a un tramo circular.");if(keyway.Width<=0||keyway.Width>=e.Diameter)return GeometryValidation.Error($"El ancho debe estar entre 0 y {e.Diameter:0.#########} mm.");if(keyway.Depth<=0||keyway.Depth>=e.Diameter/2)return GeometryValidation.Error($"La profundidad debe estar entre 0 y {e.Diameter/2:0.#########} mm.");if(keyway.Length<=0)return GeometryValidation.Error("La longitud debe ser mayor que cero.");if(keyway.LocalAxial<0||keyway.LocalAxial+keyway.Length>e.Length+.001)return GeometryValidation.Error($"El chavetero debe quedar dentro de 0–{e.Length:0.#########} mm del tramo.");
        var caps=MaterialGeometry.KeywayCaps(part,keyway);double endAllowance=(caps.Left?keyway.Width/2:0)+(caps.Right?keyway.Width/2:0);
        if(keyway.Length<endAllowance-.001)return GeometryValidation.Error("La longitud total es insuficiente para los extremos redondeados.");
        var wall=MechanicalChecks.KeywayWall(part,keyway);if(!wall.IsValid)return wall;
        var conflict=MaterialGeometry.KeywayConflict(part,keyway);if(!conflict.IsValid)return conflict;
        return GeometryValidation.Ok($"Válido · {keyway.LocalAxial:0.#########}–{keyway.LocalAxial+keyway.Length:0.#########} mm en {e.Label}");
    }
    public static bool VisibleFromFace(Part part,string elementId,string face,double angle)
    {
        int target=part.Elements.ToList().FindIndex(x=>x.Id==elementId);if(target<0)return false;var e=part.Elements[target];double radius=OuterRadius(e,angle);IEnumerable<AxialElement> closer=face=="left"?part.Elements.Take(target):part.Elements.Skip(target+1);return !closer.Any(x=>(x.Type=="crown"?DrawingMetrics.Outer(x)/2:OuterRadius(x,angle))>=radius-.01);
    }
    public static bool FeatureVisibleFromFace(Part part,string elementId,string face,double angle,double radius,double clearance=0)
    {
        int target=part.Elements.ToList().FindIndex(x=>x.Id==elementId);if(target<0)return false;IEnumerable<AxialElement> closer=face=="left"?part.Elements.Take(target):part.Elements.Skip(target+1);return !closer.Any(x=>(x.Type=="crown"?DrawingMetrics.Outer(x)/2:OuterRadius(x,angle))>=radius-clearance-.01);
    }
}

public partial class MainWindow : Window
{
    sealed record ChainSpec(string Code, double Pitch, double Roller, double Width, int Rows);
    public sealed record MeshSpec(double Pitch, double Wire, double Outer, int Teeth, double PitchDiameter, string Shaft)
    { public string Display => $"{Pitch:0.#########} × {Wire:0.#########} · Z{Teeth} · Ø{Outer:0.#########} · eje {Shaft}"; }
    static readonly ChainSpec[] Chains =
    [
        new("05B-1",8,5,2.8,1), new("05B-2",8,5,8.3,2), new("05B-3",8,5,13.9,3),
        new("06B-1",9.525,6.35,5.3,1), new("06B-2",9.525,6.35,15.4,2), new("06B-3",9.525,6.35,25.5,3),
        new("08B-1",12.7,8.51,7.2,1), new("08B-2",12.7,8.51,21,2), new("08B-3",12.7,8.51,34.8,3),
        new("10B-1",15.875,10.16,9.2,1), new("10B-2",15.875,10.16,25.6,2), new("10B-3",15.875,10.16,42.2,3),
        new("12B-1",19.05,12.07,11.1,1), new("12B-2",19.05,12.07,30.3,2), new("12B-3",19.05,12.07,49.8,3),
        new("16B-1",25.4,15.88,16.2,1), new("16B-2",25.4,15.88,47.7,2), new("16B-3",25.4,15.88,79.6,3),
        new("20B-1",31.75,19.05,18.5,1), new("20B-2",31.75,19.05,54.6,2), new("20B-3",31.75,19.05,91,3)
    ];
    public static readonly MeshSpec[] MeshStandards =
    [
        new(4.24,.89,31.75,20,27.43,"1/2\""),new(4.24,.89,50.80,34,46.99,"3/4\""),new(4.24,1.27,50.80,34,46.99,"1\""),
        new(5.64,.89,50.80,25,45.72,"3/4\""),new(5.64,.89,76.20,39,71.12,"3/4\""),new(5.64,1.27,76.20,39,71.12,"1\""),
        new(6.35,1.27,31.75,13,27.43,"1/2\""),new(6.35,1.27,50.80,22,44.96,"3/4\""),new(6.35,1.27,76.20,35,71.12,"3/4\""),new(6.35,1.27,76.20,35,71.12,"1\""),
        new(7.26,1.27,31.75,12,27.43,"1/2\""),new(7.26,1.27,31.75,12,27.43,"5/8\""),new(7.26,1.27,31.75,12,27.43,"3/4\""),new(7.26,1.27,50.80,20,45.72,"3/4\""),
        new(7.26,1.57,50.80,20,45.72,"1\""),new(7.26,1.57,76.20,29,68.58,"3/4\""),new(7.26,1.57,76.20,29,68.58,"1\""),
        new(12.7,1.83,41.40,8,32.51,"3/4\""),new(12.7,1.83,50.80,11,44.96,"3/4\""),new(12.7,1.83,76.20,17,68.58,"3/4\""),new(12.7,2.34,76.20,17,68.58,"1\""),new(12.7,2.34,107.95,24,97.28,"1\""),
        new(20.32,2.34,76.20,10,65.53,"3/4\""),new(20.32,2.34,107.95,15,99.31,"1\"")
    ];
    readonly string dataFile = TestMode.Active ? System.IO.Path.Combine(TestMode.ConfigFolder, "documents.json") : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CroquizadorEjesYPinones", "documents.json");
    CatalogStore catalogStore;
    DataStorageService? storage;
    string? storageError;
    readonly ObservableCollection<Part> catalogItems = [];
    readonly ObservableCollection<NormalizedCatalogItem> normalizedItems = [];
    List<Part> catalogAll = [];
    string? notifiedRecovery;
    readonly DocumentEditing editing=new();
    Func<Part,EditDecision>? pendingChoice=null;
    Part current = new(); bool binding; Point dragStart; AxialElement? dragged; string frontFace = "left"; DragPreviewAdorner? dragPreview; AdornerLayer? dragLayer;
    public MainWindow():this(null){}
    public MainWindow(CatalogStore? store)
    {
        InitializeComponent();catalogStore=store??new CatalogStore(dataFile);CatalogList.ItemsSource=catalogItems;NormalizedList.ItemsSource=normalizedItems;BuildNormalizedCatalog();Closing+=(_,e)=>{if(!IsEnabled||!ConfirmLeave()||!AssemblyView.ConfirmLeave(true))e.Cancel=true;};
        if(store is null)Loaded+=(_,_)=>
        {
            try{storage=DataStorageService.CreateDefault();storage.Initialize();catalogStore=storage.Store();if(storage.InitializationNotice is { } notice)AppNoticeWindow.Show(this,"Carpeta de datos preparada",notice);StartRecovery();StartDrive();}
            catch(Exception ex){storageError=ex.Message;AppNoticeWindow.Show(this,"Revisa la carpeta de datos",ex.Message+"\n\nAbre Configuración para elegir una ruta válida. No se guardarán piezas hasta resolverlo.",true);}
        };
    }
    bool ConfirmLeave()
    {
        if(EditorView.Visibility!=Visibility.Visible)return true;PullForm();if(!editing.HasChanges(current))return true;
        var choice=pendingChoice?.Invoke(current)??AppNoticeWindow.Ask(this,"Cambios sin guardar",$"{current.Code} · {current.NameOrFallback()}\n\nHas modificado esta pieza. ¿Quieres guardar los cambios antes de salir?\nGenerar un PDF no guarda la pieza en el catálogo.");
        if(choice==EditDecision.Cancel)return false;if(choice==EditDecision.Discard)return ClearDraft();
        return PersistCurrent(false);
    }
    bool PersistCurrent(bool notify)
    {
        try
        {
            EnsureStorage();PullForm();GeometryCode.Validate(current);
            try{catalogStore.Upsert(current);}
            catch(StaleDocumentException ex)
            {
                // Con Google Drive el código o la propia pieza pueden haber llegado antes desde otro dispositivo: el trabajo no se pierde.
                if(!ex.CodeTaken)
                {
                    if(AppNoticeWindow.Ask(this,"Hay una versión más reciente",$"{current.Code} se ha guardado después desde otro sitio.\n\nPuedes guardar lo tuyo como una copia, con otro código. No se sustituye nada.","Guardar como copia",null,"Cancelar")!=EditDecision.Save)return false;
                    current.DocumentId=Guid.NewGuid().ToString("N");current.Name=$"{current.NameOrFallback()} (copia)";
                }
                string old=current.Code;current.Code=catalogStore.NextCode(current.DocumentType);current.UpdatedUtc=DateTime.UtcNow;catalogStore.Upsert(current);BindForm();
                AppNoticeWindow.Show(this,"Guardada con otro código",$"{old} ya estaba en el catálogo. Esta pieza pasa a ser {current.Code}.");notify=false;
            }
            editing.Accept(current);ClearDraft();if(notify)AppNoticeWindow.Show(this,"Pieza guardada",$"{current.Code} · {current.NameOrFallback()}\n\nModelo paramétrico guardado en el catálogo local.");return true;
        }
        catch(Exception ex){AppNoticeWindow.Show(this,"Error de guardado",ex.Message,true);return false;}
    }
    void Mirror_Click(object sender,RoutedEventArgs e){PullForm();var selected=AxialList.SelectedItem;DocumentEditing.Mirror(current);BindForm();AxialList.SelectedItem=selected;}
    void EnsureStorage(){if(storageError is not null)throw new System.IO.IOException("Configura primero una carpeta de datos válida.\n"+storageError);}
    public string DataFolderPath => storage?.Paths.Root ?? System.IO.Path.GetDirectoryName(catalogStore.FilePath)!;
    void OpenDataFolder_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            EnsureStorage();string folder=DataFolderPath;
            if(!System.IO.Directory.Exists(folder))throw new System.IO.DirectoryNotFoundException("La carpeta configurada no está disponible:\n"+folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder){UseShellExecute=true});
        }
        catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo abrir la carpeta",ex.Message,true);}
    }
    void Settings_Click(object sender,RoutedEventArgs e)
    {
        try{storage??=DataStorageService.CreateDefault(false);var window=new SettingsWindow(storage){Owner=this};if(window.ShowDialog()==true&&window.Applied){catalogStore=storage.Store();storageError=null;catalogAll=[];draftTimer?.Stop();drafts=null;StartRecovery();if(CatalogView.Visibility==Visibility.Visible)RefreshCatalog();AppNoticeWindow.Show(this,"Configuración guardada","Carpeta de datos:\n"+storage.Paths.Root+"\n\nLos datos anteriores se conservan en su ubicación original."+(storage.InitializationNotice is null?"":"\n\n"+storage.InitializationNotice));}}
        catch(Exception ex){AppNoticeWindow.Show(this,"Configuración",ex.Message,true);}
    }
    void ImportCode_Click(object sender,RoutedEventArgs e)
    {
        PullForm();var dialog=new ImportCodeWindow(current.DocumentType,current){Owner=this};if(dialog.ShowDialog()==true&&dialog.Imported is { } imported)
        {
            try{ApplyImportedGeometry(imported);}catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo importar",ex.Message,true);}
        }
    }
    public bool ApplyImportedGeometry(Part imported)
    {
        EnsureStorage();GeometryCode.Validate(imported);if(imported.DocumentType!=current.DocumentType)throw new System.IO.InvalidDataException("El tipo de pieza no corresponde al editor abierto.");if(!ConfirmLeave())return false;
        imported.Code=NextCode(imported.DocumentType);current=imported;ShowEditor();BindForm();editing.MarkUnsaved();return true;
    }

    void NewSprocket_Click(object sender, RoutedEventArgs e) => OpenNew("sprocket");
    void NewShaft_Click(object sender, RoutedEventArgs e) => OpenNew("shaft");

    void OpenNew(string type)
    {
        if(!ConfirmLeave())return;
        string code;try{code=NextCode(type);}catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo crear la pieza",ex.Message,true);return;}
        current = new Part { DocumentType = type, Code = code };
        if (type == "shaft") { current.Bore = 0; current.Keyway = false; current.Elements.Add(new AxialElement { Label = "Tramo 1", Diameter = 35, Length = 40 }); current.Elements.Add(new AxialElement { Label = "Tramo 2", Diameter = 50, Length = 80 }); current.Elements.Add(new AxialElement { Label = "Tramo 3", Diameter = 30, Length = 35 }); EditorTitle.Text = $"Editor de eje de máquina · V{AppVersion.Current}"; AddCrownButton.Visibility = Visibility.Collapsed; }
        else { var left=new AxialElement { Label = "Cuerpo izquierdo", Diameter = 45, Length = 20 }; current.Elements.Add(left); current.Elements.Add(new AxialElement { Type = "crown", Label = "Corona", Family = "chain", Teeth = 19, Width = 7.2, ChainCode = "08B-1", Pitch = 12.7, RollerDiameter = 8.51 }); current.Elements.Add(new AxialElement { Label = "Cuerpo derecho", Diameter = 45, Length = 10 }); current.SetScrews.Add(new SetScrew { ElementId=left.Id,Thread="M6",Angle=0,LocalAxial=10 }); EditorTitle.Text = $"Editor de piñón · V{AppVersion.Current}"; AddCrownButton.Visibility = Visibility.Visible; }
        ShowEditor();BindForm();editing.Accept(current);
    }
    string NextCode(string type)
    {
        EnsureStorage();
        return catalogStore.NextCode(type);
    }
    void BindForm()
    {
        current.SetScrews ??= []; current.ExtraHoles ??= []; current.Recesses ??= []; current.ShaftKeyways ??=[]; current.Elements ??= []; current.Edges??=[];current.Grooves??=[];
        NormalizeMachiningLinks();
        ShowUsedIn(current); binding = true; CodeBox.Text = current.Code; NameBox.Text = current.Name; MachineBox.Text = current.Machine; PositionBox.Text = current.Position; NotesBox.Text = current.Notes; BoreBox.Text = current.Bore.ToString("0.#########"); ShaftSingleBoreBox.IsChecked=current.ShaftSingleBore;ShaftBoreBox.Text=current.Bore.ToString("0.#########"); KeywayBox.IsChecked = current.Keyway; KeyWidthBox.Text = current.KeyWidth.ToString("0.#########"); KeyDepthBox.Text=current.KeyDepth.ToString("0.#########"); MaterialBox.Text = current.Material; TreatmentBox.Text = current.Treatment; HardnessBox.Text = current.Hardness; FinishBox.Text = current.Finish; AxialList.ItemsSource = current.Elements; frontFace = "left"; TechnicalTabs.Visibility=current.DocumentType=="shaft"?Visibility.Collapsed:Visibility.Visible;ShaftTechnicalTabs.Visibility=current.DocumentType=="shaft"?Visibility.Visible:Visibility.Collapsed;TechnicalTabs.SelectedIndex = 0;ShaftTechnicalTabs.SelectedIndex=0; binding = false; AxialList.SelectedItem = current.Elements.FirstOrDefault(x=>x.Type=="crown") ?? current.Elements.FirstOrDefault(); UpdateFaceButtons(); RefreshAll();
    }
    void NormalizeMachiningLinks()
    {
        if(current.SchemaVersion>=7)return; // Only legacy migration may supply absent associations.
        foreach(var e in current.Elements)if(string.IsNullOrWhiteSpace(e.Id))e.Id=Guid.NewGuid().ToString("N");var bodies=current.Elements.Where(x=>x.Type=="body").ToList();
        foreach(var s in current.SetScrews)if(MachiningGeometry.Element(current,s.ElementId) is null){double cursor=0;var target=bodies.FirstOrDefault();foreach(var e in current.Elements){if(e.Type=="body"&&s.Axial>=cursor&&s.Axial<=cursor+e.Length){target=e;s.LocalAxial=Math.Clamp(s.Axial-cursor,0,e.Length);break;}cursor+=e.AxialLength;}if(target is not null){s.ElementId=target.Id;if(s.LocalAxial<=0)s.LocalAxial=Math.Min(5,target.Length/2);}}
        foreach(var h in current.ExtraHoles)
        {
            if(MachiningGeometry.Element(current,h.ElementId) is null&&(current.Elements.FirstOrDefault(x=>x.Type=="crown")??bodies.FirstOrDefault()) is { } target)h.ElementId=target.Id;
            if(h.Direction is "Radial" or "Axial pasante" || string.IsNullOrWhiteSpace(h.Direction))h.Direction=h.Side.StartsWith("Der",StringComparison.OrdinalIgnoreCase)?"Cara derecha":"Cara izquierda";
            var element=MachiningGeometry.Element(current,h.ElementId);if(current.SchemaVersion<7&&h.Depth<=0&&element is not null)h.Depth=Math.Min(5,element.AxialLength/2);
        }
    }
    void PullForm()
    {
        if (binding) return; current.Name = NameBox.Text; current.Machine = MachineBox.Text; current.Position = PositionBox.Text; current.Notes = NotesBox.Text;
        if(current.DocumentType=="shaft")
        {
            current.ShaftSingleBore=ShaftSingleBoreBox.IsChecked==true;
            if(current.ShaftSingleBore)current.Bore=ReadNumber(ShaftBoreBox);
        }
        else
        {
            current.Material=MaterialBox.Text;current.Treatment=TreatmentBox.Text;current.Hardness=HardnessBox.Text;current.Finish=FinishBox.Text;
            current.Keyway=KeywayBox.IsChecked==true;
            current.Bore=ReadNumber(BoreBox);
            current.KeyWidth=ReadNumber(KeyWidthBox);
            current.KeyDepth=ReadNumber(KeyDepthBox);
        }
    }
    void RefreshAll()
    {
        ScheduleCadPrefetch();
        shaftSurfaceRefresh?.Invoke();
        AxialList.Items.Refresh(); FrontDrawing.Part = current; SideDrawing.Part = current; FrontDrawing.FrontFace = frontFace; FrontDrawing.InvalidateVisual(); SideDrawing.InvalidateVisual(); RenderMachining(); RenderRecesses();RenderShaftKeyways();RenderShaftBores(); RenderPhoto();RenderShaftExtras();RenderFinishing();
        var total = current.Elements.Sum(x => x.AxialLength);if(current.DocumentType=="shaft"){var max=current.Elements.Count==0?0:current.Elements.Max(x=>x.Diameter);var bore=current.ShaftSingleBore?(current.Bore>0?$"Único Ø{current.Bore:0.#########} mm":"Macizo"):$"Por tramos ({current.Elements.Count(x=>x.AxialBoreDiameter>0)} perforados)";SummaryText.Text=$"Tipo: Eje de máquina\nTramos: {current.Elements.Count}\nLongitud total: {total:0.#########} mm\nSección máxima: {max:0.#########} mm\nAgujero axial: {bore}\nCajeados: {current.Recesses.Count}\nChaveteros: {current.ShaftKeyways.Count}";}else{var crown=current.Elements.FirstOrDefault(x=>x.Type=="crown"); var family=crown is null?"—":crown.Family=="gear"?"Engranaje por módulo":crown.Family=="mesh"?"Banda metálica":$"Cadena {crown.ChainCode}"; var crownData=crown is null?"":$"\nDientes: {crown.Teeth}\nØ exterior: {DrawingMetrics.Outer(crown):0.###} mm\nAncho corona: {crown.Width:0.#########} mm"; SummaryText.Text = $"Tipo: {family}{crownData}\nLongitud total: {total:0.#########} mm\nAgujero: {(current.Bore > 0 ? $"Ø{current.Bore:0.#########}{(current.Keyway?" + chavetero":"")}" : "No aplica")}\nPrisioneros: {current.SetScrews.Count} · Taladros: {current.ExtraHoles.Count}\nMaterial: {(string.IsNullOrWhiteSpace(current.Material)?"Sin indicar":current.Material)}";}
    }
    void RefreshDrawingOnly(){FrontDrawing.FrontFace=frontFace;FrontDrawing.InvalidateVisual();SideDrawing.InvalidateVisual();}
    void Axial_SelectionChanged(object sender, SelectionChangedEventArgs e) { RenderElementEditor(); if(IsInitialized&&AxialList.SelectedItem is not null){if(current.DocumentType=="shaft")ShaftTechnicalTabs.SelectedIndex=0;else TechnicalTabs.SelectedIndex=0;} }
    void RenderElementEditor()
    {
        shaftSurfaceRefresh=null;
        var target=current.DocumentType=="shaft"?ShaftElementPanel:ElementPanel;target.Children.Clear(); if (AxialList.SelectedItem is not AxialElement item) { target.Children.Add(new TextBlock { Text = "Selecciona un elemento del perfil axial.", Foreground = System.Windows.Media.Brushes.SlateGray }); return; }
        target.Children.Add(Label("Nombre")); var name = Box(item.Label); name.TextChanged += (_, _) => { item.Label = name.Text; RefreshAll(); }; target.Children.Add(name);
        if (item.Type == "crown")
        {
            target.Children.Add(Label("Familia")); var family = new ComboBox { ItemsSource = new[] { "Cadena", "Engranaje por módulo", "Banda metálica" }, SelectedIndex = item.Family == "gear" ? 1 : item.Family == "mesh" ? 2 : 0 }; family.SelectionChanged += (_, _) => { item.Family = family.SelectedIndex == 1 ? "gear" : family.SelectedIndex == 2 ? "mesh" : "chain"; if(item.Family=="mesh") ApplyMesh(item, item.MeshIndex); else if(item.Family=="chain"){var spec=Chains.First(x=>x.Code=="08B-1");item.ChainCode=spec.Code;item.Pitch=spec.Pitch;item.RollerDiameter=spec.Roller;item.Rows=spec.Rows;item.Width=spec.Width;item.OuterDiameter=0;} RefreshAll(); RenderElementEditor(); }; target.Children.Add(family);
            if (item.Family == "chain")
            {
                target.Children.Add(Label("Cadena normalizada")); var chain = new ComboBox { ItemsSource = Chains.Select(x => x.Code), SelectedItem = item.ChainCode }; chain.SelectionChanged += (_, _) => { var spec = Chains.First(x => x.Code == (string)chain.SelectedItem); item.ChainCode = spec.Code; item.Pitch = spec.Pitch; item.RollerDiameter = spec.Roller; item.Rows = spec.Rows; item.Width = spec.Width; item.OuterDiameter = 0; RefreshAll(); RenderElementEditor(); }; target.Children.Add(chain);
                target.Children.Add(InfoTag($"NORMALIZADO   paso {item.Pitch:0.###} mm · rodillo Ø{item.RollerDiameter:0.#########} mm"));
            }
            if (item.Family == "mesh")
            {
                target.Children.Add(Label(item.MeshIndex<0?"Geometría personalizada importada · elegir norma para sustituirla":"Referencia normalizada del PDF")); var mesh = new ComboBox { ItemsSource = MeshStandards.Select(x=>x.Display), SelectedIndex = item.MeshIndex<0?-1:Math.Clamp(item.MeshIndex,0,MeshStandards.Length-1) }; mesh.SelectionChanged += (_,_) => { if(mesh.SelectedIndex<0)return;ApplyMesh(item,mesh.SelectedIndex); RefreshAll(); RenderElementEditor(); }; target.Children.Add(mesh);
                target.Children.Add(InfoTag($"NORMALIZADO   Ø exterior {item.OuterDiameter:0.#########} · Ø primitivo {item.MeshPitchDiameter:0.#########} · eje {item.MeshShaft}"));
            }
            if(item.Family != "mesh") { target.Children.Add(Label("Número de dientes (de 6 a 120)")); target.Children.Add(NumericInput.Teeth(item.Teeth,v=>{item.Teeth=v;RefreshAll();})); }
            if (item.Family == "gear") { target.Children.Add(Label("Módulo")); AddNumberBox(item.Module, v => item.Module = v); target.Children.Add(InfoTag($"CALCULADO   Ø primitivo {item.Module * item.Teeth:0.#########} · Ø exterior {item.Module * (item.Teeth + 2):0.#########}")); }
            if (item.Family != "mesh") { target.Children.Add(Label("Ø exterior medido (opcional)")); var outer = Box(item.OuterDiameter > 0 ? item.OuterDiameter.ToString("0.#########") : ""); outer.TextChanged += (_, _) => { item.OuterDiameter = string.IsNullOrWhiteSpace(outer.Text)?0:ReadNumber(outer); RefreshAll(); }; target.Children.Add(outer); }
            target.Children.Add(Label("Ancho de corona (mm)")); AddNumberBox(item.Width, v => item.Width = v);
            // Hasta la 1.8.37 la tabla daba 8,7 y 14,6 mm: con esas filas la cadena puede no entrar. La pieza guardada no se cambia sola.
            if(item.Family=="chain"&&(item.ChainCode=="05B-2"&&item.Width==8.7||item.ChainCode=="05B-3"&&item.Width==14.6))target.Children.Add(new TextBlock{Text=$"Este ancho venía de una tabla equivocada. Para {item.ChainCode} pon {(item.Rows==2?"8,3":"13,9")} mm.",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Firebrick,Margin=new Thickness(0,0,0,9)});
        }
        else
        {
            target.Children.Add(Label("Sección")); var section = new ComboBox { ItemsSource = new[] { "Circular", "Cuadrada" }, SelectedIndex = item.Section == "square" ? 1 : 0 }; section.SelectionChanged += (_, _) => { item.Section = section.SelectedIndex == 1 ? "square" : "round"; RefreshAll();RenderElementEditor(); }; target.Children.Add(section);
            target.Children.Add(Label(item.Section == "square" ? "Lado (mm)" : "Diámetro (mm)")); AddNumberBox(item.Diameter, v => item.Diameter = v); target.Children.Add(Label("Longitud (mm)")); AddNumberBox(item.Length, v => item.Length = v);
            if(current.DocumentType=="shaft")RenderShaftSurfaceEditor(target,item);
        }
        PropertyUi.Compact(target);
    }
    TextBlock Label(string text) => new() { Text = text, Foreground = System.Windows.Media.Brushes.DarkSlateGray, Tag = "label" };
    Border InfoTag(string text) => new() { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(232,243,252)), CornerRadius = new CornerRadius(4), Padding = new Thickness(8,5,8,5), Margin = new Thickness(0,0,0,9), Child = new TextBlock { Text = text, Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(29,100,153)), FontSize = 11, TextWrapping = TextWrapping.Wrap } };
    TextBox Box(string text) => new() { Text = text };
    static void ApplyMesh(AxialElement item,int index){index=Math.Clamp(index,0,MeshStandards.Length-1);var m=MeshStandards[index];item.MeshIndex=index;item.Pitch=m.Pitch;item.MeshWire=m.Wire;item.OuterDiameter=m.Outer;item.Teeth=m.Teeth;item.MeshPitchDiameter=m.PitchDiameter;item.MeshShaft=m.Shaft;item.Rows=1;if(item.Width<=0)item.Width=20;}
    public static double ReadNumber(TextBox box)
    {
        bool valid=NumericInput.TryParse(box.Text,out var value);
        box.BorderBrush=valid?new SolidColorBrush(Color.FromRgb(159,195,223)):Brushes.Firebrick;
        box.ToolTip=valid?null:"Introduce un número válido. No se guardará el valor anterior.";
        return valid?value:double.NaN;
    }
    void AddNumberBox(double value, Action<double> set) { var box = Box(value.ToString("0.#########")); box.TextChanged += (_, _) => { set(ReadNumber(box)); RefreshAll(); }; (current.DocumentType=="shaft"?ShaftElementPanel:ElementPanel).Children.Add(box); }
    void AddBody_Click(object sender, RoutedEventArgs e) { current.Elements.Add(new AxialElement { Label = current.DocumentType == "shaft" ? $"Tramo {current.Elements.Count+1}" : "Cuerpo nuevo" });AxialList.SelectedItem=current.Elements.Last(); RefreshAll(); }
    void AddCrown_Click(object sender, RoutedEventArgs e) { current.Elements.Add(new AxialElement { Type = "crown", Label = "Corona nueva", Family = "chain", ChainCode = "08B-1", Pitch = 12.7, RollerDiameter = 8.51, Teeth = 20, Width = 7.2 }); RefreshAll(); }
    void Delete_Click(object sender, RoutedEventArgs e) { if (AxialList.SelectedItem is AxialElement item){current.Elements.Remove(item);foreach(var k in current.ShaftKeyways.Where(k=>k.ElementId==item.Id).ToList())current.ShaftKeyways.Remove(k);foreach(var s in current.SetScrews.Where(s=>s.ElementId==item.Id).ToList())current.SetScrews.Remove(s);foreach(var h in current.ExtraHoles.Where(h=>h.ElementId==item.Id).ToList())current.ExtraHoles.Remove(h);foreach(var f in current.Edges.Where(f=>f.ElementId==item.Id).ToList())current.Edges.Remove(f);foreach(var g in current.Grooves.Where(g=>g.ElementId==item.Id).ToList())current.Grooves.Remove(g);} RefreshAll(); RenderElementEditor(); }
    void GeneralChanged(object sender, RoutedEventArgs e) { PullForm(); RefreshAll(); }
    void FrontLeft_Click(object sender, RoutedEventArgs e) { frontFace = "left"; UpdateFaceButtons(); RefreshDrawingOnly(); }
    void FrontRight_Click(object sender, RoutedEventArgs e) { frontFace = "right"; UpdateFaceButtons(); RefreshDrawingOnly(); }
    void UpdateFaceButtons(){if(!IsInitialized)return;void Paint(Button b,bool on){b.Background=on?new SolidColorBrush(Color.FromRgb(22,136,212)):new SolidColorBrush(Color.FromRgb(238,246,252));b.BorderBrush=on?new SolidColorBrush(Color.FromRgb(22,136,212)):new SolidColorBrush(Color.FromRgb(207,226,240));b.Foreground=on?Brushes.White:new SolidColorBrush(Color.FromRgb(22,96,154));}Paint(FrontLeftButton,frontFace=="left");Paint(FrontRightButton,frontFace=="right");}
    void AddRecess_Click(object sender, RoutedEventArgs e) { current.Recesses.Add(new Recess { Side = frontFace == "left" ? "Izquierda" : "Derecha", EntranceDiameter = Math.Max(current.Bore + 12, 40), BottomDiameter = Math.Max(current.Bore + 12, 40), Depth = 6 }); TechnicalTabs.SelectedIndex=1; RefreshAll(); }
    void AddShaftRecess_Click(object sender,RoutedEventArgs e)
    {
        if(current.Elements.Count==0)return;bool left=frontFace=="left";var face=left?current.Elements.First():current.Elements.Last();double bore=MachiningGeometry.ShaftBoreDiameter(current,face),outer=face.Diameter;double diameter=Math.Min(outer-1,Math.Max(bore+4,outer*.65));
        if(diameter<=bore){AppNoticeWindow.Show(this,"Cajeado","No hay espesor suficiente entre el agujero axial y la sección exterior.",true);return;}
        current.Recesses.Add(new Recess{Side=left?"Izquierda":"Derecha",EntranceDiameter=diameter,BottomDiameter=diameter,Depth=Math.Min(6,face.AxialLength)});ShaftTechnicalTabs.SelectedIndex=1;RefreshAll();
    }
    void AddScrew_Click(object sender, RoutedEventArgs e) { var body=AxialList.SelectedItem as AxialElement;if(body?.Type!="body")body=current.Elements.FirstOrDefault(x=>x.Type=="body");if(body is null){AppNoticeWindow.Show(this,"Prisionero","Añade primero un cuerpo o tramo.");return;}current.SetScrews.Add(new SetScrew { ElementId=body.Id,Thread="M6",Angle=0,LocalAxial=Math.Round(body.Length/2,1)}); if(current.DocumentType=="shaft")ShaftTechnicalTabs.SelectedIndex=2;else TechnicalTabs.SelectedIndex=2; RefreshAll(); }
    void AddHole_Click(object sender, RoutedEventArgs e) { var element=AxialList.SelectedItem as AxialElement??current.Elements.FirstOrDefault(x=>x.Type=="crown")??current.Elements.FirstOrDefault();if(element is null){AppNoticeWindow.Show(this,"Taladro","Añade primero una corona, cuerpo o tramo.");return;}double tool=4,inner=MachiningGeometry.InnerRadius(current,MachiningGeometry.ElementStart(current,element.Id)+element.AxialLength/2),outer=MachiningGeometry.MachinableOuterRadius(element,0),low=inner+tool,high=outer-tool,radius=Math.Round(low+Math.Max(0,high-low)*.72,1);current.ExtraHoles.Add(new ExtraHole{ElementId=element.Id,Direction="Cara izquierda",Depth=Math.Min(5,element.AxialLength/2),Radius=current.DocumentType=="shaft"&&inner==0?0:radius,LocalAxial=element.AxialLength/2}); if(current.DocumentType=="shaft")ShaftTechnicalTabs.SelectedIndex=2;else TechnicalTabs.SelectedIndex=2; RefreshAll(); }
    void AddShaftKeyway_Click(object sender,RoutedEventArgs e)
    {
        var element=AxialList.SelectedItem as AxialElement;if(element?.Type!="body"||element.Section!="round")element=current.Elements.FirstOrDefault(x=>x.Type=="body"&&x.Section=="round");if(element is null){AppNoticeWindow.Show(this,"Chavetero","Añade o selecciona primero un tramo circular.");return;}double length=Math.Min(20,element.Length);current.ShaftKeyways.Add(new ShaftKeyway{ElementId=element.Id,Width=Math.Min(8,element.Diameter*.25),Depth=Math.Min(3.3,element.Diameter*.12),Length=length,LocalAxial=0,Angle=0});ShaftTechnicalTabs.SelectedIndex=2;RefreshAll();
    }
    void RenderMachining()
    {
        var bodies=current.Elements.Where(x=>x.Type=="body").ToList();var machinable=current.Elements.ToList();var screwPanel=current.DocumentType=="shaft"?ShaftScrewPanel:SetScrewPanel;var holePanel=current.DocumentType=="shaft"?ShaftHolePanel:ExtraHolePanel;screwPanel.Children.Clear();
        for(int i=0;i<current.SetScrews.Count;i++)
        {
            int index=i;var s=current.SetScrews[i];var card=Card();var panel=new StackPanel();var remove=RemoveButton();remove.Click+=(_,_)=>{current.SetScrews.RemoveAt(index);RefreshAll();};panel.Children.Add(CardHeader($"Prisionero {i+1}",remove));
            var element=new ComboBox{ItemsSource=bodies,DisplayMemberPath=nameof(AxialElement.MachiningDisplay),SelectedItem=MachiningGeometry.Element(current,s.ElementId)};panel.Children.Add(Field("Cuerpo / tramo mecanizado",element));
            var grid=FieldsGrid(3);var thread=new ComboBox{ItemsSource=new[]{"M4","M5","M6","M8","M10","M12","M16"},SelectedItem=s.Thread};var angle=Box(s.Angle.ToString("0.#########"));var axial=Box(s.LocalAxial.ToString("0.#########"));AddGrid(grid,Field("Rosca",thread),0);AddGrid(grid,Field("Ángulo (°)",angle),1);AddGrid(grid,Field("Posición dentro del tramo (mm)",axial),2);panel.Children.Add(grid);
            var status=ValidationText();panel.Children.Add(status);void Validate(){PaintValidation(card,status,MachiningGeometry.ValidateScrew(current,s));RefreshDrawingOnly();}
            element.SelectionChanged+=(_,_)=>{if(element.SelectedItem is AxialElement e){s.ElementId=e.Id;s.LocalAxial=Math.Clamp(s.LocalAxial,0,e.Length);axial.Text=s.LocalAxial.ToString("0.#########");}Validate();};thread.SelectionChanged+=(_,_)=>{if(thread.SelectedItem is string v)s.Thread=v;Validate();};angle.TextChanged+=(_,_)=>{s.Angle=NumericInput.TryParse(angle.Text,out var v)?v:double.NaN;Validate();};axial.TextChanged+=(_,_)=>{s.LocalAxial=NumericInput.TryParse(axial.Text,out var v)?v:double.NaN;Validate();};Validate();card.Child=panel;screwPanel.Children.Add(card);
        }
        if(current.SetScrews.Count==0)screwPanel.Children.Add(EmptyText("Sin prisioneros"));

        holePanel.Children.Clear();
        for(int i=0;i<current.ExtraHoles.Count;i++)
        {
            int index=i;var h=current.ExtraHoles[i];var card=Card();var panel=new StackPanel();var remove=RemoveButton();remove.Click+=(_,_)=>{current.ExtraHoles.RemoveAt(index);RefreshAll();};panel.Children.Add(CardHeader($"Taladro / rosca {i+1}",remove));
            var first=FieldsGrid(2);var element=new ComboBox{ItemsSource=machinable,DisplayMemberPath=nameof(AxialElement.MachiningDisplay),SelectedItem=MachiningGeometry.Element(current,h.ElementId)};var direction=new ComboBox{ItemsSource=new[]{"Cara izquierda","Cara derecha",MachiningGeometry.LateralEntry},SelectedItem=string.IsNullOrWhiteSpace(h.Direction)?"Cara izquierda":h.Direction};AddGrid(first,Field("Elemento mecanizado",element),0);AddGrid(first,Field("Entrada del mecanizado",direction),1);panel.Children.Add(first);
            var top=FieldsGrid(3);var kind=new ComboBox{ItemsSource=new[]{"Pasante","Ciego","Rosca","Avellanado"},SelectedItem=h.Kind};var size=Box(h.Size);var angle=Box(h.Angle.ToString("0.#########"));AddGrid(top,Field("Tipo",kind),0);AddGrid(top,Field("Ø / rosca",size),1);AddGrid(top,Field("Ángulo (°)",angle),2);panel.Children.Add(top);
            var bottom=FieldsGrid(2);var radius=Box(h.Radius.ToString("0.#########"));var axial=Box(h.LocalAxial.ToString("0.#########"));var depth=Box(h.Depth.ToString("0.#########"));var radiusField=Field("Radio al eje (mm) · 0 = centrado",radius);var axialField=Field("Desde inicio del tramo (mm)",axial);AddGrid(bottom,radiusField,0);AddGrid(bottom,axialField,0);AddGrid(bottom,Field("Profundidad (ciego / rosca)",depth),1);panel.Children.Add(bottom);
            var guidance=EmptyText("");guidance.TextWrapping=TextWrapping.Wrap;guidance.FontSize=11;panel.Children.Add(guidance);var status=ValidationText();panel.Children.Add(status);
            Action? threadRefresh=null;
            void Validate(){threadRefresh?.Invoke();bool radial=MachiningGeometry.IsRadial(h);radiusField.Visibility=radial?Visibility.Collapsed:Visibility.Visible;axialField.Visibility=radial?Visibility.Visible:Visibility.Collapsed;depth.IsEnabled=h.Kind!="Pasante";guidance.Text=radial?"Posición medida desde el inicio del tramo. 0° arriba · 90° lateral. La entrada se calcula en la superficie real.":"Radio 0 centra el taladro en la cara. El ángulo sitúa los taladros descentrados.";PaintValidation(card,status,MachiningGeometry.ValidateHole(current,h));RefreshDrawingOnly();}
            threadRefresh=RenderInternalThreadEditor(panel,h,Validate);
            double Value(TextBox box)=>NumericInput.TryParse(box.Text,out var v)&&double.IsFinite(v)?v:double.NaN;
            element.SelectionChanged+=(_,_)=>{if(element.SelectedItem is AxialElement e)h.ElementId=e.Id;Validate();};direction.SelectionChanged+=(_,_)=>{if(direction.SelectedItem is string v)h.Direction=v;InternalThreads.OptionsChanged(h);radius.Text=h.Radius.ToString("0.#########");axial.Text=h.LocalAxial.ToString("0.#########");Validate();};kind.SelectionChanged+=(_,_)=>{if(kind.SelectedItem is string v)h.Kind=v;InternalThreads.OptionsChanged(h);depth.Text=h.Depth.ToString("0.#########");Validate();};size.TextChanged+=(_,_)=>{h.Size=size.Text;Validate();};angle.TextChanged+=(_,_)=>{h.Angle=Value(angle);Validate();};radius.TextChanged+=(_,_)=>{h.Radius=Value(radius);Validate();};axial.TextChanged+=(_,_)=>{h.LocalAxial=Value(axial);Validate();};depth.TextChanged+=(_,_)=>{h.Depth=Value(depth);Validate();};Validate();card.Child=panel;holePanel.Children.Add(card);
        }
        if(current.ExtraHoles.Count==0)holePanel.Children.Add(EmptyText("Sin taladros adicionales"));
    }
    void RenderShaftKeyways()
    {
        if(!IsInitialized)return;ShaftKeywayPanel.Children.Clear();var circular=current.Elements.Where(x=>x.Type=="body"&&x.Section=="round").ToList();
        for(int i=0;i<current.ShaftKeyways.Count;i++)
        {
            int index=i;var keyway=current.ShaftKeyways[i];var card=Card();var panel=new StackPanel();var remove=RemoveButton();remove.Click+=(_,_)=>{current.ShaftKeyways.RemoveAt(index);RefreshAll();};panel.Children.Add(CardHeader($"Chavetero {i+1}",remove));
            var element=new ComboBox{ItemsSource=circular,DisplayMemberPath=nameof(AxialElement.MachiningDisplay),SelectedItem=MachiningGeometry.Element(current,keyway.ElementId)};panel.Children.Add(Field("Tramo circular",element));
            var dimensions=FieldsGrid(3);var width=Box(keyway.Width.ToString("0.#########"));var depth=Box(keyway.Depth.ToString("0.#########"));var length=Box(keyway.Length.ToString("0.#########"));AddGrid(dimensions,Field("Ancho (mm)",width),0);AddGrid(dimensions,Field("Profundidad (mm)",depth),1);AddGrid(dimensions,Field("Longitud (mm)",length),2);panel.Children.Add(dimensions);
            var location=FieldsGrid(2);var axial=Box(keyway.LocalAxial.ToString("0.#########"));var angle=Box(keyway.Angle.ToString("0.#########"));AddGrid(location,Field("Inicio dentro del tramo (mm)",axial),0);AddGrid(location,Field("Ángulo (°)",angle),1);panel.Children.Add(location);
            var status=ValidationText();panel.Children.Add(status);void Validate(){PaintValidation(card,status,MachiningGeometry.ValidateShaftKeyway(current,keyway));RefreshDrawingOnly();}
            element.SelectionChanged+=(_,_)=>{if(element.SelectedItem is AxialElement e){keyway.ElementId=e.Id;keyway.Length=Math.Min(keyway.Length,e.Length);keyway.LocalAxial=Math.Clamp(keyway.LocalAxial,0,Math.Max(0,e.Length-keyway.Length));length.Text=keyway.Length.ToString("0.#########");axial.Text=keyway.LocalAxial.ToString("0.#########");}Validate();};width.TextChanged+=(_,_)=>{keyway.Width=ReadNumber(width);Validate();};depth.TextChanged+=(_,_)=>{keyway.Depth=ReadNumber(depth);Validate();};length.TextChanged+=(_,_)=>{keyway.Length=ReadNumber(length);Validate();};axial.TextChanged+=(_,_)=>{keyway.LocalAxial=ReadNumber(axial);Validate();};angle.TextChanged+=(_,_)=>{keyway.Angle=ReadNumber(angle);Validate();};Validate();card.Child=panel;ShaftKeywayPanel.Children.Add(card);
        }
        if(current.ShaftKeyways.Count==0)ShaftKeywayPanel.Children.Add(EmptyText("Sin chaveteros"));
    }
    void RenderShaftExtras()
    {
        if(!IsInitialized||current.DocumentType!="shaft")return;
        ShaftMaterialPanel.Children.Clear();
        foreach(var field in new (string Label,string Value,Action<string> Set)[]{("Material",current.Material,v=>current.Material=v),("Tratamiento",current.Treatment,v=>current.Treatment=v),("Dureza",current.Hardness,v=>current.Hardness=v),("Acabado",current.Finish,v=>current.Finish=v)}){var box=Box(field.Value);box.TextChanged+=(_,_)=>field.Set(box.Text);ShaftMaterialPanel.Children.Add(Field(field.Label,box));}PropertyUi.Columns(ShaftMaterialPanel);
        ShaftInternalKeyPanel.Children.Clear();
        var enabled=new CheckBox{Content="Chavetero interior del agujero axial",IsChecked=current.ShaftInternalKeyway,FontWeight=FontWeights.SemiBold};ShaftInternalKeyPanel.Children.Add(enabled);
        var grid=FieldsGrid(2);var width=Box(current.KeyWidth.ToString("0.#########"));var depth=Box(current.KeyDepth.ToString("0.#########"));AddGrid(grid,Field("Ancho (mm)",width),0);AddGrid(grid,Field("Profundidad (mm)",depth),1);ShaftInternalKeyPanel.Children.Add(grid);
        var status=ValidationText();ShaftInternalKeyPanel.Children.Add(status);
        void Validate(){grid.IsEnabled=current.ShaftInternalKeyway;var valid=ValidateInteriorKeyway(current);status.Text=valid.Message;status.Foreground=valid.IsValid?Brushes.DarkGreen:Brushes.Firebrick;RefreshDrawingOnly();}
        enabled.Checked+=(_,_)=>{current.ShaftInternalKeyway=true;Validate();};enabled.Unchecked+=(_,_)=>{current.ShaftInternalKeyway=false;Validate();};width.TextChanged+=(_,_)=>{current.KeyWidth=ReadNumber(width);Validate();};depth.TextChanged+=(_,_)=>{current.KeyDepth=ReadNumber(depth);Validate();};Validate();
        ShaftInternalKeyPanel.Children.Add(new TextBlock{Text="Longitudinal en los tramos perforados, a 0° (arriba). No se aplica a tramos macizos.",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.SlateGray,Margin=new Thickness(0,8,0,0)});
    }
    public static GeometryValidation ValidateInteriorKeyway(Part part)
    {
        bool shaft=part.DocumentType=="shaft";
        if(!(shaft?part.ShaftInternalKeyway:part.Keyway))return GeometryValidation.Ok("Sin chavetero interior.");
        double Bore(AxialElement e)=>shaft?MachiningGeometry.ShaftBoreDiameter(part,e):part.Bore;
        var bored=part.Elements.Where(e=>Bore(e)>0).ToList();
        if(!shaft&&part.Bore==0)return GeometryValidation.Ok("Sin agujero.");
        if(bored.Count==0)return GeometryValidation.Error("Añade un agujero axial antes del chavetero interior.");
        if(!double.IsFinite(part.KeyWidth)||!double.IsFinite(part.KeyDepth)||part.KeyWidth<=0||part.KeyDepth<=0||bored.Any(e=>
            part.KeyWidth>=Bore(e)|| (e.Type=="body"&&e.Section=="square" ? Bore(e)/2+part.KeyDepth>=e.Diameter/2 : Math.Sqrt(Math.Pow(part.KeyWidth/2,2)+Math.Pow(Bore(e)/2+part.KeyDepth,2))>=MachiningGeometry.MachinableOuterRadius(e,0)) ))return GeometryValidation.Error("El chavetero interior alcanza el exterior o no cabe en el agujero. Revisa ancho y profundidad.");
        return GeometryValidation.Ok("Chavetero interior válido en los tramos perforados.");
    }
    void ShaftBoreModeChanged(object sender,RoutedEventArgs e)
    {
        if(binding||current.DocumentType!="shaft")return;current.ShaftSingleBore=ShaftSingleBoreBox.IsChecked==true;RenderShaftBores();RefreshDrawingOnly();
    }
    void ShaftBoreChanged(object sender,TextChangedEventArgs e)
    {
        if(binding||current.DocumentType!="shaft"||!current.ShaftSingleBore)return;current.Bore=ReadNumber(ShaftBoreBox);RenderShaftBores();RefreshDrawingOnly();
    }
    void RenderShaftBores()
    {
        if(!IsInitialized)return;bool shaft=current.DocumentType=="shaft";ShaftSingleBorePanel.Visibility=shaft&&current.ShaftSingleBore?Visibility.Visible:Visibility.Collapsed;ShaftPerSegmentBorePanel.Visibility=shaft&&!current.ShaftSingleBore?Visibility.Visible:Visibility.Collapsed;if(!shaft)return;
        ShaftPerSegmentBorePanel.Children.Clear();
        if(current.ShaftSingleBore)
        {
            var validations=current.Elements.Select(e=>MachiningGeometry.ValidateShaftBore(current,e,current.Bore)).ToList();bool valid=validations.All(v=>v.IsValid);ShaftBoreBox.BorderBrush=new SolidColorBrush(valid?Color.FromRgb(175,195,213):Color.FromRgb(208,73,73));ShaftBoreBox.ToolTip=valid?"Agujero longitudinal válido en todos los tramos":validations.First(v=>!v.IsValid).Message;return;
        }
        foreach(var element in current.Elements)
        {
            var card=Card();var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(135)});var label=new StackPanel{Children={new TextBlock{Text=element.Label,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromRgb(24,67,100))},new TextBlock{Text=$"Sección {element.Diameter:0.#########} × longitud {element.AxialLength:0.#########} mm",FontSize=11,Foreground=Brushes.SlateGray}}};var box=Box(element.AxialBoreDiameter.ToString("0.#########"));var field=Field("Ø axial (mm)",box);Grid.SetColumn(field,1);row.Children.Add(label);row.Children.Add(field);var panel=new StackPanel();panel.Children.Add(row);var status=ValidationText();panel.Children.Add(status);void Validate(){var result=MachiningGeometry.ValidateShaftBore(current,element,element.AxialBoreDiameter);PaintValidation(card,status,result);RefreshDrawingOnly();}box.TextChanged+=(_,_)=>{element.AxialBoreDiameter=ReadNumber(box);Validate();};Validate();card.Child=panel;ShaftPerSegmentBorePanel.Children.Add(card);
        }
        if(current.Elements.Count==0)ShaftPerSegmentBorePanel.Children.Add(EmptyText("Añade un tramo para definir su agujero axial."));
    }
    void RenderRecesses()
    {
        var target=current.DocumentType=="shaft"?ShaftRecessPanel:RecessPanel;target.Children.Clear();
        for(int i=0;i<current.Recesses.Count;i++)
        {
            int index=i; var recess=current.Recesses[i]; var card=Card(); var panel=new StackPanel();
            var side=new ComboBox{ItemsSource=new[]{"Izquierda","Derecha"},SelectedItem=recess.Side,ToolTip="Cara de entrada"};
            var entrance=Box(recess.EntranceDiameter.ToString("0.#########")); entrance.ToolTip="Ø de entrada";
            var bottom=Box(recess.BottomDiameter.ToString("0.#########")); bottom.ToolTip="Ø de fondo";
            var remove=RemoveButton();
            var status=ValidationText();void Validate(){PaintValidation(card,status,MachiningGeometry.ValidateRecess(current,recess));RefreshDrawingOnly();}
            side.SelectionChanged+=(_,_)=>{recess.Side=(string)side.SelectedItem;Validate();};
            entrance.TextChanged+=(_,_)=>{recess.EntranceDiameter=ReadNumber(entrance);Validate();};
            bottom.TextChanged+=(_,_)=>{recess.BottomDiameter=ReadNumber(bottom);Validate();};
            remove.Click+=(_,_)=>{current.Recesses.RemoveAt(index);RefreshAll();};
            var depth=Box(recess.Depth.ToString("0.#########")); depth.ToolTip="Profundidad"; depth.TextChanged+=(_,_)=>{recess.Depth=ReadNumber(depth);Validate();};
            panel.Children.Add(CardHeader($"Cajeado {i+1}",remove)); var grid=FieldsGrid(2); AddGrid(grid,Field("Cara",side),0); AddGrid(grid,Field("Profundidad",depth),1); panel.Children.Add(grid); var diameters=FieldsGrid(2); AddGrid(diameters,Field("Ø entrada",entrance),0); AddGrid(diameters,Field("Ø fondo",bottom),1); panel.Children.Add(diameters);panel.Children.Add(status);Validate();card.Child=panel;
            target.Children.Add(card);
        }
        if(current.Recesses.Count==0)target.Children.Add(EmptyText("Sin cajeados"));
    }
    static Border Card()=>new(){BorderBrush=new SolidColorBrush(Color.FromRgb(205,220,231)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Padding=new Thickness(8,6,8,6),Margin=new Thickness(0,3,0,6),Background=new SolidColorBrush(Color.FromRgb(250,252,254))};
    static Grid FieldsGrid(int count){var g=new Grid();for(int i=0;i<count;i++)g.ColumnDefinitions.Add(new ColumnDefinition());return g;}
    static StackPanel Field(string label,Control control)=>PropertyUi.Field(label,control);
    static DockPanel CardHeader(string title,Button remove){var d=new DockPanel{Margin=new Thickness(0,0,0,6),LastChildFill=true};DockPanel.SetDock(remove,Dock.Right);d.Children.Add(remove);var badge=PropertyUi.Badge(PropertyUi.IconForCard(title));DockPanel.SetDock(badge,Dock.Left);d.Children.Add(badge);d.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,Foreground=new SolidColorBrush(Color.FromRgb(24,67,100)),VerticalAlignment=VerticalAlignment.Center});return d;}
    static Button RemoveButton()=>new(){Content="×",Padding=new Thickness(7,1,7,1),MinHeight=25,Margin=new Thickness(3,0,0,0),ToolTip="Eliminar",Foreground=new SolidColorBrush(Color.FromRgb(183,55,55))};
    static TextBlock EmptyText(string text)=>new(){Text=text,Foreground=Brushes.SlateGray,Margin=new Thickness(0,4,0,6),FontStyle=FontStyles.Italic};
    static TextBlock ValidationText()=>new(){Margin=new Thickness(0,4,0,1),Padding=new Thickness(8,5,8,5),TextWrapping=TextWrapping.Wrap,FontSize=12,FontWeight=FontWeights.SemiBold};
    static void PaintValidation(Border card,TextBlock label,GeometryValidation validation){label.Text=(validation.IsValid?"✓  ":"⚠  ")+validation.Message;label.Background=new SolidColorBrush(validation.IsValid?Color.FromRgb(232,247,238):Color.FromRgb(255,238,238));label.Foreground=new SolidColorBrush(validation.IsValid?Color.FromRgb(37,112,69):Color.FromRgb(165,47,47));card.BorderBrush=new SolidColorBrush(validation.IsValid?Color.FromRgb(189,218,202):Color.FromRgb(230,157,157));}
    static void AddGrid(Grid g,UIElement child,int col){Grid.SetColumn(child,col);g.Children.Add(child);}
    void SelectPhoto_Click(object sender,RoutedEventArgs e){var dialog=new OpenFileDialog{Filter="Imágenes|*.jpg;*.jpeg;*.png;*.bmp"};if(dialog.ShowDialog()==true){try{EnsureStorage();current.PhotoPath=storage?.Photos.Import(dialog.FileName)??dialog.FileName;RenderPhoto();}catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo guardar la fotografía",ex.Message,true);}}}
    void RemovePhoto_Click(object sender,RoutedEventArgs e){current.PhotoPath="";RenderPhoto();}
    void RenderPhoto(){try{string path=storage?.Photos.Resolve(current.PhotoPath)??current.PhotoPath;if(!string.IsNullOrWhiteSpace(path)&&System.IO.File.Exists(path)){var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.UriSource=new Uri(path);bitmap.EndInit();bitmap.Freeze();PhotoImage.Source=bitmap;PhotoPlaceholder.Visibility=Visibility.Collapsed;return;}}catch{}PhotoImage.Source=null;PhotoPlaceholder.Visibility=Visibility.Visible;}
    void Axial_PreviewMouseLeftButtonDown(object sender,MouseButtonEventArgs e){dragStart=e.GetPosition(AxialList);dragged=FindItem(e.OriginalSource as DependencyObject);}
    void Axial_PreviewMouseMove(object sender,MouseEventArgs e)
    {
        if(e.LeftButton!=MouseButtonState.Pressed||dragged is null)return;var p=e.GetPosition(AxialList);if(Math.Abs(p.X-dragStart.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(p.Y-dragStart.Y)<SystemParameters.MinimumVerticalDragDistance)return;
        var container=AxialList.ItemContainerGenerator.ContainerFromItem(dragged) as ListBoxItem;dragLayer=AdornerLayer.GetAdornerLayer(AxialList);
        if(container is not null&&dragLayer is not null){dragPreview=new DragPreviewAdorner(AxialList,container);dragPreview.Update(p);dragLayer.Add(dragPreview);container.Opacity=.32;}
        var moving=dragged;int startIndex=current.Elements.IndexOf(moving);
        try{DragDrop.DoDragDrop(AxialList,moving,DragDropEffects.Move);}
        finally
        {
            if(AxialList.ItemContainerGenerator.ContainerFromItem(moving) is ListBoxItem now)now.Opacity=1;if(container is not null)container.Opacity=1;
            if(dragPreview is not null&&dragLayer is not null)dragLayer.Remove(dragPreview);dragPreview=null;dragLayer=null;dragged=null;
            // El orden ya cambió en vivo durante el arrastre; ahora se actualizan dibujos y resumen.
            if(current.Elements.IndexOf(moving)!=startIndex){AxialList.SelectedItem=moving;RefreshAll();}
        }
    }
    void Axial_DragOver(object sender,DragEventArgs e){var p=e.GetPosition(AxialList);if(dragPreview is not null)dragPreview.Update(p);if(dragged is not null)LiveReorder(dragged,p.X);e.Effects=DragDropEffects.Move;e.Handled=true;}
    void Axial_Drop(object sender,DragEventArgs e){e.Handled=true;}
    /// <summary>Reordena al cruzar el centro de otra tarjeta y desliza las demás a su nuevo sitio.</summary>
    void LiveReorder(AxialElement moving,double x)
    {
        int from=current.Elements.IndexOf(moving);if(from<0)return;
        var others=current.Elements.Where(el=>!ReferenceEquals(el,moving)).ToList();
        int to=0;foreach(var el in others){if(AxialList.ItemContainerGenerator.ContainerFromItem(el) is not ListBoxItem c)continue;double center=c.TranslatePoint(new Point(c.ActualWidth/2,0),AxialList).X-(c.RenderTransform is TranslateTransform t?t.X:0);if(x>center)to++;}
        if(to==from)return;
        var before=new Dictionary<AxialElement,double>();foreach(var el in current.Elements)if(AxialList.ItemContainerGenerator.ContainerFromItem(el) is ListBoxItem c)before[el]=c.TranslatePoint(new Point(0,0),AxialList).X;
        current.Elements.Move(from,to);AxialList.UpdateLayout();
        var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
        foreach(var el in current.Elements)
        {
            if(AxialList.ItemContainerGenerator.ContainerFromItem(el) is not ListBoxItem c)continue;
            if(ReferenceEquals(el,moving))c.Opacity=.32;
            if(!before.TryGetValue(el,out var old))continue;double delta=old-c.TranslatePoint(new Point(0,0),AxialList).X;if(Math.Abs(delta)<.5)continue;
            var shift=new TranslateTransform(delta,0);c.RenderTransform=shift;
            shift.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(delta,0,TimeSpan.FromMilliseconds(260)){EasingFunction=ease});
        }
    }
    AxialElement? FindItem(DependencyObject? source){while(source is not null&&source is not ListBoxItem)source=VisualTreeHelper.GetParent(source);return source is ListBoxItem item?item.DataContext as AxialElement:null;}
    void Save_Click(object sender, RoutedEventArgs e)
    {
        PersistCurrent(true);
    }
    async void PreviewCad_Click(object sender,RoutedEventArgs e)
    {
        IsEnabled=false;Mouse.OverrideCursor=Cursors.Wait;
        try{PullForm();GeometryCode.Validate(current);var snapshot=CatalogStore.Clone(current);var model=await Task.Run(()=>CadModelService.Build(snapshot));new CadPreviewWindow(snapshot,model){Owner=this}.Show();}
        catch(Exception ex){IsEnabled=true;Mouse.OverrideCursor=null;AppNoticeWindow.Show(this,"Error del modelo 3D",ex.Message,true);}
        finally{IsEnabled=true;Mouse.OverrideCursor=null;}
    }
    async void ExportPdf_Click(object sender,RoutedEventArgs e)
    {
        // Primero se genera el plano en una carpeta temporal y se enseña; guardar o imprimir se decide en la vista previa.
        PullForm();var safe=string.Join("_",(string.IsNullOrWhiteSpace(current.Name)?current.Code:$"{current.Code} {current.Name}").Split(System.IO.Path.GetInvalidFileNameChars(),StringSplitOptions.RemoveEmptyEntries));
        string folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"CroquizadorPdf");string temp=System.IO.Path.Combine(folder,Guid.NewGuid().ToString("N")[..10]+".pdf");
        IsEnabled=false;Mouse.OverrideCursor=Cursors.Wait;
        try{System.IO.Directory.CreateDirectory(folder);GeometryCode.Validate(current);var snapshot=CatalogStore.Clone(current);await Task.Run(()=>CadModelService.Build(snapshot));PdfExportService.Export(snapshot,temp);IsEnabled=true;Mouse.OverrideCursor=null;
            new PdfPreviewWindow(snapshot,temp,$"{safe}.pdf",storage?.Paths.Plans??""){Owner=this}.Show();}
        catch(Exception ex){IsEnabled=true;Mouse.OverrideCursor=null;try{System.IO.File.Delete(temp);}catch{}AppNoticeWindow.Show(this,"Error al generar PDF",$"No se pudo generar el PDF.\n\n{ex.Message}",true);}
        finally{IsEnabled=true;Mouse.OverrideCursor=null;}
    }
    void Home_Click(object sender, RoutedEventArgs e) { if(!ConfirmLeave()||!LeaveAssemblyContext())return;AssemblyView.Visibility=Visibility.Collapsed;EditorView.Visibility=Visibility.Collapsed;CatalogView.Visibility=Visibility.Collapsed;HomeView.Visibility=Visibility.Visible; }
    void Catalog_Click(object sender, RoutedEventArgs e) { if(!ConfirmLeave()||!LeaveAssemblyContext())return;AssemblyView.Visibility=Visibility.Collapsed;HomeView.Visibility=Visibility.Collapsed;EditorView.Visibility=Visibility.Collapsed;CatalogView.Visibility=Visibility.Visible;RefreshCatalog();RefreshAssemblies(); }
    void CatalogHome_Click(object sender,RoutedEventArgs e){AssemblyView.Visibility=Visibility.Collapsed;CatalogView.Visibility=Visibility.Collapsed;EditorView.Visibility=Visibility.Collapsed;HomeView.Visibility=Visibility.Visible;}
    void CatalogNew_Click(object sender,RoutedEventArgs e)=>OpenNew("sprocket");
    void CatalogNewShaft_Click(object sender,RoutedEventArgs e)=>OpenNew("shaft");
    void CatalogSearchChanged(object sender,TextChangedEventArgs e)=>ApplyCatalogFilter();
    void CatalogTypeFilterChanged(object sender,SelectionChangedEventArgs e){if(IsInitialized)ApplyCatalogFilter();}
    void CatalogSelectionChanged(object sender,SelectionChangedEventArgs e){if(CatalogList.SelectedItem is Part p)FillUsedIn(CatalogUsedInBox,CatalogUsedInText,UsesOf(p));else CatalogUsedInBox.Visibility=Visibility.Collapsed;}
    void CatalogListDoubleClick(object sender,MouseButtonEventArgs e){if(CatalogList.SelectedItem is Part)OpenCatalogSelection();}
    void CatalogEdit_Click(object sender,RoutedEventArgs e)=>OpenCatalogSelection();
    void CatalogDuplicate_Click(object sender,RoutedEventArgs e)
    {
        if(CatalogList.SelectedItem is not Part source)return;try{var copy=CatalogStore.Clone(source);copy.DocumentId=Guid.NewGuid().ToString("N");copy.Code=catalogStore.NextCode(copy.DocumentType);copy.Name=string.IsNullOrWhiteSpace(copy.Name)?"Copia":$"Copia de {copy.Name}";copy.UpdatedUtc=DateTime.UtcNow;catalogStore.Upsert(copy);RefreshCatalog(copy.Code);}catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo duplicar",ex.Message,true);}
    }
    void CatalogDelete_Click(object sender,RoutedEventArgs e)
    {
        if(CatalogList.SelectedItem is not Part selected)return;if(AppNoticeWindow.Ask(this,"Eliminar pieza",$"¿Eliminar {selected.Code} · {selected.CatalogName}?\n\nEsta acción quitará la pieza del catálogo.","Eliminar",null)!=EditDecision.Save)return;try{catalogStore.Delete(selected.Code);RefreshCatalog();}catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo eliminar",ex.Message,true);}
    }
    void OpenCatalogSelection()
    {
        if(CatalogList.SelectedItem is not Part selected||!ConfirmLeave())return;current=CatalogStore.Clone(selected);EditorTitle.Text=current.DocumentType=="shaft"?$"Editor de eje de máquina · V{AppVersion.Current}":$"Editor de piñón · V{AppVersion.Current}";AddCrownButton.Visibility=current.DocumentType=="shaft"?Visibility.Collapsed:Visibility.Visible;ShowEditor();BindForm();editing.Accept(current);
    }
    void ShowEditor(){AssemblyView.Visibility=Visibility.Collapsed;HomeView.Visibility=Visibility.Collapsed;CatalogView.Visibility=Visibility.Collapsed;EditorView.Visibility=Visibility.Visible;}
    void RefreshCatalog(string? selectedCode=null)
    {
        try{EnsureStorage();catalogAll=catalogStore.Load();ReloadAssemblyCache();ApplyCatalogFilter();if(selectedCode is not null)CatalogList.SelectedItem=catalogItems.FirstOrDefault(x=>x.Code==selectedCode);else if(CatalogList.SelectedItem is null)CatalogList.SelectedItem=catalogItems.FirstOrDefault();
            if(catalogStore.RecoverySource is string recovered&&notifiedRecovery!=recovered){notifiedRecovery=recovered;AppNoticeWindow.Show(this,"Catálogo recuperado","El catálogo principal no se podía leer. Se ha abierto la última copia válida:\n\n"+recovered+"\n\nRevisa las piezas antes de guardar. Puedes restaurar otra copia desde Configuración.",true);}}
        catch(Exception ex){AppNoticeWindow.Show(this,"Catálogo",$"No se pudo abrir el catálogo.\n\n{ex.Message}",true);catalogAll=[];ApplyCatalogFilter();}
    }
    void ApplyCatalogFilter()
    {
        if(!IsInitialized)return;string query=CatalogSearchBox.Text.Trim();IEnumerable<Part> result=catalogAll;int filter=CatalogTypeFilter.SelectedIndex;if(filter==1)result=result.Where(x=>x.DocumentType!="shaft");else if(filter==2)result=result.Where(x=>x.DocumentType=="shaft");if(query.Length>0)result=result.Where(x=>Contains(x.Code,query)||Contains(x.Name,query)||Contains(x.Machine,query)||Contains(x.Position,query)||UsedInMatches(x,query));catalogItems.Clear();foreach(var item in result.OrderByDescending(x=>x.UpdatedUtc).ThenByDescending(x=>CodeNumber(x.Code)).ThenBy(x=>x.Code))catalogItems.Add(item);CatalogCountText.Text=$"{catalogItems.Count} {(catalogItems.Count==1?"pieza":"piezas")}";CatalogEmptyText.Visibility=catalogItems.Count==0?Visibility.Visible:Visibility.Collapsed;
    }
    static bool Contains(string? value,string query)=>value?.Contains(query,StringComparison.CurrentCultureIgnoreCase)==true;
    static int CodeNumber(string code)=>CatalogTransfer.CodeNumber(code);
    void BuildNormalizedCatalog()
    {
        normalizedItems.Clear();foreach(var chain in Chains)normalizedItems.Add(new("Cadena serie B",chain.Code,$"Paso {chain.Pitch:0.###} mm · rodillo Ø{chain.Roller:0.#########} mm · {chain.Rows} hilera(s)"));normalizedItems.Add(new("Engranajes por módulo","Módulos normalizados","0,5 · 0,6 · 0,8 · 1 · 1,25 · 1,5 · 2 · 2,5 · 3 · 4 · 5 · 6 · 8 · 10"));foreach(var mesh in MeshStandards)normalizedItems.Add(new("Banda metálica",$"{mesh.Pitch:0.#########} × {mesh.Wire:0.#########} · Z{mesh.Teeth}",$"Ø exterior {mesh.Outer:0.#########} mm · Ø primitivo {mesh.PitchDiameter:0.#########} mm · eje {mesh.Shaft}"));
    }
}

sealed class DragPreviewAdorner : Adorner
{
    readonly VisualBrush brush; readonly Size previewSize; Point position;
    public DragPreviewAdorner(UIElement adornedElement,FrameworkElement source):base(adornedElement){IsHitTestVisible=false;previewSize=new Size(source.ActualWidth,source.ActualHeight);brush=new VisualBrush(source){Opacity=.82,Stretch=Stretch.Fill};}
    public void Update(Point point){position=point;InvalidateVisual();}
    protected override void OnRender(DrawingContext dc){var rect=new Rect(position.X-previewSize.Width/2,position.Y-previewSize.Height/2,previewSize.Width,previewSize.Height);dc.DrawRoundedRectangle(brush,new Pen(new SolidColorBrush(Color.FromRgb(22,136,212)),2),rect,7,7);}
}



