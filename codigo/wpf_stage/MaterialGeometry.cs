namespace CroquizadorWpf;

/// <summary>Physical profile queries in millimetres, independent of screen coordinates.</summary>
public static class MaterialGeometry
{
    public static bool Contains(Part p,double x,double y,double z,ExtraHole? ignore=null,bool machining=true)
    {
        double start=0;AxialElement? e=null;
        foreach(var candidate in p.Elements){if(x>=start&&x<start+candidate.AxialLength){e=candidate;break;}start+=candidate.AxialLength;}
        if(e is null)return false;
        double radius=Math.Sqrt(y*y+z*z),angle=Math.Atan2(y,z)*180/Math.PI,local=x-start;
        double outer=FinishingGeometry.ExteriorAt(p,e,local,MachiningGeometry.MachinableOuterRadius(e,angle));
        double inner=FinishingGeometry.InteriorAt(p,e,local,MachiningGeometry.InnerRadius(p,x));
        if(radius>=outer-1e-7||inner>0&&radius<=inner+1e-7)return false;
        if(e.ExternalThread&&radius>=MachiningGeometry.ThreadRootDiameter(e)/2)return false;
        if(!machining)return true;
        if((p.DocumentType=="shaft"?p.ShaftInternalKeyway:p.Keyway)&&inner>0&&Math.Abs(y)<p.KeyWidth/2&&z>=Math.Sqrt(Math.Max(0,inner*inner-p.KeyWidth*p.KeyWidth/4))-.01&&z<=inner+p.KeyDepth)return false;
        foreach(var k in p.ShaftKeyways.Where(k=>k.ElementId==e.Id))
        {
            double a=k.Angle*Math.PI/180,tangent=y*Math.Cos(a)-z*Math.Sin(a),normal=y*Math.Sin(a)+z*Math.Cos(a),at=local-k.LocalAxial;
            if(normal<e.Diameter/2-k.Depth||Math.Abs(tangent)>=k.Width/2||at<0||at>k.Length)continue;
            var caps=KeywayCaps(p,k);double cap=k.Width/2;
            if(caps.Left&&at<cap&&Math.Pow(at-cap,2)+tangent*tangent>=cap*cap)continue;
            if(caps.Right&&at>k.Length-cap&&Math.Pow(at-k.Length+cap,2)+tangent*tangent>=cap*cap)continue;
            return false;
        }
        foreach(var h in p.ExtraHoles.Where(h=>!ReferenceEquals(h,ignore)))
        {
            var owner=MachiningGeometry.Element(p,h.ElementId);if(owner is null)continue;
            double at=MachiningGeometry.ElementStart(p,owner.Id),a=h.Angle*Math.PI/180,r=MachiningGeometry.ToolRadius(h.Size);
            if(r<=0||!double.IsFinite(h.Depth))continue;
            if(MachiningGeometry.IsRadial(h))
            {
                double tangent=y*Math.Cos(a)-z*Math.Sin(a),u=y*Math.Sin(a)+z*Math.Cos(a);
                double surface=MachiningGeometry.OuterRadius(owner,h.Angle),depth=h.Kind=="Pasante"?MachiningGeometry.RadialTravel(owner,h.Angle):h.Depth;
                if(Math.Pow(x-at-h.LocalAxial,2)+tangent*tangent<r*r&&u<=surface&&u>=surface-depth)return false;
            }
            else
            {
                double from=h.Direction=="Cara derecha"?at+owner.AxialLength-x:x-at;
                bool whole=h.Kind=="Pasante"&&h.ThroughWholePart;
                double depth=h.Kind=="Pasante"?owner.AxialLength:h.Depth;
                if((whole||from>=0&&from<=depth)&&Math.Pow(y-h.Radius*Math.Sin(a),2)+Math.Pow(z-h.Radius*Math.Cos(a),2)<r*r)return false;
            }
        }
        foreach(var s in p.SetScrews.Where(s=>s.ElementId==e.Id))
        {
            double a=s.Angle*Math.PI/180,tangent=y*Math.Cos(a)-z*Math.Sin(a),u=y*Math.Sin(a)+z*Math.Cos(a),r=MachiningGeometry.ToolRadius(s.Thread);
            if(u>=0&&Math.Pow(local-s.LocalAxial,2)+tangent*tangent<r*r)return false;
        }
        return true;
    }

    public static (bool Left,bool Right) KeywayCaps(Part p,ShaftKeyway k)
    {
        var e=MachiningGeometry.Element(p,k.ElementId);if(e is null)return (true,true);
        double start=MachiningGeometry.ElementStart(p,e.Id),angle=k.Angle*Math.PI/180,floor=e.Diameter/2-k.Depth;
        bool Closed(double x)
        {
            foreach(double lateral in new[]{0d,-k.Width*.49,k.Width*.49})
                foreach(double normal in new[]{floor+.0001,floor+k.Depth/2,e.Diameter/2-.0001})
                {
                    double y=lateral*Math.Cos(angle)+normal*Math.Sin(angle),z=normal*Math.Cos(angle)-lateral*Math.Sin(angle);
                    if(Contains(p,x,y,z,machining:false))return true;
                }
            return false;
        }
        return (Closed(start+k.LocalAxial-.0001),Closed(start+k.LocalAxial+k.Length+.0001));
    }

    public static GeometryValidation KeywayConflict(Part p,ShaftKeyway k)
    {
        double start=MachiningGeometry.GlobalAxial(p,k.ElementId,k.LocalAxial);
        foreach(var other in p.ShaftKeyways.Where(o=>!ReferenceEquals(o,k)))
        {
            if(Math.Abs(Math.IEEERemainder(k.Angle-other.Angle,360))>.001||Math.Abs(k.Width-other.Width)>.001)continue;
            double at=MachiningGeometry.GlobalAxial(p,other.ElementId,other.LocalAxial);
            bool Covers(ShaftKeyway a,double x,ShaftKeyway b,double y)=>a.Depth>=b.Depth-.001&&x<=y+.001&&x+a.Length>=y+b.Length-.001;
            if(Covers(other,at,k,start)||Covers(k,start,other,at))return GeometryValidation.Error("Un chavetero duplica o contiene completamente otro alojamiento del mismo ancho y ángulo. Edita uno solo o elimina el duplicado.");
        }
        return GeometryValidation.Ok();
    }

    public static GeometryValidation BlindBottom(Part p,ExtraHole h)
    {
        // Threads/countersinks may legitimately break through. Only Ciego promises a floor.
        if(h.Kind!="Ciego")return GeometryValidation.Ok();
        var e=MachiningGeometry.Element(p,h.ElementId);if(e is null)return GeometryValidation.Error("Selecciona un elemento existente.");
        double a=h.Angle*Math.PI/180,r=MachiningGeometry.ToolRadius(h.Size),start=MachiningGeometry.ElementStart(p,e.Id);
        bool radial=MachiningGeometry.IsRadial(h),right=h.Direction=="Cara derecha";
        double tip=radial?MachiningGeometry.OuterRadius(e,h.Angle)-h.Depth-.0001:right?start+e.AxialLength-h.Depth-.0001:start+h.Depth+.0001;
        for(int ring=0;ring<=2;ring++)for(int i=0;i<(ring==0?1:32);i++)
        {
            double t=i*Math.PI/16,u=ring==0?0:r*(ring==1?.5:.999),dy=u*Math.Sin(t),dz=u*Math.Cos(t);
            double x=radial?start+h.LocalAxial+dy:tip;
            double y=radial?tip*Math.Sin(a)+dz*Math.Cos(a):h.Radius*Math.Sin(a)+dy;
            double z=radial?tip*Math.Cos(a)-dz*Math.Sin(a):h.Radius*Math.Cos(a)+dz;
            if(!Contains(p,x,y,z,h))return GeometryValidation.Error("No queda un fondo continuo de material: el taladro comunica con el exterior u otro hueco/mecanizado. Reduce la profundidad o selecciona Pasante explícitamente.");
        }
        return GeometryValidation.Ok();
    }
}
