namespace CroquizadorWpf;

/// <summary>Checks coupled cuts against the same axial model, before a native boolean operation.</summary>
public static class MechanicalChecks
{
    public static bool ContainsDisk(AxialElement e,double angle,double radius,double tool)
    {
        if(e.Section=="square")
        {
            double a=angle*Math.PI/180,h=e.Diameter/2;
            return Math.Abs(radius*Math.Sin(a))+tool<=h+.001&&Math.Abs(radius*Math.Cos(a))+tool<=h+.001;
        }
        return radius+tool<=MachiningGeometry.MachinableOuterRadius(e,angle)+.001&&(!e.FlatEnabled||ShaftSurfaceGeometry.ContainsDisk(e,angle,radius,tool));
    }
    public static GeometryValidation HoleConflict(Part p,ExtraHole hole)
    {
        var e=MachiningGeometry.Element(p,hole.ElementId);if(e is null)return GeometryValidation.Error("Selecciona un elemento existente.");
        foreach(var other in p.ExtraHoles.Where(h=>!ReferenceEquals(h,hole)&&h.ElementId==hole.ElementId))
        {
            bool radial=MachiningGeometry.IsRadial(hole);
            if(radial!=MachiningGeometry.IsRadial(other))continue;
            if(radial){if(Math.Abs(hole.LocalAxial-other.LocalAxial)>.001||Math.Abs(Math.IEEERemainder(hole.Angle-other.Angle,360))>.001)continue;}
            else
            {
                double a=hole.Angle*Math.PI/180,b=other.Angle*Math.PI/180;
                double dy=hole.Radius*Math.Sin(a)-other.Radius*Math.Sin(b),dz=hole.Radius*Math.Cos(a)-other.Radius*Math.Cos(b);
                if(dy*dy+dz*dz>1e-6)continue;
                double length=e.AxialLength;
                (double a,double b) Span(ExtraHole h){double d=h.Kind=="Pasante"?length:h.Depth;return h.Direction=="Cara derecha"?(length-d,length):(0,d);}
                var h1=Span(hole);var h2=Span(other);if(Math.Min(h1.b,h2.b)-Math.Max(h1.a,h2.a)<=.001)continue;
            }
            return GeometryValidation.Error("Dos taladros ocupan el mismo eje y volumen. Edita un único alojamiento (profundidad de taladro y longitud roscada), o separa las posiciones.");
        }
        return GeometryValidation.Ok();
    }
    public static GeometryValidation GrooveWall(Part p,RetainingGroove g)
    {
        var e=MachiningGeometry.Element(p,g.ElementId);if(e is null)return GeometryValidation.Error("Selecciona un elemento existente.");
        double start=MachiningGeometry.ElementStart(p,e.Id);
        foreach(var opposite in p.Grooves.Where(x=>x.ElementId==e.Id&&x.Target!=g.Target&&double.IsFinite(x.Depth)))
        {
            double a=Math.Max(g.LocalAxial,opposite.LocalAxial),b=Math.Min(g.LocalAxial+g.Width,opposite.LocalAxial+opposite.Width);if(a>=b)continue;
            double inner=Math.Max(MachiningGeometry.InnerRadius(p,start+a),MachiningGeometry.InnerRadius(p,start+b));
            if(MachiningGeometry.MachinableOuterRadius(e,0)-g.Depth-opposite.Depth<=inner+.001)return GeometryValidation.Error("La ranura exterior y la interior consumen conjuntamente toda la pared. Reduce profundidades o separa sus posiciones.");
        }
        return GeometryValidation.Ok();
    }
    public static GeometryValidation KeywayWall(Part p,ShaftKeyway k)
    {
        var e=MachiningGeometry.Element(p,k.ElementId);if(e is null)return GeometryValidation.Error("Selecciona un tramo existente.");
        double start=MachiningGeometry.ElementStart(p,e.Id);
        foreach(double x in FinishingGeometry.Samples(p,e).Concat(new[]{k.LocalAxial,k.LocalAxial+k.Length/2,k.LocalAxial+k.Length}).Where(x=>x>=k.LocalAxial&&x<=k.LocalAxial+k.Length))
        {
            double inner=FinishingGeometry.InteriorAt(p,e,x,MachiningGeometry.InnerRadius(p,start+Math.Clamp(x,.0001,e.Length-.0001)));
            double floor=e.Diameter/2-k.Depth;
            if(inner>0&&floor<=inner+.001)return GeometryValidation.Error("El chavetero exterior abriría el agujero/cajeado interior. Reduce profundidad o modifica el agujero.");
            if(e.FlatEnabled&&MachiningGeometry.OuterRadius(e,k.Angle)<=floor+.001)return GeometryValidation.Error("El chavetero coincide con material ya retirado por el planificado.");
        }
        return GeometryValidation.Ok();
    }
}
