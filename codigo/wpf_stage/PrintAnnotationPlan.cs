namespace CroquizadorWpf;

public sealed record PrintDiameter(AxialElement Element,double Value,string Text,string View,bool Interior=false,bool Recess=false);
public sealed record PrintPosition(AxialElement Element,double From,double To,string Text,string Source,string Reference="");
public sealed record PrintFeature(string Reference,string View,string Kind,AxialElement Element,double Axial,double Angle,double Radius,string Description,object Model);

/// <summary>One owner view per datum; geometry remains present in every projection.</summary>
public sealed class PrintAnnotationPlan
{
    public List<PrintDiameter> Diameters { get; }=[];
    public List<PrintPosition> Positions { get; }=[];
    public List<PrintFeature> Features { get; }=[];
    public PrintAnnotationPlan(Part part)
    {
        var outer=new HashSet<string>();var inner=new HashSet<string>();
        foreach(var e in part.Elements)
        {
            double diameter=e.Type=="crown"?DrawingMetrics.Outer(e):e.Diameter;
            // Exact entered dimensions; derived chain envelope is a theoretical
            // drafting value, not a nine-decimal manufacturing requirement.
            string size=diameter.ToString(e.Type=="crown"&&e.Family=="chain"&&e.OuterDiameter==0?"0.###":"0.#########");
            string text=$"{(e.Type=="body"&&e.Section=="square"?"□":"Ø")}{size}";
            // Cada escalón con su diámetro, en la vista longitudinal (práctica de taller, ISO 129-1).
            if(!e.FlatEnabled)Diameters.Add(new PrintDiameter(e,diameter,text,"side"));
            double bore=part.DocumentType=="shaft"?MachiningGeometry.ShaftBoreDiameter(part,e):part.Bore;
            if(bore>0&&inner.Add($"Ø{bore:0.#########}"))
            {
                double At(AxialElement n)=>part.DocumentType=="shaft"?MachiningGeometry.ShaftBoreDiameter(part,n):part.Bore;
                // Con chavetero, el agujero se acota en la frontal junto a b y d + t2; sin él, en el semicorte.
                bool keyed=part.DocumentType=="shaft"?part.ShaftInternalKeyway:part.Keyway;
                string face=!keyed?"side":Math.Abs(At(part.Elements.First())-bore)<.005?"left":Math.Abs(At(part.Elements.Last())-bore)<.005?"right":"side";
                var owner=face=="left"?part.Elements.First():face=="right"?part.Elements.Last():part.Elements.Where(n=>Math.Abs(At(n)-bore)<.005).MaxBy(n=>n.AxialLength)!;
                Diameters.Add(new PrintDiameter(owner,bore,$"Ø{bore:0.#########}",face,true));
            }
        }
        foreach(var r in part.Recesses.Where(r=>MachiningGeometry.ValidateRecess(part,r).IsValid))
        {
            bool left=r.Side.StartsWith("Izq");var e=left?part.Elements.First():part.Elements.Last();
            Diameters.Add(new PrintDiameter(e,r.EntranceDiameter,$"Cajeado Ø{r.EntranceDiameter:0.#########}",left?"left":"right",true,true));
            if(Math.Abs(r.BottomDiameter-r.EntranceDiameter)>.001)Diameters.Add(new PrintDiameter(e,r.BottomDiameter,$"Fondo Ø{r.BottomDiameter:0.#########}",left?"left":"right",true,true));
            double total=MachiningGeometry.TotalLength(part);
            string reference=$"R{part.Recesses.IndexOf(r)+1}";
            Features.Add(new PrintFeature(reference,left?"left":"right","recess",e,left?0:total,45,r.EntranceDiameter/2,
                $"{reference} · Cajeado Ø{r.EntranceDiameter:0.#########}"+(Math.Abs(r.BottomDiameter-r.EntranceDiameter)>.001?$" → Ø{r.BottomDiameter:0.#########}":"")+$"\nProf. {r.Depth:0.#########}",r));
            Positions.Add(new PrintPosition(e,left?0:total-r.Depth,left?r.Depth:total,$"{r.Depth:0.#########}","recess",reference));
        }
        void Position(string id,double local,string source,string reference)
        {
            if(local<=.001)return;var e=MachiningGeometry.Element(part,id)!;double start=MachiningGeometry.ElementStart(part,id);
            Positions.Add(new PrintPosition(e,start,start+local,$"{local:0.#########}",source,reference));
        }
        foreach(var s in part.SetScrews.Where(s=>MachiningGeometry.ValidateScrew(part,s).IsValid))
        {
            var e=MachiningGeometry.Element(part,s.ElementId)!;string reference=$"S{part.SetScrews.IndexOf(s)+1}";
            Features.Add(new PrintFeature(reference,ScrewView(part,s),"screw",e,MachiningGeometry.GlobalAxial(part,e.Id,s.LocalAxial),s.Angle,MachiningGeometry.OuterRadius(e,s.Angle),$"{reference} · {s.Thread} · {s.Angle:0.#########}°",s));
            Position(s.ElementId,s.LocalAxial,"screw",reference);
        }
        foreach(var g in part.Grooves.Where(g=>FinishingGeometry.Validate(part,g).IsValid))
        {
            var e=MachiningGeometry.Element(part,g.ElementId)!;string reference=$"G{part.Grooves.IndexOf(g)+1}";
            Features.Add(new PrintFeature(reference,"side","groove",e,MachiningGeometry.GlobalAxial(part,e.Id,g.LocalAxial+g.Width/2),0,g.Target=="Interior"?MachiningGeometry.InnerRadius(part,MachiningGeometry.GlobalAxial(part,e.Id,g.LocalAxial)):e.Diameter/2,
                $"{reference} · Ranura {(g.Target=="Interior"?"int.":"ext.")}\n{g.Width:0.#########} × {g.Depth:0.#########}",g));
            Position(g.ElementId,g.LocalAxial,"groove",reference);
        }
        foreach(var k in part.ShaftKeyways.Where(k=>MachiningGeometry.ValidateShaftKeyway(part,k).IsValid))
        {
            var e=MachiningGeometry.Element(part,k.ElementId)!;string reference=$"K{part.ShaftKeyways.IndexOf(k)+1}";
            Features.Add(new PrintFeature(reference,KeywayView(part,k),"keyway",e,MachiningGeometry.GlobalAxial(part,e.Id,k.LocalAxial+k.Length/2),k.Angle,e.Diameter/2,$"{reference} · Chav. {k.Width:0.#########} × {k.Depth:0.#########} · L{k.Length:0.#########}\n{k.Angle:0.#########}°",k));
            Position(k.ElementId,k.LocalAxial,"keyway",reference);
        }
        foreach(var h in part.ExtraHoles.Where(h=>MachiningGeometry.ValidateHole(part,h).IsValid))
        {
            var e=MachiningGeometry.Element(part,h.ElementId)!;string reference=$"T{part.ExtraHoles.IndexOf(h)+1}";
            Features.Add(new PrintFeature(reference,HoleView(part,h),"hole",e,MachiningGeometry.GlobalAxial(part,e.Id,MachiningGeometry.IsRadial(h)?h.LocalAxial:h.Direction=="Cara derecha"?e.AxialLength:0),h.Angle,MachiningGeometry.IsRadial(h)?MachiningGeometry.OuterRadius(e,h.Angle):h.Radius,$"{reference} · {HoleText(h).Replace(" · R","\nR").Replace(" · prof.","\nProf.")}",h));
            if(MachiningGeometry.IsRadial(h))Position(h.ElementId,h.LocalAxial,"radial-hole",reference);
        }
        // Equal coordinates can describe different features: never discard their identity.
        var unique=Positions.GroupBy(p=>(Math.Round(p.From,5),Math.Round(p.To,5))).Select(g=>g.First() with{Reference=string.Join("/",g.Select(p=>p.Reference))}).OrderBy(p=>p.To).ToList();Positions.Clear();Positions.AddRange(unique);
    }
    public static bool FaceVisible(Part part,AxialElement e,string face)=>(face=="left"||face=="right")&&OuterVisible(part,e,face);
    static bool OuterVisible(Part part,AxialElement e,string face)
    {
        if((face=="left"?part.Elements.First():part.Elements.Last()).Id==e.Id)return true;
        int index=part.Elements.IndexOf(e);var nearer=face=="left"?part.Elements.Take(index):part.Elements.Skip(index+1);
        return Enumerable.Range(0,8).Any(i=>{double angle=i*45,radius=e.Type=="crown"?DrawingMetrics.Outer(e)/2:MachiningGeometry.OuterRadius(e,angle);return !nearer.Any(n=>(n.Type=="crown"?DrawingMetrics.Outer(n)/2:MachiningGeometry.OuterRadius(n,angle))>=radius-.01);});
    }
    public static string ScrewView(Part p,SetScrew s)=>MachiningGeometry.VisibleFromFace(p,s.ElementId,"left",s.Angle)?"left":MachiningGeometry.VisibleFromFace(p,s.ElementId,"right",s.Angle)?"right":"side";
    public static string KeywayView(Part p,ShaftKeyway k)
    {
        var e=MachiningGeometry.Element(p,k.ElementId)!;
        return MachiningGeometry.FeatureVisibleFromFace(p,k.ElementId,"left",k.Angle,e.Diameter/2)?"left":MachiningGeometry.FeatureVisibleFromFace(p,k.ElementId,"right",k.Angle,e.Diameter/2)?"right":"side";
    }
    public static string HoleView(Part p,ExtraHole h)
    {
        if(MachiningGeometry.IsRadial(h))return "side";
        if(h.Kind!="Pasante")return h.Direction=="Cara derecha"?"right":"left";
        double clearance=MachiningGeometry.ToolRadius(h.Size);
        return MachiningGeometry.FeatureVisibleFromFace(p,h.ElementId,"left",h.Angle,h.Radius,clearance)?"left":MachiningGeometry.FeatureVisibleFromFace(p,h.ElementId,"right",h.Angle,h.Radius,clearance)?"right":h.Direction=="Cara derecha"?"right":"left";
    }
    public static string HoleText(ExtraHole h)
    {
        string size=h.Kind=="Rosca"?InternalThreads.Label(h):$"Ø{h.Size.TrimStart('M','m','Ø')}";
        string kind=h.Kind=="Rosca"?"":h.Kind=="Pasante"?" · pasante":h.Kind=="Ciego"?" · ciego":" · avellanado";
        string location=MachiningGeometry.IsRadial(h)?$" · {h.Angle:0.#########}°":h.Radius<.001?" · centrado":$" · R{h.Radius:0.#########} · {h.Angle:0.#########}°";
        string countersink="";
        if(h.Kind=="Avellanado")
        {
            double radius=MachiningGeometry.ToolRadius(h.Size),depth=h.Kind=="Pasante"?double.MaxValue:h.Depth;
            double cone=Math.Min(depth,radius*.8),angle=2*Math.Atan(radius*.8/cone)*180/Math.PI;
            countersink=$"\nBoca Ø{radius*3.6:0.#########} × {angle:0.#########}°";
        }
        return size+kind+location+(h.Kind=="Pasante"?h.ThroughWholePart?" · toda la pieza":"":$" · prof. {h.Depth:0.#########}")+countersink;
    }
}
