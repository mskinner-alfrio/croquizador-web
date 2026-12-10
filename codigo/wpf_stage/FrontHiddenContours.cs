namespace CroquizadorWpf;

/// <summary>Printing policy, not a solid modification. Retains only existing
/// CAD hidden edges on nominal exterior sections of the axial profile.
/// Secondary cuts remain fully represented in the side and isometric views.</summary>
public static class FrontHiddenContours
{
    const double Tolerance=.025; // Model-space mm; CAD sampling deflection is .006 mm.
    public static double[][][] Filter(Part part,string face,CadProjection projection)
    {
        if(face=="side")return projection.Hidden;
        return projection.Hidden.Where(line=>line.Length>1&&part.Elements.Any(e=>Matches(line,e,face))).ToArray();
    }
    static bool Matches(double[][] line,AxialElement e,string face)
    {
        bool OnSection(double x,double y)
        {
            // Projection convention: left = (Y,-Z), right = (-Y,-Z).
            double angle=Math.Atan2(face=="right"?-x:x,-y)*180/Math.PI;
            double radius=Math.Sqrt(x*x+y*y);
            double nominal=e.Type=="crown"?CrownRadius(e,angle):MachiningGeometry.OuterRadius(e,angle);
            return Math.Abs(radius-nominal)<=Tolerance;
        }
        // Midpoints reject straight hole/keyway edges whose endpoints alone
        // happen to touch an exterior circle. No new contour is generated.
        for(int i=0;i<line.Length;i++)
        {
            if(!OnSection(line[i][0],line[i][1]))return false;
            if(i>0&&!OnSection((line[i-1][0]+line[i][0])/2,(line[i-1][1]+line[i][1])/2))return false;
        }
        return true;
    }
    static double CrownRadius(AxialElement e,double angle)
    {
        // Same nominal tooth law used by the validated CAD builder. This only
        // classifies CAD edges; the drawing still uses their actual projection.
        int z=Math.Max(6,e.Teeth);double ro=DrawingMetrics.Outer(e)/2;
        double root=e.Family=="gear"?Math.Max(.5,e.Module*(z-2.5)/2):e.Family=="mesh"?Math.Max(1,(e.MeshPitchDiameter>0?e.MeshPitchDiameter:2*ro*.9)/2-e.MeshWire*.7):Math.Max(1,DrawingMetrics.Pitch(e)/2-e.RollerDiameter/2);
        double u=angle/360*z;u-=Math.Floor(u);double q=Math.Min(u,1-u),f;
        static double Smooth(double t){t=Math.Clamp(t,0,1);return t*t*(3-2*t);}
        if(e.Family=="chain")
        {
            f=q<.16?.035*Smooth(q/.16):q<.39?.035+.90*Smooth((q-.16)/.23):.935+.065*Smooth((q-.39)/.11);
            return root+(ro-root)*f-.012*(ro-root)*Math.Pow((q-.5)/.11,2);
        }
        f=e.Family=="gear"?(q<.20?.02*Smooth(q/.20):q<.37?.02+.96*Smooth((q-.20)/.17):.98+.02*Smooth((q-.37)/.13)):(q<.28?0:q<.40?Smooth((q-.28)/.12):1);
        return root+(ro-root)*f;
    }
}
