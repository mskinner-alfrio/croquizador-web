namespace CroquizadorWpf;

/// <summary>PDF-only suppression of rear tooth generators. Provenance comes
/// from projections of the actual CAD crowns before their machining/fusion.
/// Neither the solid, visible edges nor other orthographic views are modified.</summary>
public static class SideHiddenContours
{
    const double Tolerance=1e-5; // Matching CAD straight edges, not a radial heuristic.
    public static double[][][] Filter(Part part,CadProjection projection)
    {
        if(!part.Elements.Any(e=>e.Type=="crown")||projection.ToothAxialEdges.Length==0)
            return projection.Hidden;
        return projection.Hidden.Where(line=>!IsTooth(line,projection.ToothAxialEdges)||IsMachining(part,line)).ToArray();
    }
    static bool IsTooth(double[][] line,double[][][] sources)
    {
        if(line.Length<2)return false;
        double y=line[0][1],min=line.Min(p=>p[0]),max=line.Max(p=>p[0]);
        if(max-min<=Tolerance||line.Any(p=>Math.Abs(p[1]-y)>Tolerance))return false;
        // Preserve face contours and curved/slope machining edges. Match only
        // axial fragments of a known tooth generator, including multiple rows.
        return sources.Any(edge=>Math.Abs(edge[0][1]-y)<=Tolerance&&
            min>=edge[0][0]-Tolerance&&max<=edge[1][0]+Tolerance);
    }
    static bool IsMachining(Part part,double[][] line)
    {
        double y=line[0][1],min=line.Min(p=>p[0]),max=line.Max(p=>p[0]);
        // Coincident projection is possible: a bore or face hole can land at
        // exactly the same height as a rear tooth. The machining takes priority.
        bool Same(double value)=>Math.Abs(y-value)<=Tolerance;
        var sample=new[]{min+Tolerance,(min+max)/2,max-Tolerance};
        if(sample.All(x=>Same(MachiningGeometry.InnerRadius(part,x))||Same(-MachiningGeometry.InnerRadius(part,x))))return true;
        if(part.Keyway&&part.Bore>0&&Same(-part.Bore/2-part.KeyDepth))return true;
        foreach(var h in part.ExtraHoles.Where(h=>h.Direction!=MachiningGeometry.LateralEntry))
        {
            var e=MachiningGeometry.Element(part,h.ElementId);if(e is null)continue;
            double start=MachiningGeometry.ElementStart(part,e.Id),end=start+e.AxialLength;
            if(h.Kind!="Pasante"){if(h.Direction=="Cara derecha")start=end-h.Depth;else end=start+h.Depth;}
            else if(h.ThroughWholePart){start=0;end=MachiningGeometry.TotalLength(part);}
            double centre=-h.Radius*Math.Cos(h.Angle*Math.PI/180),radius=MachiningGeometry.ToolRadius(h.Size);
            if(min>=start-Tolerance&&max<=end+Tolerance&&(Same(centre-radius)||Same(centre+radius)))return true;
        }
        return false;
    }
}
