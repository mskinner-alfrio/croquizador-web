using System.Windows;
using System.Windows.Media;

namespace CroquizadorWpf;

public enum DrawingMode { Front, Side }

public static class DrawingMetrics
{
    public static double Pitch(AxialElement e)=>e.Family=="gear"?e.Module*e.Teeth:e.Family=="mesh"&&e.MeshPitchDiameter>0?e.MeshPitchDiameter:e.Pitch/Math.Sin(Math.PI/Math.Max(6,e.Teeth));
    public static double Outer(AxialElement e)
    {
        if(e.OuterDiameter>0)return e.OuterDiameter;if(e.Family=="gear")return e.Module*(e.Teeth+2);if(e.Family=="mesh")return e.MeshPitchDiameter>0?e.MeshPitchDiameter+2*Math.Max(e.MeshWire,1):70;
        double d=Pitch(e),min=d+e.Pitch*(1-1.6/Math.Max(6,e.Teeth))-e.RollerDiameter,max=d+1.25*e.Pitch-e.RollerDiameter;return(min+max)/2;
    }
}

public sealed class TechnicalDrawingControl : FrameworkElement
{
    readonly record struct SideCallout(Point Target, string Text, bool PreferLeft, bool Local=false);
    sealed record SidePrintLayout(double Scale,double StartX,double Cy,int[] LengthRows,double[] LengthCenters,int[] PositionRows,double[] PositionCenters,double PositionY,int[] CrownRows,double[] CrownCenters,PrintAnnotationPlan Annotations);
    public DrawingMode Mode { get; set; }
    public bool PrintMode { get; set; }
    public string FrontFace { get; set; } = "left";
    public Part? Part { get; set; }
    readonly Brush dimensionLine = new SolidColorBrush(Color.FromRgb(42,112,166));
    readonly Brush dimensionText = new SolidColorBrush(Color.FromRgb(22,78,122));
    Pen InteriorSidePen()=>PrintMode?new Pen(Brushes.Black,1.05){DashStyle=new DashStyle(new double[]{5,3},0)}:outline;
    Pen outline = new(new SolidColorBrush(Color.FromRgb(25, 54, 78)), 1.55) { LineJoin = PenLineJoin.Round };
    Pen thin = new(new SolidColorBrush(Color.FromRgb(125, 146, 163)), .75);
    Pen center = new(new SolidColorBrush(Color.FromRgb(104, 128, 148)), .75) { DashStyle = DashStyles.Dash };
    Brush steel = new LinearGradientBrush(Color.FromRgb(247, 250, 252), Color.FromRgb(207, 221, 233), 35);

    protected override void OnRender(DrawingContext dc)
    {
        ClipToBounds=true;
        base.OnRender(dc);if(PrintMode){outline=new Pen(Brushes.Black,1.35){LineJoin=PenLineJoin.Round};thin=new Pen(new SolidColorBrush(Color.FromRgb(75,75,75)),.75);center=new Pen(new SolidColorBrush(Color.FromRgb(105,105,105)),.72){DashStyle=DashStyles.Dash};steel=Brushes.White;}dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize)); if (Part is null) return;
        if(Part.Elements.Any(e=>!double.IsFinite(e.AxialLength)||e.AxialLength<=0||!double.IsFinite(e.Type=="crown"?EffectiveOuter(e):e.Diameter)||(e.Type=="crown"?EffectiveOuter(e):e.Diameter)<=0)){Label(dc,"Revisa las dimensiones del perfil axial.",18,16,true);return;}
        try{_=CatalogStore.SerializeDocument(Part);}catch(ArgumentException){Label(dc,"Hay un valor numérico no válido. Corrígelo para actualizar la vista.",18,16,true);return;}
        if (Mode == DrawingMode.Front) DrawFront(dc, Part); else DrawSide(dc, Part);
    }

    void DrawFront(DrawingContext dc, Part part)
    {
        if(part.Elements.Count==0)return;double cx=RenderSize.Width/2,cy=RenderSize.Height/2+8,maxR=Math.Max(20,Math.Min(RenderSize.Width,RenderSize.Height)*.34);
        double maxDiameter=Math.Max(part.Bore,part.Elements.Max(x=>x.Type=="crown"?EffectiveOuter(x):x.Section=="square"?x.Diameter*Math.Sqrt(2):x.Diameter)),scale=maxR/(maxDiameter/2);
        dc.DrawLine(center,new Point(cx-maxR-32,cy),new Point(cx+maxR+32,cy));dc.DrawLine(center,new Point(cx,cy-maxR-32),new Point(cx,cy+maxR+32));
        var nearToFar=FrontFace=="right"?part.Elements.Reverse().ToList():part.Elements.ToList();
        foreach(var e in nearToFar.AsEnumerable().Reverse())
        {
            if(e.Type=="crown")
            {
                Geometry geometry=e.Family=="gear"?GearGeometry(cx,cy,e,scale):e.Family=="mesh"?MeshGeometry(cx,cy,e,scale):ChainGeometry(cx,cy,e,scale);dc.DrawGeometry(steel,outline,geometry);double pitch=PitchDiameter(e);if(pitch>0&&!(PrintMode&&e.Family=="chain"))dc.DrawEllipse(null,center,new Point(cx,cy),pitch*scale/2,pitch*scale/2);if(e.Family=="chain"&&!PrintMode)DrawRollerSeats(dc,cx,cy,e,scale);
            }
            else if(e.Section=="square")
            {
                double side=e.Diameter*scale;dc.DrawRectangle(steel,outline,new Rect(cx-side/2,cy-side/2,side,side));
            }
            else if(e.FlatEnabled&&ShaftSurfaceGeometry.Validate(part,e).IsValid)dc.DrawGeometry(steel,outline,ShaftSurfaceGeometry.Front(e,cx,cy,scale,FrontFace=="right"?-1:1));
            else dc.DrawEllipse(steel,outline,new Point(cx,cy),e.Diameter*scale/2,e.Diameter*scale/2);
        }
        var frontCallouts=new List<SideCallout>();
        var faceElement=nearToFar.First();
        if(faceElement.FlatEnabled&&ShaftSurfaceGeometry.Validate(part,faceElement).IsValid){double a=faceElement.FlatAngle*Math.PI/180,c=(faceElement.FlatRemaining-faceElement.Diameter/2)*scale;frontCallouts.Add(new SideCallout(new Point(cx+(FrontFace=="right"?-1:1)*Math.Sin(a)*c,cy-Math.Cos(a)*c),$"Planificado · {faceElement.FlatRemaining:0.#########} mm",false));}
        if(faceElement.ExternalThread&&!faceElement.FlatEnabled&&ShaftSurfaceGeometry.Validate(part,faceElement).IsValid)dc.DrawEllipse(null,thin,new Point(cx,cy),faceElement.Diameter*scale*.44,faceElement.Diameter*scale*.44);
        DrawFrontRecesses(dc,part,cx,cy,scale);
        double boreR=part.DocumentType=="shaft"?DrawFrontShaftBores(dc,part,cx,cy,scale):Math.Max(0,part.Bore*scale/2);if(part.DocumentType!="shaft"&&part.Bore>0)dc.DrawEllipse(Brushes.White,outline,new Point(cx,cy),boreR,boreR);
        foreach(var edge in part.Edges.Where(e=>e.ElementId==faceElement.Id&&e.Side==(FrontFace=="left"?"Izquierda":"Derecha")&&FinishingGeometry.Validate(part,e).IsValid)){double radius=edge.Target=="Interior"?FinishingGeometry.FaceBore(part,edge)+edge.Size:faceElement.Diameter/2-edge.Size;dc.DrawEllipse(edge.Target=="Interior"?Brushes.White:null,outline,new Point(cx,cy),radius*scale,radius*scale);}
        if((part.DocumentType!="shaft"?part.Keyway:part.ShaftInternalKeyway)&&boreR>0){double kw=Math.Max(5,part.KeyWidth*scale),depth=Math.Max(3,part.KeyDepth*scale);dc.DrawRectangle(Brushes.White,outline,new Rect(cx-kw/2,cy-boreR-depth*.15,kw,depth));}
        if(part.DocumentType=="shaft")foreach(var keyway in part.ShaftKeyways){if(MachiningGeometry.ValidateShaftKeyway(part,keyway).IsValid){DrawFrontShaftKeyway(dc,part,keyway,cx,cy,scale);if(PrintMode&&PrintAnnotationPlan.KeywayView(part,keyway)==FrontFace){var element=MachiningGeometry.Element(part,keyway.ElementId)!;double angle=keyway.Angle*Math.PI/180,mirror=FrontFace=="right"?-1:1;var target=new Point(cx+mirror*Math.Sin(angle)*element.Diameter*scale/2,cy-Math.Cos(angle)*element.Diameter*scale/2);frontCallouts.Add(new SideCallout(target,$"Chav. {keyway.Width:0.#########} · L{keyway.Length:0.#########}",target.X<cx));}}}
        foreach(var s in part.SetScrews){if(!MachiningGeometry.ValidateScrew(part,s).IsValid||!MachiningGeometry.VisibleFromFace(part,s.ElementId,FrontFace,s.Angle))continue;DrawFrontSetScrew(dc,part,s,cx,cy,boreR,scale);if(PrintMode&&PrintAnnotationPlan.ScrewView(part,s)==FrontFace){var element=MachiningGeometry.Element(part,s.ElementId)!;double angle=s.Angle*Math.PI/180,mirror=FrontFace=="right"?-1:1,radius=MachiningGeometry.OuterRadius(element,s.Angle)*scale;var target=new Point(cx+mirror*Math.Sin(angle)*radius,cy-Math.Cos(angle)*radius);frontCallouts.Add(new SideCallout(target,$"{s.Thread} · {s.Angle:0.#########}°",target.X<cx));}}
        foreach(var h in part.ExtraHoles){if(!MachiningGeometry.ValidateHole(part,h).IsValid)continue;if(MachiningGeometry.IsRadial(h)){DrawFrontRadialHole(dc,part,h,cx,cy,scale);continue;}bool faceAllowed=h.Kind=="Pasante"||h.Direction==(FrontFace=="left"?"Cara izquierda":"Cara derecha");if(!faceAllowed)continue;double a=h.Angle*Math.PI/180,mirror=FrontFace=="right"?-1:1,rr=h.Radius*scale,px=cx+mirror*Math.Sin(a)*rr,py=cy-Math.Cos(a)*rr,r=Math.Max(3,MachiningGeometry.ToolRadius(h.Size)*scale);bool visible=MachiningGeometry.FeatureVisibleFromFace(part,h.ElementId,FrontFace,h.Angle,h.Radius,MachiningGeometry.ToolRadius(h.Size));var holePen=visible?outline:new Pen(outline.Brush,1){DashStyle=DashStyles.Dash};dc.DrawEllipse(visible?Brushes.White:null,holePen,new Point(px,py),r,r);if(h.Kind=="Rosca")dc.DrawEllipse(null,center,new Point(px,py),r+2,r+2);if(PrintMode){if(PrintAnnotationPlan.HoleView(part,h)==FrontFace)frontCallouts.Add(new SideCallout(new Point(px,py),PrintAnnotationPlan.HoleText(h),px<cx));}else Label(dc,$"{(h.Kind=="Rosca"?"M":"Ø")}{h.Size.TrimStart('M','m','Ø')}",px+r+4,py-r-13,false);}
        var crown=nearToFar.FirstOrDefault(x=>x.Type=="crown");string title=part.DocumentType=="shaft"?$"Eje · vista desde cara {(FrontFace=="left"?"izquierda":"derecha")}":crown is null?"Pieza sin corona":crown.Family=="gear"?$"Engranaje M{crown.Module:0.#########} · Z{crown.Teeth}":crown.Family=="mesh"?$"Banda metálica · Z{crown.Teeth}":$"Piñón {crown.ChainCode} · Z{crown.Teeth}";
        Label(dc,part.DocumentType=="shaft"?title:$"{title} · cara {(FrontFace=="left"?"izquierda":"derecha")}",18,16,true);if(crown is not null&&!PrintMode)Label(dc,$"Ø exterior {(crown.OuterDiameter>0?"medido":"teórico de croquis")}: {EffectiveOuter(crown):0.###} mm",18,RenderSize.Height-38,false);
        if(!PrintMode){DimensionHorizontal(dc,cx-maxDiameter*scale/2,cx+maxDiameter*scale/2,cy-maxDiameter*scale/2-18,$"Ø{maxDiameter:0.###}");if(boreR>0){double shown=part.DocumentType=="shaft"?2*boreR/scale:part.Bore;DimensionHorizontal(dc,cx-boreR,cx+boreR,cy+boreR+22,$"Ø{shown:0.#########}");}}
        if(PrintMode)
        {
            var annotations=new PrintAnnotationPlan(part);var dimensions=annotations.Diameters.Where(d=>d.View==FrontFace).ToList();var largest=dimensions.Where(d=>!d.Interior).MaxBy(d=>d.Value);
            foreach(var d in dimensions)
            {
                double radius=d.Value*scale/2;
                if(d==largest&&Math.Abs(d.Value-maxDiameter)<.005){DimensionHorizontal(dc,cx-radius,cx+radius,cy-radius-30,d.Text);continue;}
                if(d.Interior&&!d.Recess&&Math.Abs(radius-boreR)<.005){DimensionHorizontal(dc,cx-radius,cx+radius,cy+radius+34,d.Text);continue;}
                double mirror=FrontFace=="right"?-1:1,factor=d.Element.Type=="body"&&d.Element.Section=="square"&&!d.Interior?1:.707;var target=new Point(cx+mirror*radius*factor,cy-radius*factor);frontCallouts.Add(new SideCallout(target,d.Text,d.Interior||mirror<0));
            }
            if(crown is not null&&crown.Family!="chain"&&annotations.Diameters.Any(d=>d.Element.Id==crown.Id&&d.View==FrontFace)){double pitch=PitchDiameter(crown);frontCallouts.Add(new SideCallout(new Point(cx-pitch*scale*.30,cy+pitch*scale*.30),$"Ø primitivo {pitch:0.#########}",true));}
            if((part.DocumentType=="shaft"?part.ShaftInternalKeyway:part.Keyway)&&boreR>0&&annotations.Diameters.Any(d=>d.View==FrontFace&&d.Interior&&!d.Recess))frontCallouts.Add(new SideCallout(new Point(cx,cy-boreR),$"Chav. interior {part.KeyWidth:0.#########}",true));
            DrawSideCallouts(dc,frontCallouts,cx-maxR,cx+maxR,cy,maxR*2);
        }
    }

    Geometry ChainGeometry(double cx,double cy,AxialElement e,double scale)
    {
        int z=Math.Clamp(e.Teeth,6,120); double rp=PitchDiameter(e)/2, outer=EffectiveOuter(e)/2, root=Math.Max(1,rp-e.RollerDiameter/2); double depth=outer-root;
        var g=new StreamGeometry(); using var c=g.Open(); int samples=24;
        for(int tooth=0;tooth<z;tooth++) for(int sample=0;sample<samples;sample++)
        {
            double u=(double)sample/samples, q=Math.Min(u,1-u), f;
            if(q<.16) f=.035*Smooth(q/.16); else if(q<.39) f=.035+.90*Smooth((q-.16)/.23); else f=.935+.065*Smooth((q-.39)/.11);
            double crown=.012*depth*Math.Pow((q-.5)/.11,2); double r=(root+depth*f-crown)*scale; double a=-Math.PI/2+2*Math.PI*(tooth+u)/z; var p=new Point(cx+Math.Cos(a)*r,cy+Math.Sin(a)*r);
            if(tooth==0&&sample==0)c.BeginFigure(p,true,true);else c.LineTo(p,true,false);
        }
        g.Freeze(); return g;
    }

    Geometry GearGeometry(double cx,double cy,AxialElement e,double scale)
    {
        int z=Math.Clamp(e.Teeth,6,120);double m=Math.Max(.1,e.Module),outer=(e.OuterDiameter>0?e.OuterDiameter:m*(z+2))/2,root=Math.Max(m*.5,m*(z-2.5)/2),depth=outer-root;var g=new StreamGeometry();using var c=g.Open();int samples=20;
        for(int tooth=0;tooth<z;tooth++)for(int sample=0;sample<samples;sample++){double u=(double)sample/samples,q=Math.Min(u,1-u),f;if(q<.20)f=.02*Smooth(q/.20);else if(q<.37)f=.02+.96*Smooth((q-.20)/.17);else f=.98+.02*Smooth((q-.37)/.13);double r=(root+depth*f)*scale,a=-Math.PI/2+2*Math.PI*(tooth+u)/z;var p=P(cx,cy,r,a);if(tooth==0&&sample==0)c.BeginFigure(p,true,true);else c.LineTo(p,true,false);}g.Freeze();return g;
    }

    Geometry MeshGeometry(double cx,double cy,AxialElement e,double scale)
    {
        int z=Math.Clamp(e.Teeth,6,120);double outer=EffectiveOuter(e)/2,pitch=e.MeshPitchDiameter>0?e.MeshPitchDiameter/2:outer*.9,root=Math.Max(1,pitch-e.MeshWire*.7),depth=outer-root;var g=new StreamGeometry();using var c=g.Open();int samples=20;
        for(int tooth=0;tooth<z;tooth++)for(int sample=0;sample<samples;sample++){double u=(double)sample/samples,q=Math.Min(u,1-u),f;if(q<.28)f=0;else if(q<.40)f=Smooth((q-.28)/.12);else f=1;double r=(root+depth*f)*scale,a=-Math.PI/2+2*Math.PI*(tooth+u)/z;var p=P(cx,cy,r,a);if(tooth==0&&sample==0)c.BeginFigure(p,true,true);else c.LineTo(p,true,false);}g.Freeze();return g;
    }

    void DrawRollerSeats(DrawingContext dc,double cx,double cy,AxialElement e,double scale)
    {
        int z=Math.Clamp(e.Teeth,6,120); double rp=PitchDiameter(e)*scale/2, roller=e.RollerDiameter*scale/2; var rollerPen=new Pen(PrintMode?new SolidColorBrush(Color.FromArgb(90,90,90,90)):new SolidColorBrush(Color.FromArgb(90,73,120,153)),.65){DashStyle=DashStyles.Dot};
        for(int i=0;i<z;i++){double a=-Math.PI/2+2*Math.PI*i/z;dc.DrawEllipse(null,rollerPen,new Point(cx+Math.Cos(a)*rp,cy+Math.Sin(a)*rp),roller,roller);}
    }

    void DrawShaftFront(DrawingContext dc,Part part,double cx,double cy,double maxR)
    {
        var first=part.Elements.FirstOrDefault();double dia=first?.Diameter??45;if(first?.Section=="square")dc.DrawRectangle(steel,outline,new Rect(cx-maxR*.68,cy-maxR*.68,maxR*1.36,maxR*1.36));else dc.DrawEllipse(steel,outline,new Point(cx,cy),maxR*.72,maxR*.72);
        if(part.Keyway)dc.DrawRectangle(Brushes.White,outline,new Rect(cx-9,cy-maxR*.74,18,maxR*.28));Label(dc,$"Sección {(first?.Section=="square"?"cuadrada":"circular")} · {dia:0.#########} mm",18,16,true);
    }

    void DrawSide(DrawingContext dc,Part part)
    {
        if(part.Elements.Count==0)return;
        double total=part.Elements.Sum(x=>x.AxialLength),maxDia=part.Elements.Max(x=>x.Type=="crown"?EffectiveOuter(x):x.Diameter);
        var plan=PrintMode?PlanPrintSide(part):null;
        double sx=(RenderSize.Width-110)/Math.Max(total,1),sy=(RenderSize.Height-105)/Math.Max(maxDia,1),scale=plan?.Scale??Math.Min(sx,sy),contentWidth=total*scale,x=plan?.StartX??(RenderSize.Width-contentWidth)/2,startX=x,cy=plan?.Cy??(RenderSize.Height/2+5);
        dc.DrawLine(center,new Point(24,cy),new Point(RenderSize.Width-24,cy));
        foreach(var e in part.Elements)
        {
            double w=e.AxialLength*scale,h=(e.Type=="crown"?EffectiveOuter(e):e.Diameter)*scale;var ext=e.Type=="crown"?(EffectiveOuter(e)/2,-EffectiveOuter(e)/2):ShaftSurfaceGeometry.Extents(e);double top=cy-ext.Item1*scale,bottom=cy-ext.Item2*scale;
            var finishSamples=FinishingGeometry.Samples(part,e);bool finished=e.Type=="body"&&part.Edges.Any(n=>n.ElementId==e.Id&&n.Target=="Exterior"&&FinishingGeometry.Validate(part,n).IsValid)||part.Grooves.Any(n=>n.ElementId==e.Id&&n.Target=="Exterior"&&FinishingGeometry.Validate(part,n).IsValid);
            if(finished){var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(new Point(x,cy-FinishingGeometry.ExteriorAt(part,e,0,ext.Item1)*scale),true,true);foreach(double at in finishSamples)c.LineTo(new Point(x+at*scale,cy-FinishingGeometry.ExteriorAt(part,e,at,ext.Item1)*scale),true,false);foreach(double at in finishSamples.Reverse())c.LineTo(new Point(x+at*scale,cy+FinishingGeometry.ExteriorAt(part,e,at,-ext.Item2)*scale),true,false);}g.Freeze();dc.DrawGeometry(PrintMode?Brushes.White:steel,outline,g);}
            else dc.DrawRectangle(PrintMode?Brushes.White:e.Type=="crown"?new SolidColorBrush(Color.FromRgb(215,230,241)):steel,outline,new Rect(x,top,w,Math.Max(.1,bottom-top)));
            if(e.Type=="crown"){DrawSideTeeth(dc,x,w,cy,h);if(e.Rows>1)for(int row=1;row<e.Rows;row++){double rx=x+w*row/e.Rows;dc.DrawLine(thin,new Point(rx,cy-h/2),new Point(rx,cy+h/2));}}
            else if(e.Section=="square")Label(dc,"□",x+4,top+4,true);
            else if(e.ExternalThread&&ShaftSurfaceGeometry.Validate(part,e).IsValid)
            {
                // Full transverse marks: visibly threaded, with spacing limited for A4.
                dc.PushClip(new RectangleGeometry(new Rect(x,top,w,bottom-top)));
                var threadPen=new Pen(PrintMode?Brushes.Black:outline.Brush,PrintMode?.9:1.0);
                double step=Math.Min(w/3,Math.Max(8,e.ThreadPitch*scale*Math.Ceiling(8/Math.Max(.001,e.ThreadPitch*scale))));
                step=Math.Max(step,w/24);
                for(double at=x+step/2;at<x+w;at+=step)dc.DrawLine(threadPen,new Point(at,top+.7),new Point(at+(e.ThreadLeftHand?-1:1)*Math.Min(step*.3,3),bottom-.7));dc.Pop();
            }
            if(!PrintMode)DimensionHorizontal(dc,x,x+w,top-15,$"{e.AxialLength:0.#########}");x+=w;
        }
        if(part.DocumentType=="shaft")DrawSideShaftBores(dc,part,startX,cy,scale);else if(part.Bore>0){double bh=part.Bore*scale;dc.DrawRectangle(Brushes.White,InteriorSidePen(),new Rect(startX,cy-bh/2,total*scale,bh));}
        DrawSideRecesses(dc,part,startX,cy,total,scale);
        DrawInteriorFinishing(dc,part,startX,cy,scale);
        DrawSideFlatEdges(dc,part,startX,cy,scale);
        var callouts=new List<SideCallout>();
        if(part.DocumentType=="shaft")foreach(var keyway in part.ShaftKeyways){if(MachiningGeometry.ValidateShaftKeyway(part,keyway).IsValid){DrawSideShaftKeyway(dc,part,keyway,startX,cy,scale);if(PrintMode&&PrintAnnotationPlan.KeywayView(part,keyway)=="side"){var element=MachiningGeometry.Element(part,keyway.ElementId)!;double at=MachiningGeometry.GlobalAxial(part,element.Id,keyway.LocalAxial+keyway.Length/2);callouts.Add(new SideCallout(new Point(startX+at*scale,cy-(Math.Abs(Math.Cos(keyway.Angle*Math.PI/180))>.25?Math.Sign(Math.Cos(keyway.Angle*Math.PI/180))*element.Diameter*scale/2:0)),$"Chav. {keyway.Width:0.#########} · L{keyway.Length:0.#########}",at<total/2));}}}
        var surfaceCallouts=new List<SideCallout>();
        foreach(var note in SurfaceNotes(part)){double at=MachiningGeometry.ElementStart(part,note.Element.Id)+note.Local;var ext=ShaftSurfaceGeometry.Extents(note.Element);var target=new Point(startX+at*scale,cy-(note.Inner?FinishingGeometry.InteriorAt(part,note.Element,note.Local,MachiningGeometry.InnerRadius(part,at)):FinishingGeometry.ExteriorAt(part,note.Element,note.Local,ext.Top))*scale);var callout=new SideCallout(target,note.Text,at<total/2);if(PrintMode)callouts.Add(callout);else surfaceCallouts.Add(callout);}

        foreach(var s in part.SetScrews){if(!MachiningGeometry.ValidateScrew(part,s).IsValid)continue;var callout=DrawSideSetScrew(dc,part,s,startX,cy,scale);if(!PrintMode||PrintAnnotationPlan.ScrewView(part,s)=="side")callouts.Add(PrintMode?callout with {Text=$"{s.Thread} · {s.Angle:0.#########}°"}:callout);}
        foreach(var h in part.ExtraHoles){if(!MachiningGeometry.ValidateHole(part,h).IsValid)continue;var callout=DrawSideHole(dc,part,h,startX,cy,scale);if(!PrintMode||PrintAnnotationPlan.HoleView(part,h)=="side")callouts.Add(PrintMode?callout with {Text=PrintAnnotationPlan.HoleText(h)}:callout);if(!PrintMode&&MachiningGeometry.IsRadial(h))surfaceCallouts.Add(callout with {Text=$"{(h.Kind=="Rosca"?"M":"Ø")}{h.Size.TrimStart('M','m','Ø')} lateral · a {h.LocalAxial:0.#########} mm"});}
        if(!PrintMode)DrawEditorSurfaceNotes(dc,surfaceCallouts,cy-maxDia*scale/2-56);
        if(part.DocumentType=="shaft"&&part.ShaftInternalKeyway)DrawSideInteriorKeyway(dc,part,startX,cy,scale);
        if(PrintMode){DrawVisibleSideContour(dc,part,startX,cy,scale);DrawPrintSideDimensions(dc,part,startX,cy,total,maxDia,scale,plan!);DrawSideCallouts(dc,callouts,startX,startX+total*scale,cy,maxDia*scale);}
        if(!PrintMode){Label(dc,$"Longitud total {total:0.#########} mm",18,16,true);Label(dc,part.DocumentType=="shaft"?"Perfil longitudinal del eje":"Sección lateral · escala común X/Y",18,RenderSize.Height-36,false);}
    }

    void DrawFrontRecesses(DrawingContext dc,Part part,double cx,double cy,double scale)
    {
        var hidden=new Pen(PrintMode?new SolidColorBrush(Color.FromRgb(95,95,95)):new SolidColorBrush(Color.FromRgb(92,118,138)),.85){DashStyle=DashStyles.Dash};
        foreach(var r in part.Recesses)
        {
            if(!MachiningGeometry.ValidateRecess(part,r).IsValid)continue;
            bool visible=r.Side.StartsWith(FrontFace=="left"?"Izq":"Der"); var p=visible?outline:hidden;
            dc.DrawEllipse(visible?Brushes.White:null,p,new Point(cx,cy),r.EntranceDiameter*scale/2,r.EntranceDiameter*scale/2);
            if(Math.Abs(r.BottomDiameter-r.EntranceDiameter)>.05)dc.DrawEllipse(null,hidden,new Point(cx,cy),r.BottomDiameter*scale/2,r.BottomDiameter*scale/2);
        }
    }

    void DrawSideRecesses(DrawingContext dc,Part part,double left,double cy,double total,double scale)
    {
        foreach(var r in part.Recesses)
        {
            if(!MachiningGeometry.ValidateRecess(part,r).IsValid)continue;bool fromLeft=r.Side.StartsWith("Izq");var faceElement=fromLeft?part.Elements.First():part.Elements.Last();double baseBore=part.DocumentType=="shaft"?MachiningGeometry.ShaftBoreDiameter(part,faceElement):part.Bore;
            double depth=Math.Min(Math.Max(.1,r.Depth),total)*scale, entrance=Math.Max(baseBore,r.EntranceDiameter)*scale/2, bottom=Math.Max(baseBore,r.BottomDiameter)*scale/2;
            double face=fromLeft?left:left+total*scale, inner=fromLeft?face+depth:face-depth;
            var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(new Point(face,cy-entrance),true,true);c.LineTo(new Point(inner,cy-bottom),true,false);c.LineTo(new Point(inner,cy+bottom),true,false);c.LineTo(new Point(face,cy+entrance),true,false);}g.Freeze();dc.DrawGeometry(Brushes.White,InteriorSidePen(),g);
        }
    }

    SidePrintLayout PlanPrintSide(Part part)
    {
        double total=part.Elements.Sum(e=>e.AxialLength),maxDia=part.Elements.Max(e=>e.Type=="crown"?EffectiveOuter(e):e.Diameter);
        double scale=Math.Min((RenderSize.Width-360)/Math.Max(1,total),(RenderSize.Height-100)/Math.Max(1,maxDia));
        var annotations=new PrintAnnotationPlan(part);var crowns=CrownLegend.Items(part);
        for(int pass=0;pass<20;pass++)
        {
            double start=(RenderSize.Width-total*scale)/2,cursor=start;
            LabelInterval Interval(double center,string text,double font=14){double half=TextShape(text,font,true).Width/2+3;return new LabelInterval(center-half,center+half);}
            var lengths=new List<LabelInterval>();foreach(var e in part.Elements){lengths.Add(Interval(cursor+e.AxialLength*scale/2,$"{e.AxialLength:0.#########}"));cursor+=e.AxialLength*scale;}
            int[] lengthRows=TextLanePlanner.Assign(lengths);
            if(lengths.Count<=4&&lengths.Sum(l=>l.Right-l.Left)+8*Math.Max(0,lengths.Count-1)<=RenderSize.Width-32)lengthRows=new int[lengths.Count];
            if(TextLanePlanner.RowCount(lengthRows)>2)lengthRows=Enumerable.Range(0,lengths.Count).Select(i=>i%2).ToArray();
            var lengthCenters=new double[lengths.Count];
            foreach(int row in lengthRows.Distinct()){var ids=Enumerable.Range(0,lengths.Count).Where(i=>lengthRows[i]==row).ToArray();var positions=TextLanePlanner.SpreadCenters(ids.Select(i=>(lengths[i].Left+lengths[i].Right)/2).ToArray(),ids.Select(i=>lengths[i].Right-lengths[i].Left).ToArray(),16,RenderSize.Width-16);for(int i=0;i<ids.Length;i++)lengthCenters[ids[i]]=positions[i];}
            var positionLabels=annotations.Positions.Select(p=>Interval(start+(p.From+p.To)*scale/2,p.Text)).ToList();
            // Nesting of real dimension lines selects lanes. Text is spread separately,
            // so shrinking a short part does not create a runaway cascade of new lanes.
            int[] positionRows=TextLanePlanner.Assign(annotations.Positions.Select(p=>new LabelInterval(start+p.From*scale,start+p.To*scale)).ToList(),3);
            var positionCenters=positionLabels.Select(l=>(l.Left+l.Right)/2).ToArray();
            foreach(int row in positionRows.Distinct()){var ids=Enumerable.Range(0,positionRows.Length).Where(i=>positionRows[i]==row).OrderBy(i=>positionCenters[i]).ToArray();var positions=TextLanePlanner.SpreadCenters(ids.Select(i=>positionCenters[i]).ToArray(),ids.Select(i=>positionLabels[i].Right-positionLabels[i].Left).ToArray(),16,RenderSize.Width-16);for(int i=0;i<ids.Length;i++)positionCenters[ids[i]]=positions[i];}
            int[] crownRows=new int[crowns.Count];
            var crownCenters=TextLanePlanner.SpreadCenters(crowns.Select(c=>start+c.Center*scale).ToArray(),crowns.Select(c=>TextShape(c.Code,14,true).Width+6).ToArray(),16,RenderSize.Width-16);
            double shapeTop=34+22*Math.Max(0,TextLanePlanner.RowCount(lengthRows)-1)+16;
            double positionY=RenderSize.Height-67-24*Math.Max(0,TextLanePlanner.RowCount(positionRows)-1);
            double shapeBottom=(positionRows.Length>0?positionY-30:RenderSize.Height-61)-26*TextLanePlanner.RowCount(crownRows);
            double available=shapeBottom-shapeTop;
            if(available<38||scale<=0)throw new InvalidOperationException($"No hay espacio suficiente para acotar esta vista lateral sin solapar textos (alto {RenderSize.Height:0}, bandas {shapeTop:0}–{shapeBottom:0}). Reduce los elementos/mecanizados de esta hoja o prepara planos separados.");
            double next=Math.Min(scale,Math.Min((RenderSize.Width-360)/Math.Max(1,total),available/Math.Max(1,maxDia)));
            if(Math.Abs(next-scale)<.0001)return new SidePrintLayout(scale,start,(shapeTop+shapeBottom)/2,lengthRows,lengthCenters,positionRows,positionCenters,positionY,crownRows,crownCenters,annotations);
            scale=next;
        }
        throw new InvalidOperationException("No se pudo organizar la acotación lateral de forma legible.");
    }

    void DrawPrintSideDimensions(DrawingContext dc,Part part,double startX,double cy,double total,double maxDia,double scale,SidePrintLayout plan)
    {
        double x=startX,end=startX+total*scale,midPiece=(startX+end)/2;int index=0,leftStack=0,rightStack=0;
        var diameters=new HashSet<string>();
        var lengths=new List<(double A,double B,double Y,double ObjectY,double LabelX,string Text)>();
        foreach(var element in part.Elements)
        {
            double width=element.AxialLength*scale,height=(element.Type=="crown"?EffectiveOuter(element):element.Diameter)*scale;
            lengths.Add((x,x+width,34+plan.LengthRows[index]*22,cy-height/2,plan.LengthCenters[index],$"{element.AxialLength:0.#########}"));
            string diameterText=$"{(element.Section=="square"&&element.Type!="crown"?"□":"Ø")}{(element.Type=="crown"?EffectiveOuter(element):element.Diameter):0.#########}";
            if(plan.Annotations.Diameters.Any(d=>d.View=="side"&&!d.Interior&&d.Element.Id==element.Id)&&diameters.Add(diameterText)){bool left=x+width/2<midPiece;double objectX=left?x:x+width,dimensionX=left?startX-22-leftStack++*27:end+22+rightStack++*27;DimensionVerticalOutside(dc,objectX,dimensionX,cy-height/2,cy+height/2,diameterText);}
            foreach(var d in plan.Annotations.Diameters.Where(d=>d.View=="side"&&d.Interior&&d.Element.Id==element.Id)){double dimensionX=end+22+rightStack++*27;DimensionVerticalOutside(dc,x+width,dimensionX,cy-d.Value*scale/2,cy+d.Value*scale/2,d.Text);}
            x+=width;index++;
        }
        DrawDimensionBands(dc,lengths);
        var origins=new List<(double A,double B,double Y,double ObjectY,double LabelX,string Text)>();index=0;
        foreach(var position in plan.Annotations.Positions)
        {
            double origin=startX+position.From*scale,to=startX+position.To*scale;
            var element=position.Element;double bottom=element.Type=="crown"?EffectiveOuter(element)/2:-ShaftSurfaceGeometry.Extents(element).Bottom;
            origins.Add((origin,to,plan.PositionY+plan.PositionRows[index]*24,cy+bottom*scale,plan.PositionCenters[index],position.Text));index++;
        }
        DrawDimensionBands(dc,origins);
        double totalY=RenderSize.Height-32;
        DimensionHorizontal(dc,startX,startX+total*scale,totalY,$"LONGITUD TOTAL {total:0.#########}",true);
        var crowns=CrownLegend.Items(part);
        for(int i=0;i<crowns.Count;i++)
        {
            var crown=crowns[i];double px=startX+crown.Center*scale,labelX=plan.CrownCenters[i],y=cy+maxDia*scale/2+18+plan.CrownRows[i]*22;
            var ft=TextShape(crown.Code,14,true);
            dc.DrawLine(new Pen(dimensionLine,.8),new Point(px,cy+EffectiveOuter(crown.Element)*scale/2+4),new Point(labelX,y-ft.Height/2-3));
            dc.DrawRectangle(Brushes.White,null,new Rect(labelX-ft.Width/2-3,y-ft.Height/2-2,ft.Width+6,ft.Height+4));dc.DrawText(ft,new Point(labelX-ft.Width/2,y-ft.Height/2));
        }
    }

    void DrawDimensionBands(DrawingContext dc,List<(double A,double B,double Y,double ObjectY,double LabelX,string Text)> dimensions)
    {
        var pen=new Pen(dimensionLine,1);
        foreach(var d in dimensions)
        {
            bool below=d.Y>d.ObjectY;double direction=below?1:-1;
            dc.DrawLine(pen,new Point(d.A,d.Y+direction*5),new Point(d.A,d.ObjectY+direction*4));dc.DrawLine(pen,new Point(d.B,d.Y+direction*5),new Point(d.B,d.ObjectY+direction*4));
            bool narrow=d.B-d.A<20;double extra=narrow?10:0;dc.DrawLine(pen,new Point(d.A-extra,d.Y),new Point(d.B+extra,d.Y));
            DrawDimensionArrow(dc,d.A,d.Y,narrow?-1:1);DrawDimensionArrow(dc,d.B,d.Y,narrow?1:-1);
            if(Math.Abs(d.LabelX-(d.A+d.B)/2)>1)dc.DrawLine(pen,new Point((d.A+d.B)/2,d.Y-1),new Point(d.LabelX,d.Y-8));
        }
        foreach(var d in dimensions)
        {
            var ft=TextShape(d.Text,14,true);double tx=d.LabelX-ft.Width/2,ty=d.Y-ft.Height-8;
            dc.DrawRectangle(Brushes.White,null,new Rect(tx-3,ty-1,ft.Width+6,ft.Height+2));dc.DrawText(ft,new Point(tx,ty));
        }
    }

    void DrawDimensionArrow(DrawingContext dc,double x,double y,double tailDirection)
    {
        var geometry=new StreamGeometry();using(var c=geometry.Open()){c.BeginFigure(new Point(x,y),true,true);c.LineTo(new Point(x+tailDirection*6,y-2.4),true,false);c.LineTo(new Point(x+tailDirection*6,y+2.4),true,false);}geometry.Freeze();dc.DrawGeometry(dimensionLine,null,geometry);
    }

    void DrawInteriorFinishing(DrawingContext dc,Part part,double start,double cy,double scale)
    {
        foreach(var e in part.Elements.Where(e=>part.Edges.Any(n=>n.ElementId==e.Id&&n.Target=="Interior"&&FinishingGeometry.Validate(part,n).IsValid)||part.Grooves.Any(n=>n.ElementId==e.Id&&n.Target=="Interior"&&FinishingGeometry.Validate(part,n).IsValid)))
        {
            double axial=MachiningGeometry.ElementStart(part,e.Id);var samples=FinishingGeometry.Samples(part,e);double Radius(double local)=>FinishingGeometry.InteriorAt(part,e,local,MachiningGeometry.InnerRadius(part,axial+Math.Clamp(local,.002,e.AxialLength-.002)));
            var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(new Point(start+axial*scale,cy-Radius(0)*scale),true,true);foreach(double x in samples)c.LineTo(new Point(start+(axial+x)*scale,cy-Radius(x)*scale),true,false);foreach(double x in samples.Reverse())c.LineTo(new Point(start+(axial+x)*scale,cy+Radius(x)*scale),true,false);}g.Freeze();dc.DrawGeometry(Brushes.White,InteriorSidePen(),g);
        }
    }
    void DrawVisibleSideContour(DrawingContext dc,Part part,double start,double cy,double scale)
    {
        double x=start,previousTop=0,previousBottom=0;bool first=true;
        foreach(var e in part.Elements){var ext=e.Type=="crown"?(EffectiveOuter(e)/2,-EffectiveOuter(e)/2):ShaftSurfaceGeometry.Extents(e);var samples=FinishingGeometry.Samples(part,e);double top=cy-FinishingGeometry.ExteriorAt(part,e,0,ext.Item1)*scale,bottom=cy+FinishingGeometry.ExteriorAt(part,e,0,-ext.Item2)*scale;var priorTop=new Point(x,top);var priorBottom=new Point(x,bottom);foreach(double local in samples){var nextTop=new Point(x+local*scale,cy-FinishingGeometry.ExteriorAt(part,e,local,ext.Item1)*scale);var nextBottom=new Point(x+local*scale,cy+FinishingGeometry.ExteriorAt(part,e,local,-ext.Item2)*scale);dc.DrawLine(outline,priorTop,nextTop);dc.DrawLine(outline,priorBottom,nextBottom);priorTop=nextTop;priorBottom=nextBottom;}if(first)dc.DrawLine(outline,new Point(x,top),new Point(x,bottom));else{dc.DrawLine(outline,new Point(x,previousTop),new Point(x,top));dc.DrawLine(outline,new Point(x,previousBottom),new Point(x,bottom));}x+=e.AxialLength*scale;previousTop=priorTop.Y;previousBottom=priorBottom.Y;first=false;}
        dc.DrawLine(outline,new Point(x,previousTop),new Point(x,previousBottom));
    }
    IEnumerable<(AxialElement Element,string Text,double Local,bool Inner)> SurfaceNotes(Part part)
    {
        foreach(var e in part.Elements.Where(e=>ShaftSurfaceGeometry.Validate(part,e).IsValid))
        {if(e.FlatEnabled)yield return(e,$"Planificado: bruto Ø{e.Diameter:0.#########} → {e.FlatRemaining:0.#########} · {e.FlatAngle:0.#########}°",e.AxialLength/2,false);if(e.ExternalThread)yield return(e,ShaftSurfaceGeometry.ThreadLabel(e),e.AxialLength/2,false);}
        foreach(var edge in part.Edges.Where(e=>FinishingGeometry.Validate(part,e).IsValid)){var e=MachiningGeometry.Element(part,edge.ElementId)!;yield return(e,FinishingGeometry.Label(edge)+(PrintMode?"":edge.Side=="Izquierda"?" · izq.":" · der."),edge.Side=="Izquierda"?edge.Size/2:e.AxialLength-edge.Size/2,edge.Target=="Interior");}
        foreach(var groove in part.Grooves.Where(g=>FinishingGeometry.Validate(part,g).IsValid))yield return(MachiningGeometry.Element(part,groove.ElementId)!,PrintMode?$"Circlip {(groove.Target=="Interior"?"int.":"ext.")} · {groove.Width:0.#########} × {groove.Depth:0.#########}":FinishingGeometry.Label(groove),groove.LocalAxial+groove.Width/2,groove.Target=="Interior");
    }
    void DrawSideFlatEdges(DrawingContext dc,Part part,double start,double cy,double scale)
    {
        double x=start;foreach(var e in part.Elements)
        {
            double width=e.AxialLength*scale;
            if(e.FlatEnabled&&ShaftSurfaceGeometry.Validate(part,e).IsValid)
            {
                double a=e.FlatAngle*Math.PI/180,c=e.FlatRemaining-e.Diameter/2,t=Math.Sqrt(e.Diameter*e.Diameter/4-c*c);
                var pen=new Pen(outline.Brush,.9);if(Math.Sin(a)<-.001)pen.DashStyle=DashStyles.Dash;
                foreach(double z in new[]{c*Math.Cos(a)+t*Math.Sin(a),c*Math.Cos(a)-t*Math.Sin(a)})dc.DrawLine(pen,new Point(x,cy-z*scale),new Point(x+width,cy-z*scale));
            }
            x+=width;
        }
    }
    void DrawEditorSurfaceNotes(DrawingContext dc,List<SideCallout> notes,double band)
    {
        if(notes.Count==0)return;var texts=notes.Select(n=>TextShape(n.Text,11.5,true)).ToList();
        var centers=notes.Select((n,i)=>Math.Clamp(n.Target.X,texts[i].Width/2+9,Math.Max(texts[i].Width/2+9,RenderSize.Width-texts[i].Width/2-9))).ToArray();
        var rows=TextLanePlanner.Assign(centers.Select((c,i)=>new LabelInterval(c-texts[i].Width/2-3,c+texts[i].Width/2+3)).ToList());
        double top=Math.Max(68+TextLanePlanner.RowCount(rows)*22,band);var pen=new Pen(dimensionLine,.8);
        for(int i=0;i<notes.Count;i++)
        {
            var ft=texts[i];double y=top-rows[i]*22;var end=new Point(centers[i],y+ft.Height+3);var d=end-notes[i].Target;if(d.Length>1){d.Normalize();var n=new Vector(-d.Y,d.X);dc.DrawLine(pen,notes[i].Target,end);dc.DrawLine(pen,notes[i].Target,notes[i].Target+d*6+n*2);dc.DrawLine(pen,notes[i].Target,notes[i].Target+d*6-n*2);}
            dc.DrawRectangle(Brushes.White,null,new Rect(centers[i]-ft.Width/2-2,y-1,ft.Width+4,ft.Height+2));dc.DrawText(ft,new Point(centers[i]-ft.Width/2,y));
        }
    }
    void DrawSideInteriorKeyway(DrawingContext dc,Part part,double start,double cy,double scale)
    {
        if(!MainWindow.ValidateInteriorKeyway(part).IsValid)return;double x=start;
        foreach(var e in part.Elements){double bore=MachiningGeometry.ShaftBoreDiameter(part,e),w=e.AxialLength*scale;if(bore>0){var pen=InteriorSidePen();dc.DrawLine(pen,new Point(x,cy-(bore/2+part.KeyDepth)*scale),new Point(x+w,cy-(bore/2+part.KeyDepth)*scale));}x+=w;}
    }

    double DrawFrontShaftBores(DrawingContext dc,Part part,double cx,double cy,double scale)
    {
        var order=FrontFace=="right"?part.Elements.Reverse().ToList():part.Elements.ToList();double near=0;var hidden=new Pen(PrintMode?new SolidColorBrush(Color.FromRgb(95,95,95)):new SolidColorBrush(Color.FromRgb(92,118,138)),.85){DashStyle=DashStyles.Dash};
        foreach(var element in order.AsEnumerable().Reverse()){double diameter=MachiningGeometry.ShaftBoreDiameter(part,element);if(diameter<=0||!MachiningGeometry.ValidateShaftBore(part,element,diameter).IsValid)continue;double radius=diameter*scale/2;dc.DrawEllipse(null,hidden,new Point(cx,cy),radius,radius);}
        if(order.Count>0){var element=order[0];double diameter=MachiningGeometry.ShaftBoreDiameter(part,element);if(diameter>0&&MachiningGeometry.ValidateShaftBore(part,element,diameter).IsValid){near=diameter*scale/2;dc.DrawEllipse(Brushes.White,outline,new Point(cx,cy),near,near);}}
        return near;
    }

    void DrawSideShaftBores(DrawingContext dc,Part part,double left,double cy,double scale)
    {
        double x=left;foreach(var element in part.Elements){double width=element.AxialLength*scale,diameter=MachiningGeometry.ShaftBoreDiameter(part,element);if(diameter>0&&MachiningGeometry.ValidateShaftBore(part,element,diameter).IsValid){double height=diameter*scale;dc.DrawRectangle(Brushes.White,InteriorSidePen(),new Rect(x,cy-height/2,width,height));}x+=width;}
    }

    void DrawSideTeeth(DrawingContext dc,double x,double width,double cy,double height)
    {
        var pen=new Pen(PrintMode?new SolidColorBrush(Color.FromRgb(80,80,80)):new SolidColorBrush(Color.FromArgb(150,45,79,104)),.8);int lines=Math.Clamp((int)(height/16),5,15);double top=cy-height/2;
        for(int i=1;i<lines;i++){double y=top+height*i/lines;dc.DrawLine(pen,new Point(x+1,y),new Point(x+width-1,y));}
    }

    void DrawFrontSetScrew(DrawingContext dc,Part part,SetScrew screw,double cx,double cy,double boreR,double scale)
    {
        var e=MachiningGeometry.Element(part,screw.ElementId)!;double a=screw.Angle*Math.PI/180,mirror=FrontFace=="right"?-1:1;
        var u=new Vector(mirror*Math.Sin(a),-Math.Cos(a));var t=new Vector(-u.Y,u.X);double outer=MachiningGeometry.OuterRadius(e,screw.Angle)*scale;
        double tip=Math.Max(boreR+3,outer-Math.Max(18,ToolDiameter(screw.Thread)*scale*2.2)),mouth=outer+1,half=Math.Clamp(ToolDiameter(screw.Thread)*scale/2,3.2,7);
        Point At(double r,double side)=>new(cx+u.X*r+t.X*side,cy+u.Y*r+t.Y*side);
        var body=new StreamGeometry();using(var c=body.Open()){c.BeginFigure(At(tip,-half),true,true);c.LineTo(At(mouth,-half),true,false);c.LineTo(At(mouth,half),true,false);c.LineTo(At(tip,half),true,false);}body.Freeze();dc.DrawGeometry(Brushes.White,outline,body);
        double head=mouth+4;dc.DrawLine(new Pen(outline.Brush,2.2),At(head,-half*1.35),At(head,half*1.35));
        for(int i=0;i<4;i++){double r=tip+(mouth-tip)*(i+.35)/4;dc.DrawLine(thin,At(r,-half),At(r+3,half));}
        var label=At(head+5,half+3);if(!PrintMode)Label(dc,$"{screw.Thread} · {screw.Angle:0.#########}°",label.X,label.Y-13,true);
    }

    void DrawFrontShaftKeyway(DrawingContext dc,Part part,ShaftKeyway keyway,double cx,double cy,double scale)
    {
        var e=MachiningGeometry.Element(part,keyway.ElementId)!;double a=keyway.Angle*Math.PI/180,mirror=FrontFace=="right"?-1:1;var u=new Vector(mirror*Math.Sin(a),-Math.Cos(a));var t=new Vector(-u.Y,u.X);double outer=e.Diameter*scale/2,inner=Math.Max(0,outer-keyway.Depth*scale),half=Math.Max(2,keyway.Width*scale/2);
        Point At(double r,double side)=>new(cx+u.X*r+t.X*side,cy+u.Y*r+t.Y*side);var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(At(inner,-half),true,true);c.LineTo(At(outer+1,-half),true,false);c.LineTo(At(outer+1,half),true,false);c.LineTo(At(inner,half),true,false);}g.Freeze();bool visible=MachiningGeometry.FeatureVisibleFromFace(part,e.Id,FrontFace,keyway.Angle,e.Diameter/2);var p=visible?outline:new Pen(outline.Brush,1){DashStyle=DashStyles.Dash};dc.DrawGeometry(visible?Brushes.White:null,p,g);var label=At(outer+5,half+3);if(!PrintMode)Label(dc,PrintMode?$"Chav. {keyway.Width:0.#########} · L{keyway.Length:0.#########}":$"Chav. {keyway.Width:0.#########}×{keyway.Depth:0.#########}",label.X,label.Y-13,false);
    }

    void DrawSideShaftKeyway(DrawingContext dc,Part part,ShaftKeyway keyway,double startX,double cy,double scale)
    {
        var e=MachiningGeometry.Element(part,keyway.ElementId)!;double elementStart=MachiningGeometry.ElementStart(part,e.Id),x1=startX+(elementStart+keyway.LocalAxial)*scale,x2=x1+keyway.Length*scale,a=keyway.Angle*Math.PI/180,projection=Math.Cos(a),outer=e.Diameter*scale/2,depth=Math.Max(2,keyway.Depth*scale);
        string caption=PrintMode?$"Chav. {keyway.Width:0.#########} · L{keyway.Length:0.#########}":$"Chav. {keyway.Width:0.#########}×{keyway.Depth:0.#########} · L{keyway.Length:0.#########}";
        if(Math.Abs(projection)>.25){double sign=-Math.Sign(projection),surface=cy+sign*outer,inside=surface-sign*depth;dc.DrawRectangle(Brushes.White,outline,new Rect(x1,Math.Min(surface,inside),Math.Max(1,x2-x1),Math.Abs(surface-inside)));if(!PrintMode)Label(dc,caption,x1,Math.Min(surface,inside)-34,false);}
        else{var hidden=new Pen(PrintMode?new SolidColorBrush(Color.FromRgb(95,95,95)):new SolidColorBrush(Color.FromRgb(92,118,138)),.9){DashStyle=DashStyles.Dash};double half=Math.Max(2,keyway.Width*scale/2);var caps=MaterialGeometry.KeywayCaps(part,keyway);DrawKeywayOutline(dc,hidden,x1,x2,cy,half,caps.Left,caps.Right);if(!PrintMode)Label(dc,caption,x1,cy-half-18,false);}
    }

    SideCallout DrawSideSetScrew(DrawingContext dc,Part part,SetScrew screw,double startX,double cy,double scale)
    {
        var e=MachiningGeometry.Element(part,screw.ElementId)!;double global=MachiningGeometry.GlobalAxial(part,e.Id,screw.LocalAxial),x=startX+global*scale,a=screw.Angle*Math.PI/180,projection=Math.Cos(a),outer=MachiningGeometry.OuterRadius(e,screw.Angle)*scale;
        double dia=Math.Clamp(ToolDiameter(screw.Thread)*scale,6,13),half=dia/2;
        string text=$"Prisionero {screw.Thread} · {e.Label} · {screw.Angle:0.#########}°";
        if(Math.Abs(projection)<.24){double y=cy;dc.DrawEllipse(Brushes.White,outline,new Point(x,y),half+2,half+2);dc.DrawLine(outline,new Point(x-half,y),new Point(x+half,y));return new SideCallout(new Point(x,y),text,x<RenderSize.Width/2);}
        double sign=-Math.Sign(projection),mouthY=cy+sign*outer,depth=Math.Max(20,dia*2.2),tipY=mouthY-sign*depth,headY=mouthY+sign*5;
        dc.DrawRectangle(Brushes.White,outline,new Rect(x-half,Math.Min(mouthY,tipY),dia,Math.Abs(tipY-mouthY)));
        dc.DrawLine(new Pen(outline.Brush,2.2),new Point(x-half*1.4,headY),new Point(x+half*1.4,headY));
        for(int i=0;i<5;i++){double y=tipY+(mouthY-tipY)*(i+.3)/5;dc.DrawLine(thin,new Point(x-half,y),new Point(x+half,y+sign*3));}
        return new SideCallout(new Point(x,headY),text,x<RenderSize.Width/2);
    }

    static void DrawKeywayOutline(DrawingContext dc,Pen pen,double x1,double x2,double cy,double half,bool left,bool right)
    {
        double l=left?half:0,r=right?half:0;var g=new StreamGeometry();
        using(var c=g.Open())
        {
            c.BeginFigure(new Point(x1+l,cy-half),false,true);c.LineTo(new Point(x2-r,cy-half),true,false);
            if(right)c.ArcTo(new Point(x2-r,cy+half),new Size(half,half),0,false,SweepDirection.Clockwise,true,false);else c.LineTo(new Point(x2,cy+half),true,false);
            c.LineTo(new Point(x1+l,cy+half),true,false);
            if(left)c.ArcTo(new Point(x1+l,cy-half),new Size(half,half),0,false,SweepDirection.Clockwise,true,false);else c.LineTo(new Point(x1,cy-half),true,false);
        }
        g.Freeze();dc.DrawGeometry(null,pen,g);
    }

    SideCallout DrawSideHole(DrawingContext dc,Part part,ExtraHole hole,double startX,double cy,double scale)
    {
        if(MachiningGeometry.IsRadial(hole))return DrawSideRadialHole(dc,part,hole,startX,cy,scale);
        var e=MachiningGeometry.Element(part,hole.ElementId)!;double elementStart=MachiningGeometry.ElementStart(part,e.Id),length=e.AxialLength;
        double from=hole.Kind=="Pasante"?0:hole.Direction=="Cara derecha"?Math.Max(0,length-hole.Depth):0,to=hole.Kind=="Pasante"?length:hole.Direction=="Cara derecha"?length:Math.Min(length,hole.Depth);
        if(hole.Kind=="Pasante"&&hole.ThroughWholePart){elementStart=0;from=0;to=MachiningGeometry.TotalLength(part);}
        double x1=startX+(elementStart+from)*scale,x2=startX+(elementStart+to)*scale,a=hole.Angle*Math.PI/180,y=cy-Math.Cos(a)*hole.Radius*scale,r=Math.Max(2.5,MachiningGeometry.ToolRadius(hole.Size)*scale);
        var hidden=PrintMode?InteriorSidePen():thin;dc.DrawRectangle(PrintMode?null:Brushes.White,hidden,new Rect(Math.Min(x1,x2),y-r,Math.Max(1,Math.Abs(x2-x1)),2*r));
        if(hole.Kind=="Rosca"){double threaded=InternalThreads.Length(hole)*scale,left=hole.Direction=="Cara derecha"?x2-threaded:x1,right=hole.Direction=="Cara derecha"?x2:x1+threaded;for(double x=left+3;x<right-1;x+=5)dc.DrawLine(thin,new Point(x,y-r),new Point(x+(hole.ThreadLeftHand?-3:3),y+r));}
        if(hole.Kind=="Avellanado"){double face=hole.Direction=="Cara derecha"?x2:x1,dir=hole.Direction=="Cara derecha"?-1:1;dc.DrawLine(outline,new Point(face,y-r*1.8),new Point(face+dir*Math.Min(10,Math.Abs(x2-x1)),y-r));dc.DrawLine(outline,new Point(face,y+r*1.8),new Point(face+dir*Math.Min(10,Math.Abs(x2-x1)),y+r));}
        string size=hole.Kind=="Rosca"?InternalThreads.Label(hole) : $"Ø{hole.Size.TrimStart('Ø')}";
        string kind=hole.Kind=="Rosca"?"Rosca":hole.Kind=="Pasante"?"Taladro pasante":hole.Kind=="Avellanado"?"Taladro avellanado":"Taladro ciego";
        return new SideCallout(new Point((x1+x2)/2,y),$"{kind} {size} · {(hole.ThroughWholePart&&hole.Kind=="Pasante"?"toda la pieza":e.Label)} · {(hole.Radius==0?"centrado":$"{hole.Angle:0.#########}°")}{(hole.Kind=="Pasante"?"":$" · prof. {hole.Depth:0.#########}")}",(x1+x2)/2<RenderSize.Width/2);
    }

    void DrawFrontRadialHole(DrawingContext dc,Part part,ExtraHole hole,double cx,double cy,double scale)
    {
        var e=MachiningGeometry.Element(part,hole.ElementId)!;double a=hole.Angle*Math.PI/180,outer=MachiningGeometry.OuterRadius(e,hole.Angle),depth=hole.Kind=="Pasante"?MachiningGeometry.RadialTravel(e,hole.Angle):hole.Depth;
        var u=new Vector((FrontFace=="right"?-1:1)*Math.Sin(a),-Math.Cos(a));var t=new Vector(-u.Y,u.X);double half=MachiningGeometry.ToolRadius(hole.Size)*scale;
        Point At(double radius,double side)=>new(cx+u.X*radius*scale+t.X*side,cy+u.Y*radius*scale+t.Y*side);
        var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(At(outer,-half),false,true);c.LineTo(At(outer-depth,-half),true,false);c.LineTo(At(outer-depth,half),true,false);c.LineTo(At(outer,half),true,false);}g.Freeze();
        // Radial drilling lies behind the end face: no fictitious axial circle.
        dc.DrawGeometry(null,new Pen(outline.Brush,.9){DashStyle=DashStyles.Dash},g);
    }

    SideCallout DrawSideRadialHole(DrawingContext dc,Part part,ExtraHole hole,double startX,double cy,double scale)
    {
        var e=MachiningGeometry.Element(part,hole.ElementId)!;double x=startX+MachiningGeometry.GlobalAxial(part,e.Id,hole.LocalAxial)*scale,a=hole.Angle*Math.PI/180,projection=Math.Cos(a),outer=MachiningGeometry.OuterRadius(e,hole.Angle),depth=hole.Kind=="Pasante"?MachiningGeometry.RadialTravel(e,hole.Angle):hole.Depth,half=MachiningGeometry.ToolRadius(hole.Size)*scale;
        var hidden=new Pen(outline.Brush,.9){DashStyle=DashStyles.Dash};Point target;
        if(Math.Abs(projection)<.05){bool visible=Math.Sin(a)>0||hole.Kind=="Pasante";var pen=visible?outline:hidden;dc.DrawEllipse(visible?Brushes.White:null,pen,new Point(x,cy),half,half);if(hole.Kind=="Rosca")dc.DrawEllipse(null,pen,new Point(x,cy),half*1.12,half*1.12);target=new Point(x,cy);}
        else{double mouth=cy-outer*projection*scale,tip=cy-(outer-depth)*projection*scale;dc.DrawRectangle(null,hidden,new Rect(x-half,Math.Min(mouth,tip),2*half,Math.Max(.1,Math.Abs(tip-mouth))));if(hole.Kind=="Rosca"){double threadTip=mouth+InternalThreads.Length(hole)*projection*scale;for(double y=Math.Min(mouth,threadTip)+4;y<Math.Max(mouth,threadTip)-1;y+=6)dc.DrawLine(hidden,new Point(x-half,y),new Point(x+half,y+(hole.ThreadLeftHand?-2:2)));}target=new Point(x,mouth);}
        string size=hole.Kind=="Rosca"?InternalThreads.Label(hole):"Ø"+hole.Size.TrimStart('M','m','Ø');string text=$"{hole.Kind} {size} lateral · {e.Label} · {hole.Angle:0.#########}°"+(hole.Kind=="Pasante"?"":$" · prof. {hole.Depth:0.#########}");
        return new SideCallout(target,text,x<RenderSize.Width/2);
    }

    void DrawSideCallouts(DrawingContext dc,IReadOnlyList<SideCallout> callouts,double pieceLeft,double pieceRight,double cy,double pieceHeight)
    {
        if(callouts.Count==0)return;
        var left=callouts.Where(c=>c.PreferLeft).OrderBy(c=>c.Target.Y).ToList();
        var right=callouts.Where(c=>!c.PreferLeft).OrderBy(c=>c.Target.Y).ToList();
        DrawCalloutColumn(dc,left,true,pieceLeft,cy,pieceHeight);
        DrawCalloutColumn(dc,right,false,pieceRight,cy,pieceHeight);
    }

    void DrawCalloutColumn(DrawingContext dc,List<SideCallout> items,bool left,double edge,double cy,double pieceHeight)
    {
        if(items.Count==0)return;
        double usableTop=Mode==DrawingMode.Front?44:62,usableBottom=RenderSize.Height-(Mode==DrawingMode.Front?24:48);
        double anchorX=left?Math.Max(36,edge-34):Math.Min(RenderSize.Width-36,edge+34);
        double width=Math.Max(20,left?anchorX-14:RenderSize.Width-anchorX-14);
        var heights=items.Select(item=>{var ft=TextShape(item.Text,12.5,true);ft.MaxTextWidth=width;return ft.Height;}).ToArray();
        if(heights.Sum()+8*(items.Count-1)>usableBottom-usableTop)throw new InvalidOperationException("No hay espacio para las llamadas de esta vista sin cortar o solapar sus textos. Prepara una hoja menos cargada.");
        var tops=new double[items.Count];
        for(int i=0;i<items.Count;i++){double preferred=items[i].Target.Y+(Mode==DrawingMode.Side?(items[i].Target.Y<=cy?-18:18):0);tops[i]=Math.Max(i==0?usableTop:tops[i-1]+heights[i-1]+8,preferred-heights[i]/2);}
        if(tops[^1]+heights[^1]>usableBottom){tops[^1]=usableBottom-heights[^1];for(int i=items.Count-2;i>=0;i--)tops[i]=Math.Min(tops[i],tops[i+1]-8-heights[i]);}
        for(int i=0;i<items.Count;i++)
        {
            double y=tops[i]+heights[i]/2;
            DrawExternalLeader(dc,items[i],anchorX,y,left);
        }
    }

    void DrawExternalLeader(DrawingContext dc,SideCallout callout,double anchorX,double anchorY,bool left)
    {
        var pen=new Pen(dimensionLine,1);Vector direction=new(anchorX-callout.Target.X,anchorY-callout.Target.Y);if(direction.Length<1)direction=new Vector(left?-1:1,0);direction.Normalize();
        Point arrowBase=callout.Target+direction*8;Vector normal=new(-direction.Y,direction.X);
        dc.DrawLine(pen,callout.Target,arrowBase+normal*3.2);dc.DrawLine(pen,callout.Target,arrowBase-normal*3.2);
        double elbowX=left?anchorX+13:anchorX-13;Point elbow=new(elbowX,anchorY);dc.DrawLine(pen,callout.Target,elbow);dc.DrawLine(pen,elbow,new Point(anchorX,anchorY));
        var ft=TextShape(callout.Text,12.5,true);ft.MaxTextWidth=Math.Max(20,left?anchorX-14:RenderSize.Width-anchorX-14);double tx=left?Math.Max(4,anchorX-ft.Width-6):anchorX+6,ty=anchorY-ft.Height/2;
        dc.DrawRectangle(Brushes.White,null,new Rect(tx-2,ty-1,ft.Width+4,ft.Height+3));dc.DrawText(ft,new Point(tx,ty));
    }

    static double ToolDiameter(string text)=>MachiningGeometry.ToolRadius(text)*2;

    static double PitchDiameter(AxialElement e)=>DrawingMetrics.Pitch(e);
    static double EffectiveOuter(AxialElement e)=>DrawingMetrics.Outer(e);
    static Point P(double cx,double cy,double r,double a)=>new(cx+Math.Cos(a)*r,cy+Math.Sin(a)*r);
    static double Smooth(double x)=>x*x*(3-2*x);
    void DimensionHorizontal(DrawingContext dc,double x1,double x2,double y,string text,bool below=false){double font=PrintMode?14:10,tick=PrintMode?6:4;var p=new Pen(dimensionLine,PrintMode?1.05:.65);dc.DrawLine(p,new Point(x1,y),new Point(x2,y));dc.DrawLine(p,new Point(x1,y-tick),new Point(x1,y+tick));dc.DrawLine(p,new Point(x2,y-tick),new Point(x2,y+tick));var ft=TextShape(text,font,PrintMode);double ty=below?y+5:y-font-5;dc.DrawRectangle(Brushes.White,null,new Rect((x1+x2-ft.Width)/2-3,ty-1,ft.Width+6,font+5));dc.DrawText(ft,new Point((x1+x2-ft.Width)/2,ty));}
    void DimensionVertical(DrawingContext dc,double x,double y1,double y2,string text,bool right){double tick=6;var p=new Pen(dimensionLine,1.05);dc.DrawLine(p,new Point(x,y1),new Point(x,y2));dc.DrawLine(p,new Point(x-tick,y1),new Point(x+tick,y1));dc.DrawLine(p,new Point(x-tick,y2),new Point(x+tick,y2));var ft=TextShape(text,13,true);double tx=right?x+7:x-ft.Width-7,ty=(y1+y2-ft.Height)/2;dc.DrawRectangle(Brushes.White,null,new Rect(tx-2,ty-2,ft.Width+4,ft.Height+4));dc.DrawText(ft,new Point(tx,ty));}
    void DimensionVerticalOutside(DrawingContext dc,double objectX,double dimensionX,double y1,double y2,string text){var p=new Pen(dimensionLine,1);dc.DrawLine(p,new Point(objectX,y1),new Point(dimensionX,y1));dc.DrawLine(p,new Point(objectX,y2),new Point(dimensionX,y2));dc.DrawLine(p,new Point(dimensionX,y1),new Point(dimensionX,y2));dc.DrawLine(p,new Point(dimensionX-5,y1),new Point(dimensionX+5,y1));dc.DrawLine(p,new Point(dimensionX-5,y2),new Point(dimensionX+5,y2));var ft=TextShape(text,13,true);double centerY=(y1+y2)/2;dc.PushTransform(new RotateTransform(-90,dimensionX,centerY));dc.DrawRectangle(Brushes.White,null,new Rect(dimensionX-ft.Width/2-2,centerY-ft.Height/2-2,ft.Width+4,ft.Height+4));dc.DrawText(ft,new Point(dimensionX-ft.Width/2,centerY-ft.Height/2));dc.Pop();}
    void Leader(DrawingContext dc,string text,double fromX,double fromY,double toX,double toY){var p=new Pen(dimensionLine,1);dc.DrawLine(p,new Point(fromX,fromY),new Point(toX,toY));double dir=toX>=fromX?1:-1;dc.DrawLine(p,new Point(toX,toY),new Point(toX+dir*25,toY));var ft=TextShape(text,13,true);double tx=dir>0?toX+29:toX-ft.Width-29;dc.DrawRectangle(Brushes.White,null,new Rect(tx-2,toY-ft.Height-3,ft.Width+4,ft.Height+4));dc.DrawText(ft,new Point(tx,toY-ft.Height-1));}
    FormattedText TextShape(string text,double size,bool strong)=>new(text,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,strong?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),size,dimensionText,VisualTreeHelper.GetDpi(this).PixelsPerDip);
    void Label(DrawingContext dc,string text,double x,double y,bool strong){var ft=TextShape(text,PrintMode?14:13,strong);dc.DrawText(ft,new Point(x,y));}
}

public sealed class AxialElementPreview : FrameworkElement
{
    readonly Pen pen=new(new SolidColorBrush(Color.FromRgb(28,65,92)),1.2);
    readonly Brush fill=new LinearGradientBrush(Color.FromRgb(247,250,252),Color.FromRgb(202,220,233),45);
    public AxialElementPreview(){DataContextChanged+=(_,_)=>InvalidateVisual();}
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);if(DataContext is not AxialElement e)return;double cx=RenderSize.Width/2,cy=RenderSize.Height/2;
        if(e.Type!="crown")
        {
            if(e.FlatEnabled&&e.Section=="round"&&e.FlatRemaining>e.Diameter/2&&e.FlatRemaining<e.Diameter){DrawFlatPreview(dc,e);return;}
            if(e.ExternalThread){dc.DrawRectangle(fill,pen,new Rect(cx-24,cy-23,48,46));dc.DrawEllipse(fill,pen,new Point(cx,cy-23),24,6);for(double y=cy-15;y<cy+21;y+=7)dc.DrawLine(pen,new Point(cx-23,y),new Point(cx+23,y+4));return;}
            if(e.Section=="square"){double side=48,depth=10;var front=new Rect(cx-side/2,cy-side/2+4,side,side);dc.DrawRectangle(fill,pen,front);var top=new StreamGeometry();using(var c=top.Open()){c.BeginFigure(new Point(front.Left,front.Top),true,true);c.LineTo(new Point(front.Left+depth,front.Top-depth),true,false);c.LineTo(new Point(front.Right+depth,front.Top-depth),true,false);c.LineTo(new Point(front.Right,front.Top),true,false);}top.Freeze();dc.DrawGeometry(fill,pen,top);dc.DrawLine(pen,new Point(front.Right,front.Top),new Point(front.Right+depth,front.Top-depth));dc.DrawLine(pen,new Point(front.Right,front.Bottom),new Point(front.Right+depth,front.Bottom-depth));dc.DrawLine(pen,new Point(front.Right+depth,front.Top-depth),new Point(front.Right+depth,front.Bottom-depth));return;}
            double w=48,h=54,ellipse=13;dc.DrawRectangle(fill,pen,new Rect(cx-w/2,cy-h/2+ellipse/2,w,h-ellipse));dc.DrawEllipse(fill,pen,new Point(cx,cy-h/2+ellipse/2),w/2,ellipse/2);dc.DrawEllipse(null,pen,new Point(cx,cy+h/2-ellipse/2),w/2,ellipse/2);dc.DrawEllipse(Brushes.White,pen,new Point(cx,cy-h/2+ellipse/2),5,2.6);return;
        }
        int z=Math.Clamp(e.Teeth,8,24);double outer=Math.Min(RenderSize.Width,RenderSize.Height)*.38,root=outer*.79;var g=new StreamGeometry();using(var c=g.Open()){for(int i=0;i<z*4;i++){double u=i/(double)(z*4),phase=i%4,r=phase is 1 or 2?outer:root,a=-Math.PI/2+u*Math.PI*2;var p=new Point(cx+Math.Cos(a)*r,cy+Math.Sin(a)*r);if(i==0)c.BeginFigure(p,true,true);else c.LineTo(p,true,false);}}g.Freeze();dc.DrawGeometry(fill,pen,g);dc.DrawEllipse(Brushes.White,pen,new Point(cx,cy),outer*.31,outer*.31);dc.DrawEllipse(null,new Pen(new SolidColorBrush(Color.FromRgb(111,139,158)),.7){DashStyle=DashStyles.Dash},new Point(cx,cy),outer*.58,outer*.58);
    }
    void DrawFlatPreview(DrawingContext dc,AxialElement e)
    {
        // Orthographic extrusion of the actual D section; no cylinder/rectangle collage.
        var contour=ShaftSurfaceGeometry.Contour(e);double length=e.AxialLength;
        Point Project(double x,Point yz)=>new((x+yz.X)/Math.Sqrt(2),(x-yz.X-2*yz.Y)/Math.Sqrt(6));
        var front=contour.Select(p=>Project(length,p)).ToList();var back=contour.Select(p=>Project(0,p)).ToList();
        var all=front.Concat(back).ToList();double minX=all.Min(p=>p.X),maxX=all.Max(p=>p.X),minY=all.Min(p=>p.Y),maxY=all.Max(p=>p.Y);
        double scale=Math.Min((RenderSize.Width-18)/Math.Max(1,maxX-minX),(RenderSize.Height-12)/Math.Max(1,maxY-minY));
        Point Screen(Point p)=>new((RenderSize.Width-(maxX-minX)*scale)/2+(p.X-minX)*scale,(RenderSize.Height-(maxY-minY)*scale)/2+(p.Y-minY)*scale);
        Geometry Polygon(IEnumerable<Point> points){var g=new StreamGeometry();using(var c=g.Open()){bool first=true;foreach(var p in points){var s=Screen(p);if(first){c.BeginFigure(s,true,true);first=false;}else c.LineTo(s,true,false);}}g.Freeze();return g;}
        static double Cross(Point a,Point b,Point c)=>(b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X);
        var sorted=all.Distinct().OrderBy(p=>p.X).ThenBy(p=>p.Y).ToList();var lower=new List<Point>();var upper=new List<Point>();
        foreach(var p in sorted){while(lower.Count>=2&&Cross(lower[^2],lower[^1],p)<=0)lower.RemoveAt(lower.Count-1);lower.Add(p);}
        foreach(var p in sorted.AsEnumerable().Reverse()){while(upper.Count>=2&&Cross(upper[^2],upper[^1],p)<=0)upper.RemoveAt(upper.Count-1);upper.Add(p);}
        dc.DrawGeometry(fill,pen,Polygon(lower.Take(lower.Count-1).Concat(upper.Take(upper.Count-1))));
        double a=e.FlatAngle*Math.PI/180,b=Math.Acos((e.FlatRemaining-e.Diameter/2)/(e.Diameter/2));
        if(Math.Cos(a)-Math.Sin(a)>0)
        {
            var p=new Point(Math.Sin(a-b)*e.Diameter/2,Math.Cos(a-b)*e.Diameter/2);var q=new Point(Math.Sin(a+b)*e.Diameter/2,Math.Cos(a+b)*e.Diameter/2);
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(218,233,243)),pen,Polygon(new[]{Project(0,p),Project(length,p),Project(length,q),Project(0,q)}));
        }
        dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(249,252,254),Color.FromRgb(195,215,229),35),pen,Polygon(front));
    }
}

public sealed class PartThumbnail : FrameworkElement
{
    public static readonly DependencyProperty PartProperty=DependencyProperty.Register(nameof(Part),typeof(Part),typeof(PartThumbnail),new FrameworkPropertyMetadata(null,FrameworkPropertyMetadataOptions.AffectsRender));
    public Part? Part { get=>(Part?)GetValue(PartProperty);set=>SetValue(PartProperty,value); }
    readonly Pen pen=new(new SolidColorBrush(Color.FromRgb(30,70,99)),1.35){LineJoin=PenLineJoin.Round};
    readonly Brush fill=new LinearGradientBrush(Color.FromRgb(246,250,252),Color.FromRgb(201,220,233),35);
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);var part=Part;if(part is null||part.Elements.Count==0)return;if(part.DocumentType=="shaft"){DrawShaft(dc,part);return;}double cx=RenderSize.Width/2,cy=RenderSize.Height/2,max=Math.Min(RenderSize.Width,RenderSize.Height)*.39;
        double maxDia=Math.Max(part.Bore,part.Elements.Max(x=>x.Type=="crown"?DrawingMetrics.Outer(x):x.Section=="square"?x.Diameter*Math.Sqrt(2):x.Diameter)),scale=max/Math.Max(1,maxDia/2);
        foreach(var e in part.Elements.Reverse())
        {
            if(e.Type=="crown")DrawCrown(dc,e,cx,cy,DrawingMetrics.Outer(e)*scale/2);
            else if(e.Section=="square"){double side=e.Diameter*scale;dc.DrawRectangle(fill,pen,new Rect(cx-side/2,cy-side/2,side,side));}
            else dc.DrawEllipse(fill,pen,new Point(cx,cy),e.Diameter*scale/2,e.Diameter*scale/2);
        }
        if(part.Bore>0)dc.DrawEllipse(Brushes.White,pen,new Point(cx,cy),part.Bore*scale/2,part.Bore*scale/2);
        if(part.Keyway&&part.Bore>0){double bore=part.Bore*scale/2,w=Math.Max(4,part.KeyWidth*scale),d=Math.Max(3,part.KeyDepth*scale);dc.DrawRectangle(Brushes.White,pen,new Rect(cx-w/2,cy-bore,w,d));}
    }
    void DrawCrown(DrawingContext dc,AxialElement e,double cx,double cy,double outer)
    {
        int teeth=Math.Clamp(e.Teeth,8,36),points=teeth*4;double root=outer*(e.Family=="chain"?.78:.82);var g=new StreamGeometry();using(var c=g.Open()){for(int i=0;i<points;i++){double phase=i%4,r=phase is 1 or 2?outer:root,a=-Math.PI/2+2*Math.PI*i/points;var p=new Point(cx+Math.Cos(a)*r,cy+Math.Sin(a)*r);if(i==0)c.BeginFigure(p,true,true);else c.LineTo(p,true,false);}}g.Freeze();dc.DrawGeometry(fill,pen,g);
    }
    void DrawShaft(DrawingContext dc,Part part)
    {
        double total=part.Elements.Sum(x=>x.AxialLength),maxDia=part.Elements.Max(x=>x.Diameter),sx=(RenderSize.Width-18)/Math.Max(1,total),sy=(RenderSize.Height-18)/Math.Max(1,maxDia),scale=Math.Min(sx,sy),x=(RenderSize.Width-total*scale)/2,cy=RenderSize.Height/2;
        foreach(var e in part.Elements){double w=e.AxialLength*scale,h=e.Diameter*scale;var ext=ShaftSurfaceGeometry.Extents(e);dc.DrawRectangle(fill,pen,new Rect(x,cy-ext.Top*scale,w,(ext.Top-ext.Bottom)*scale));if(e.ExternalThread)for(double at=x+3;at<x+w-4;at+=7)dc.DrawLine(pen,new Point(at,cy-ext.Top*scale+1),new Point(at+3,cy-ext.Top*scale+5));if(e.Section=="square"){dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(92,120,140)),.8),new Point(x,cy-h/2),new Point(x+w,cy+h/2));dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(92,120,140)),.8),new Point(x,cy+h/2),new Point(x+w,cy-h/2));}x+=w;}
    }
}
