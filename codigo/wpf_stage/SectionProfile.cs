using System.Windows;
using System.Windows.Media;

namespace CroquizadorWpf;

/// <summary>Semicorte longitudinal por el plano 0° (mitad superior) construido con el
/// mismo modelo paramétrico que alimenta al motor CAD. Coordenadas: x axial, y radial (mm),
/// convertidas a hoja con <c>map</c>. Solo dibujo: no cambia la geometría de la pieza.</summary>
public sealed class SectionProfile
{
    public Geometry Material { get; private set; } = Geometry.Empty;   // contorno del corte
    public Geometry Hatched { get; private set; } = Geometry.Empty;    // material rayado (sin dientes)
    public List<(Point A,Point B)> ThinLines { get; } = [];             // fondo de rosca, diámetro nominal de roscas
    public List<Rect> TeethBands { get; } = [];                         // dientes en corte: no se rayan (ISO 2203)

    const double Tol=.0005;
    readonly Part part;readonly Func<double,double,Point> map;readonly double scale;readonly double plane;

    /// <param name="plane">Ángulo del semiplano de corte: 0 = arriba, 180 = abajo.</param>
    public SectionProfile(Part part,Func<double,double,Point> map,double scale,double plane=0){this.part=part;this.map=map;this.scale=scale;this.plane=plane;Build();}
    bool KeyHere=>AtTop(0);

    /// <summary>Pared interior a 0°: agujero, cajeado y, si hay chavetero interior, su fondo.</summary>
    double InnerTop(double ax)=>InnerTop(part,ax);
    public static double InnerTop(Part part,double ax)
    {
        double inner=MachiningGeometry.InnerRadius(part,ax);if(inner<=0)return inner;
        bool keyed=part.DocumentType=="shaft"?part.ShaftInternalKeyway:part.Keyway;
        return keyed&&part.KeyDepth>0?Math.Max(inner,(part.DocumentType=="shaft"?MachiningGeometry.InnerRadius(part,ax):part.Bore/2)+part.KeyDepth):inner;
    }
    bool AtTop(double angle){double a=(((angle-plane)%360)+360)%360;return a<1||a>359;}
    Rect R(double x0,double r0,double x1,double r1)=>new(map(Math.Min(x0,x1),Math.Max(r0,r1)),map(Math.Max(x0,x1),Math.Min(r0,r1)));
    static Geometry Add(Geometry a,Geometry b)=>a.IsEmpty()?b:Geometry.Combine(a,b,GeometryCombineMode.Union,null,Tol,ToleranceType.Absolute);
    static Geometry Cut(Geometry a,Geometry b)=>a.IsEmpty()?a:Geometry.Combine(a,b,GeometryCombineMode.Exclude,null,Tol,ToleranceType.Absolute);
    Geometry Poly(params (double X,double Y)[] p)
    {
        var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(map(p[0].X,p[0].Y),true,true);foreach(var q in p.Skip(1))c.LineTo(map(q.X,q.Y),true,false);}g.Freeze();return g;
    }

    public static double Root(AxialElement e)
    {
        if(e.Family=="gear")return e.Module*(e.Teeth-2.5);
        if(e.Family=="mesh")return Math.Max(0,DrawingMetrics.Pitch(e)-2*Math.Max(e.MeshWire,1));
        return DrawingMetrics.Pitch(e)-e.RollerDiameter;
    }
    double Outer(AxialElement e)=>e.Type=="crown"?DrawingMetrics.Outer(e)/2:MachiningGeometry.OuterRadius(e,plane);

    void Build()
    {
        Geometry material=Geometry.Empty;double at=0;var teeth=new List<Geometry>();
        foreach(var e in part.Elements)
        {
            double r=Outer(e);material=Add(material,new RectangleGeometry(R(at,0,at+e.AxialLength,r)));
            for(int i=1;i<ChainRows.Count(e);i++){double gap=at+(i-1)*ChainRows.Step(e)+ChainRows.Width(e);material=Cut(material,new RectangleGeometry(R(gap,ChainRows.Floor(e),at+i*ChainRows.Step(e),r+1)));}
            if(e.Type=="crown"){double root=Root(e)/2;if(root>0&&root<r){for(int i=0;i<ChainRows.Count(e);i++){double x=at+i*ChainRows.Step(e),w=ChainRows.Width(e);var band=R(x,root,x+w,r);TeethBands.Add(band);teeth.Add(new RectangleGeometry(band));ThinLines.Add((map(x,root),map(x+w,root)));}}}
            if(e.Type=="body"&&e.ExternalThread){double root=MachiningGeometry.ThreadRootDiameter(e)/2;ThinLines.Add((map(at,root),map(at+e.AxialLength,root)));}
            at+=e.AxialLength;
        }
        double total=at;
        // Agujero y chavetero interior (el chavetero del cubo está a 0°: aparece en el corte).
        if(part.DocumentType!="shaft")
        {
            if(part.Bore>0)material=Cut(material,new RectangleGeometry(R(-1,-1,total+1,part.Bore/2)));
            if(KeyHere&&part.Keyway&&part.Bore>0&&part.KeyDepth>0)material=Cut(material,new RectangleGeometry(R(-1,-1,total+1,part.Bore/2+part.KeyDepth)));
        }
        else
        {
            at=0;
            foreach(var e in part.Elements)
            {
                double b=MachiningGeometry.ShaftBoreDiameter(part,e)/2;
                if(b>0){material=Cut(material,new RectangleGeometry(R(at-.001,-1,at+e.AxialLength+.001,b)));if(KeyHere&&part.ShaftInternalKeyway&&part.KeyDepth>0)material=Cut(material,new RectangleGeometry(R(at-.001,-1,at+e.AxialLength+.001,b+part.KeyDepth)));}
                at+=e.AxialLength;
            }
        }
        foreach(var rc in part.Recesses.Where(x=>MachiningGeometry.ValidateRecess(part,x).IsValid))
        {
            bool left=rc.Side.StartsWith("Izq");double f=left?0:total,d=left?rc.Depth:total-rc.Depth,o=left?-1:total+1;
            material=Cut(material,Poly((o,-1),(o,rc.EntranceDiameter/2),(f,rc.EntranceDiameter/2),(d,rc.BottomDiameter/2),(d,-1)));
        }
        foreach(var k in part.ShaftKeyways.Where(x=>AtTop(x.Angle)&&MachiningGeometry.ValidateShaftKeyway(part,x).IsValid))
        {
            var e=MachiningGeometry.Element(part,k.ElementId)!;double s=MachiningGeometry.GlobalAxial(part,e.Id,k.LocalAxial),r=e.Diameter/2;
            material=Cut(material,new RectangleGeometry(R(s,r-k.Depth,s+k.Length,r+1)));
        }
        foreach(var s in part.SetScrews.Where(x=>AtTop(x.Angle)&&MachiningGeometry.ValidateScrew(part,x).IsValid))
        {
            var e=MachiningGeometry.Element(part,s.ElementId)!;double ax=MachiningGeometry.GlobalAxial(part,e.Id,s.LocalAxial);
            Tapped(ax,MachiningGeometry.ToolRadius(s.Thread)*2,(KeyHere?InnerTop(ax):MachiningGeometry.InnerRadius(part,ax))-1,Outer(e)+1,ref material);
        }
        foreach(var h in part.ExtraHoles.Where(x=>AtTop(x.Angle)&&MachiningGeometry.ValidateHole(part,x).IsValid))
        {
            var e=MachiningGeometry.Element(part,h.ElementId)!;double d=MachiningGeometry.ToolRadius(h.Size)*2;if(d<=0)continue;bool thread=h.Kind=="Rosca";
            double start=MachiningGeometry.ElementStart(part,e.Id);
            if(MachiningGeometry.IsRadial(h))
            {
                double ax=start+h.LocalAxial,outer=Outer(e)+1,inner=h.Kind=="Pasante"?-1:Outer(e)-h.Depth;
                if(h.Kind=="Pasante")inner=Math.Max(-1,(KeyHere?InnerTop(ax):MachiningGeometry.InnerRadius(part,ax))-1);
                if(thread)Tapped(ax,d,inner,outer,ref material);else material=Cut(material,new RectangleGeometry(R(ax-d/2,inner,ax+d/2,outer)));
            }
            else
            {
                bool fromLeft=h.Direction!="Cara derecha";double length=h.Kind=="Pasante"?(h.ThroughWholePart?total+2:e.AxialLength+.002):h.Depth;
                double x0=fromLeft?(h.ThroughWholePart&&h.Kind=="Pasante"?-1:start-.001):(h.ThroughWholePart&&h.Kind=="Pasante"?total+1:start+e.AxialLength+.001),x1=fromLeft?x0+length:x0-length;
                double y0=h.Radius-d/2,y1=h.Radius+d/2;
                if(thread){double minor=d*.85;material=Cut(material,new RectangleGeometry(R(x0,h.Radius-minor/2,x1,h.Radius+minor/2)));ThinLines.Add((map(x0,y0),map(x1,y0)));ThinLines.Add((map(x0,y1),map(x1,y1)));}
                else material=Cut(material,new RectangleGeometry(R(x0,y0,x1,y1)));
            }
        }
        foreach(var g in part.Grooves.Where(x=>FinishingGeometry.Validate(part,x).IsValid))
        {
            var e=MachiningGeometry.Element(part,g.ElementId)!;double s=MachiningGeometry.GlobalAxial(part,e.Id,g.LocalAxial);
            if(g.Target=="Interior"){double inner=MachiningGeometry.InnerRadius(part,s);material=Cut(material,new RectangleGeometry(R(s,inner-1,s+g.Width,inner+g.Depth)));}
            else{double r=Outer(e);material=Cut(material,new RectangleGeometry(R(s,r-g.Depth,s+g.Width,r+1)));}
        }
        foreach(var edge in part.Edges.Where(x=>FinishingGeometry.Validate(part,x).IsValid))
        {
            var e=MachiningGeometry.Element(part,edge.ElementId)!;double s=MachiningGeometry.ElementStart(part,e.Id);bool left=edge.Side=="Izquierda";
            double fx=left?s:s+e.AxialLength,dir=left?1:-1,size=edge.Size;
            if(edge.Target=="Interior")
            {
                double inner=KeyHere?InnerTop(fx+dir*.01):MachiningGeometry.InnerRadius(part,fx+dir*.01);if(inner<=0)continue;
                material=Cut(material,edge.Kind=="Radio"?Fillet(fx,inner,dir,1,size):Poly((fx-dir,inner-1),(fx-dir,inner+size),(fx,inner+size),(fx+dir*size,inner),(fx+dir*size,inner-1)));
            }
            else
            {
                double r=Outer(e);
                material=Cut(material,edge.Kind=="Radio"?Fillet(fx,r,dir,-1,size):Poly((fx-dir,r+1),(fx-dir,r-size),(fx,r-size),(fx+dir*size,r),(fx+dir*size,r+1)));
            }
        }
        Material=material;
        Geometry teethUnion=Geometry.Empty;foreach(var t in teeth)teethUnion=Add(teethUnion,t);
        Hatched=teethUnion.IsEmpty()?material:Cut(material,teethUnion);
    }

    /// <summary>Agujero roscado en corte: rayado hasta el diámetro de núcleo; diámetro nominal en línea fina.</summary>
    void Tapped(double ax,double d,double inner,double outer,ref Geometry material)
    {
        if(d<=0)return;double minor=d*.85;
        material=Cut(material,new RectangleGeometry(R(ax-minor/2,inner,ax+minor/2,outer)));
        ThinLines.Add((map(ax-d/2,Math.Max(0,inner+1)),map(ax-d/2,outer-1)));ThinLines.Add((map(ax+d/2,Math.Max(0,inner+1)),map(ax+d/2,outer-1)));
    }

    /// <summary>Material que quita un redondeo de radio <paramref name="size"/> en la esquina (fx, r).
    /// <paramref name="side"/> = -1 esquina exterior (material debajo), +1 esquina interior (material encima).</summary>
    Geometry Fillet(double fx,double r,double dir,int side,double size)
    {
        // Esquina, punto en la cara y punto en el cilindro; el arco va por dentro del material.
        Point corner=map(fx,r),onFace=map(fx,r+side*size),onCyl=map(fx+dir*size,r);
        var g=new StreamGeometry();
        using(var c=g.Open())
        {
            c.BeginFigure(corner,true,true);c.LineTo(onFace,true,false);
            bool clockwise=(dir>0)==(side<0);
            c.ArcTo(onCyl,new Size(size*scale,size*scale),0,false,clockwise?SweepDirection.Clockwise:SweepDirection.Counterclockwise,true,false);
        }
        g.Freeze();return g;
    }
}
