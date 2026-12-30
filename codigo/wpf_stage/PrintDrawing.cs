using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace CroquizadorWpf;

public sealed record PrintTextBox(string Role,string Text,Rect Bounds);
public sealed record PrintAnnotationLine(string Role,Point Start,Point End);
public sealed class PrintViewAudit
{
    public string View { get; init; }="";
    public double Scale { get; set; }
    public Rect GeometryBounds { get; set; }
    public List<PrintTextBox> Texts { get; }=[];
    public List<string> Errors { get; }=[];
    public List<PrintAnnotationLine> Lines { get; }=[];
}

/// <summary>Printing only. Every contour comes from the same finished OCCT solid.
/// Dimensions/feature references are planned from the parametric document.</summary>
public sealed class PrintDrawing
{
    const double Font=17,Lane=32;
    static readonly Brush Ink=new SolidColorBrush(Color.FromRgb(22,78,122));
    static readonly Brush Blue=new SolidColorBrush(Color.FromRgb(80,142,183));
    static readonly Pen Dim=new(Blue,1);
    static readonly Pen Visible=new(Brushes.Black,1.35){LineJoin=PenLineJoin.Round};
    static readonly Pen Hidden=new(new SolidColorBrush(Color.FromRgb(75,75,75)),.85){DashStyle=new DashStyle(new[]{5.0,3.0},0)};
    readonly Part part;
    readonly CadModel model;
    readonly PrintAnnotationPlan plan;
    readonly string view;
    readonly double width,height;
    readonly PrintViewAudit audit;
    readonly HashSet<string>? selection;
    bool Selected(string key)=>selection is null||selection.Contains(key);
    public static string[] AnnotationKeys(Part part,string view)
    {
        var plan=new PrintAnnotationPlan(part);var keys=new List<string>();
        for(int i=0;i<plan.Diameters.Count;i++)if(plan.Diameters[i].View==view)keys.Add("d"+i);
        for(int i=0;i<plan.Features.Count;i++)if(plan.Features[i].View==view)keys.Add("f"+i);
        if(view=="side")
        {
            for(int i=0;i<part.Elements.Count;i++)keys.Add("l"+i);
            for(int i=0;i<plan.Positions.Count;i++)keys.Add("p"+i);
            for(int i=0;i<part.Edges.Count;i++)keys.Add("e"+i);
            for(int i=0;i<part.Elements.Count;i++)if(part.Elements[i].FlatEnabled||part.Elements[i].ExternalThread)keys.Add("s"+i);
            for(int i=0;i<CrownLegend.Items(part).Count;i++)keys.Add("c"+i);
            for(int i=0;i<RowDimensions(part).Count;i++)keys.Add("r"+i);
        }
        return keys.ToArray();
    }
    /// <summary>Coronas dobles y triples: ancho de una fila y distancia entre centros de filas, una vez por corona distinta.</summary>
    static List<(double From,double To,string Text)> RowDimensions(Part part)
    {
        var list=new List<(double,double,string)>();var seen=new HashSet<string>();
        foreach(var e in part.Elements.Where(e=>ChainRows.Count(e)>1&&seen.Add($"{e.ChainCode} {e.Width}")))
        {
            double at=MachiningGeometry.ElementStart(part,e.Id),w=ChainRows.Width(e),step=ChainRows.Step(e);
            list.Add((at,at+w,$"{w:0.##}"));list.Add((at+w/2,at+w/2+step,$"{step:0.##}"));
        }
        return list;
    }
    readonly List<(Point Target,string Text,bool Left)> callouts=[];
    readonly List<(double X,double A,double B)> witnesses=[];
    DrawingContext dc=null!;
    double scale,cx,cy,startX;
    double leftReserve,rightReserve;
    readonly List<SectionProfile> sections=[];
    /// <summary>Laterales: "side" (semicorte, hojas de detalle), "exterior" (vista sin cortes) y "section" (corte completo A–A).</summary>
    bool Lateral=>view is "side" or "exterior" or "section";
    bool Exterior=>view=="exterior";
    bool Cut=>view=="section";
    /// <summary>Hoja con lateral cortada: d + t2 se acota en el corte, no en la frontal.</summary>
    public bool KeyDepthInSection { get; init; }
    /// <summary>Escala máxima impuesta (la lateral cortada usa la de la exterior para que coincidan).</summary>
    public double? ScaleLimit { get; init; }
    bool? blockedSideLeft;   // lado ocupado por la cota d + t2: ninguna llamada pasa por él
    SectionProfile? section;
    readonly List<(Point A,Point B)> obstacles=[];
    static readonly Pen Thin=new(Brushes.Black,.7);
    static readonly Pen Hatch=new(new SolidColorBrush(Color.FromRgb(110,110,110)),.6);
    public PrintDrawing(Part part,CadModel model,string view,double width,double height,HashSet<string>? selection=null)
    {
        this.part=part;this.model=model;this.view=view;this.width=width;this.height=height;
        this.selection=selection;plan=new PrintAnnotationPlan(part);
        if(selection is not null)
        {
            for(int i=plan.Diameters.Count-1;i>=0;i--)if(!Selected("d"+i))plan.Diameters.RemoveAt(i);
            for(int i=plan.Features.Count-1;i>=0;i--)if(!Selected("f"+i))plan.Features.RemoveAt(i);
            for(int i=plan.Positions.Count-1;i>=0;i--)if(!Selected("p"+i))plan.Positions.RemoveAt(i);
        }
        audit=new PrintViewAudit{View=view};
    }
    /// <summary>Solo para el banco de diagnóstico: devuelve el dibujo aunque la auditoría falle.</summary>
    public static bool DiagnosticNoThrow { get; set; }
    public (DrawingGroup Drawing,PrintViewAudit Audit) Build()
    {
        if(!model.Views.TryGetValue(Lateral?"side":view,out var projection)||projection.Visible.Length==0)throw new InvalidOperationException("El motor CAD no incluye las tres proyecciones ortográficas. Actualiza el motor integrado.");
        var visual=new DrawingVisual();using(dc=visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,width,height));
            if(Lateral)Side(projection);else Front(projection);
            FlushWitnesses();
        }
        ValidateText();if(audit.Errors.Count>0&&!DiagnosticNoThrow)throw new PdfLayoutException("El plano no cabe con claridad: "+string.Join("; ",audit.Errors.Distinct()));
        return(visual.Drawing,audit);
    }
    FormattedText Text(string text,double size=Font)=>new(text,CultureInfo.GetCultureInfo("es-ES"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,Ink,1);
    void Label(string text,double x,double y,string role,double size=Font)
    {
        var ft=Text(text,size);var box=new Rect(x,y,ft.Width,ft.Height);
        audit.Texts.Add(new PrintTextBox(role,text,box));dc.DrawText(ft,new Point(x,y));
    }
    void CenterLabel(string text,double x,double y,string role,double size=Font){var ft=Text(text,size);Label(text,x-ft.Width/2,y,role,size);}
    void ValidateText()
    {
        var bounds=new Rect(0,0,width,height);
        foreach(var t in audit.Texts)
        {
            if(!bounds.Contains(t.Bounds))audit.Errors.Add($"texto fuera de hoja ({t.Text})");
            if(t.Role=="inside")
            {
                var box=t.Bounds;box.Inflate(1,1);
                if(obstacles.Any(o=>Intersects(o.A,o.B,box)))audit.Errors.Add($"cota sobre una arista ({t.Text})");
                if(sections.Any(sc=>sc.Hatched.FillContainsWithDetail(new RectangleGeometry(box))!=IntersectionDetail.Empty))audit.Errors.Add($"cota sobre zona rayada ({t.Text})");
            }
            else if(t.Role!="identity"&&t.Bounds.IntersectsWith(audit.GeometryBounds))audit.Errors.Add($"texto sobre pieza ({t.Text})");
        }
        for(int i=0;i<audit.Texts.Count;i++)for(int j=i+1;j<audit.Texts.Count;j++)
            if(audit.Texts[i].Bounds.IntersectsWith(audit.Texts[j].Bounds))audit.Errors.Add($"textos solapados ({audit.Texts[i].Text}/{audit.Texts[j].Text})");
        foreach(var line in audit.Lines)foreach(var text in audit.Texts)
            if(Intersects(line.Start,line.End,text.Bounds))audit.Errors.Add($"línea de {line.Role} sobre texto ({text.Text})");
    }
    static bool Intersects(Point a,Point b,Rect r)
    {
        double low=0,high=1,dx=b.X-a.X,dy=b.Y-a.Y;
        bool Clip(double p,double q){if(Math.Abs(p)<1e-9)return q>=0;double t=q/p;if(p<0){if(t>high)return false;low=Math.Max(low,t);}else{if(t<low)return false;high=Math.Min(high,t);}return true;}
        return Clip(-dx,a.X-r.Left)&&Clip(dx,r.Right-a.X)&&Clip(-dy,a.Y-r.Top)&&Clip(dy,r.Bottom-a.Y)&&high>=low;
    }
    void AnnotationLine(Point a,Point b,string role)
    {
        audit.Lines.Add(new PrintAnnotationLine(role,a,b));dc.DrawLine(Dim,a,b);
    }
    Point Project(double axial,double radius,double angle)
    {
        double a=angle*Math.PI/180;
        return Lateral?new(startX+axial*scale,cy-radius*Math.Cos(a)*scale):new(cx+(view=="right"?-1:1)*radius*Math.Sin(a)*scale,cy-radius*Math.Cos(a)*scale);
    }
    void Geometry(CadProjection projection)
    {
        Point Map(double[] p)=>Lateral?new(startX+p[0]*scale,cy+p[1]*scale):new(cx+p[0]*scale,cy+p[1]*scale);
        var p=projection.Visible.SelectMany(line=>line).Select(Map).ToArray();
        audit.GeometryBounds=new Rect(new Point(p.Min(n=>n.X),p.Min(n=>n.Y)),new Point(p.Max(n=>n.X),p.Max(n=>n.Y)));
        audit.Scale=scale;
        var axis=new Pen(new SolidColorBrush(Color.FromRgb(135,135,135)),.65){DashStyle=new DashStyle(new[]{12.0,3.0,2.0,3.0},0)};
        dc.DrawLine(axis,new Point(audit.GeometryBounds.Left-14,cy),new Point(audit.GeometryBounds.Right+14,cy));
        if(!Lateral)dc.DrawLine(axis,new Point(cx,audit.GeometryBounds.Top-14),new Point(cx,audit.GeometryBounds.Bottom+14));
        if(Exterior){DrawLines(projection.Visible,Visible,Map);foreach(var line in projection.Visible)for(int i=1;i<line.Length;i++)obstacles.Add((Map(line[i-1]),Map(line[i])));return;}
        if(Cut){FullSection(projection,Map);return;}
        if(view=="side"){HalfSection(projection,Map);return;}
        // Axes and hidden edges first: a visible coincident edge always wins.
        var hidden=FrontHiddenContours.Filter(part,view,projection);
        DrawLines(hidden,Hidden,Map);DrawLines(projection.Visible,Visible,Map);
        PitchCircles();
    }
    /// <summary>Semicorte (ISO 128): arriba el corte por 0° rayado; abajo la vista sin ocultas.</summary>
    void HalfSection(CadProjection projection,Func<double[],Point> map)
    {
        dc.PushClip(new RectangleGeometry(new Rect(-10000,cy,20000,20000)));DrawLines(projection.Visible,Visible,map);dc.Pop();
        foreach(var line in projection.Visible)for(int i=1;i<line.Length;i++){Point a=map(line[i-1]),b=map(line[i]);if(a.Y>=cy-.5&&b.Y>=cy-.5)obstacles.Add((a,b));}
        section=new SectionProfile(part,(x,r)=>new Point(startX+x*scale,cy-r*scale),scale);sections.Add(section);
        DrawSection(section);
    }
    /// <summary>Corte completo: semiplano de 0° arriba y de 180° abajo, ambos rayados.</summary>
    void FullSection(CadProjection projection,Func<double[],Point> map)
    {
        foreach(double plane in new[]{0.0,180})
        {
            double sign=plane==0?-1:1;
            var sp=new SectionProfile(part,(x,r)=>new Point(startX+x*scale,cy+sign*r*scale),scale,plane);sections.Add(sp);if(plane==0)section=sp;
            DrawSection(sp);
        }
    }
    void DrawSection(SectionProfile section)
    {
        var bounds=section.Material.Bounds;
        if(!section.Hatched.IsEmpty())
        {
            dc.PushClip(section.Hatched);
            for(double d=bounds.Left-bounds.Height;d<bounds.Right;d+=7)dc.DrawLine(Hatch,new Point(d,bounds.Bottom),new Point(d+bounds.Height,bounds.Top));
            dc.Pop();
        }
        foreach(var l in section.ThinLines)dc.DrawLine(Thin,l.A,l.B);
        dc.DrawGeometry(null,Visible,section.Material);
        var outline=section.Material.GetFlattenedPathGeometry(.05,ToleranceType.Absolute);
        foreach(var fig in outline.Figures){var prev=fig.StartPoint;foreach(var seg in fig.Segments){var pts=seg is PolyLineSegment pl?pl.Points.ToList():seg is LineSegment ls?[ls.Point]:[];foreach(var p in pts){obstacles.Add((prev,p));prev=p;}}if(fig.IsClosed)obstacles.Add((prev,fig.StartPoint));}
        foreach(var l in section.ThinLines)obstacles.Add(l);
    }
    /// <summary>Circunferencia primitiva en trazo y punto (representación normalizada de ruedas).</summary>
    void PitchCircles()
    {
        var pen=new Pen(new SolidColorBrush(Color.FromRgb(120,120,120)),.65){DashStyle=new DashStyle(new[]{12.0,3.0,2.0,3.0},0)};
        foreach(var e in part.Elements.Where(e=>e.Type=="crown"&&PrintAnnotationPlan.FaceVisible(part,e,view)))
        {double r=DrawingMetrics.Pitch(e)/2*scale;dc.DrawEllipse(null,pen,new Point(cx,cy),r,r);}
    }
    void DrawLines(double[][][] lines,Pen pen,Func<double[],Point> map)
    {
        foreach(var line in lines)
        {
            if(line.Length<2)continue;var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(map(line[0]),false,false);foreach(var p in line.Skip(1))c.LineTo(map(p),true,false);}g.Freeze();dc.DrawGeometry(null,pen,g);
        }
    }
    void Front(CadProjection projection)
    {
        var p=projection.Visible.SelectMany(l=>l).ToArray();double r=Math.Max(p.Max(n=>Math.Abs(n[0])),p.Max(n=>Math.Abs(n[1])));
        double leftWidth=Math.Min(190,width*.27),rightWidth=Math.Min(208,width*.3);
        scale=Math.Min((width-leftWidth-rightWidth-38)/(2*r),(height-90)/(2*r));
        cx=leftWidth+(width-leftWidth-rightWidth)/2;cy=height/2+3;
        Geometry(projection);
        foreach(var d in plan.Diameters.Where(d=>d.View==view&&!d.Recess))
        {
            int repeats=part.Elements.Count(e=>!e.FlatEnabled&&(e.Type=="crown"?DrawingMetrics.Outer(e):e.Diameter)==d.Value&&(e.Section=="square")==d.Text.StartsWith("□"));
            string text=d.Text+(!d.Interior&&repeats>1?$" (×{repeats})":"");
            bool biggest=!d.Interior&&Math.Abs(d.Value-2*r)<.05;
            if(biggest){Horizontal(cx-d.Value*scale/2,cx+d.Value*scale/2,cy-r*scale-19,text,false,"diameter");continue;}
            if(d.Interior&&d.Value==FaceBore()){Horizontal(cx-d.Value*scale/2,cx+d.Value*scale/2,cy+r*scale+10,text,true,"diameter");continue;}
            var target=DiameterTarget(projection,d.Value/2);
            callouts.Add((target,text,d.Interior||view=="right"));
        }
        foreach(var f in plan.Features.Where(f=>f.View==view))
            callouts.Add((Project(f.Axial,f.Radius,f.Angle),f.Description,Math.Sin(f.Angle*Math.PI/180)*(view=="right"?-1:1)<0));
        if((part.DocumentType=="shaft"?part.ShaftInternalKeyway:part.Keyway)&&FaceBore()>0&&plan.Diameters.Any(d=>d.Interior&&!d.Recess&&d.View==view))
            KeywayDimensions();
        Callouts(32,height-30);
    }
    double FaceBore()
    {
        var e=view=="right"?part.Elements.Last():part.Elements.First();
        return part.DocumentType=="shaft"?MachiningGeometry.ShaftBoreDiameter(part,e):part.Bore;
    }
    Point DiameterTarget(CadProjection projection,double radius)
    {
        var candidates=projection.Visible.SelectMany(l=>l).Where(p=>Math.Abs(Math.Sqrt(p[0]*p[0]+p[1]*p[1])-radius)<.05).ToList();
        if(candidates.Count==0)return Project(0,radius,45);
        var chosen=candidates.MinBy(p=>Math.Abs(Math.Atan2(p[0],-p[1])-Math.PI/4))!;
        return new Point(cx+chosen[0]*scale,cy+chosen[1]*scale);
    }
    void Side(CadProjection projection)
    {
        double total=MachiningGeometry.TotalLength(part);var pts=projection.Visible.SelectMany(l=>l).ToArray();
        double topWorld=pts.Min(p=>p[1]),bottomWorld=pts.Max(p=>p[1]),worldHeight=bottomWorld-topWorld;
        int[] lengths=[],positions=[],rowLanes=[];double top=0,bottom=0;
        // Las filas de una corona múltiple se acotan en el corte, donde se ven los huecos.
        var rowDims=Exterior?[]:RowDimensions(part).Where((_,i)=>Selected("r"+i)).ToList();int rowCount=0;
        // Reparto: exterior = longitudes y lo exterior; corte = lo interior; "side" (detalle) = todo.
        bool InCut(PrintPosition p)=>p.Source is "screw" or "radial-hole" or "recess"||(p.Source=="groove"&&p.Reference.Split('/').Any(r=>r.StartsWith("G")&&int.TryParse(r[1..],out int n)&&n<=part.Grooves.Count&&part.Grooves[n-1].Target=="Interior"));
        var shownPositions=plan.Positions.Where(p=>!Lateral||view=="side"||(Cut?InCut(p):!InCut(p))).ToList();
        // Con una sola corona la etiqueta C1 sobra (la tabla la identifica) y se gana altura.
        bool showLengths=!Cut,showCrowns=!Cut&&(view=="side"||CrownLegend.Items(part).Count>1);
        scale=Math.Min(Math.Min((width-320)/total,(height-132)/worldHeight),ScaleLimit??double.MaxValue);
        for(int iteration=0;iteration<16;iteration++)
        {
            startX=(width-total*scale)/2;double at=startX;
            var intervals=new List<LabelInterval>();var indices=new List<int>();for(int i=0;i<part.Elements.Count;i++){var e=part.Elements[i];double end=at+e.AxialLength*scale,half=Text($"{e.AxialLength:0.#########}").Width/2+1;if(showLengths&&Selected("l"+i)){indices.Add(i);intervals.Add(new LabelInterval((at+end)/2-half,(at+end)/2+half));}at=end;}
            var lanes=TextLanePlanner.Assign(intervals,3);lengths=Enumerable.Repeat(-1,part.Elements.Count).ToArray();for(int i=0;i<indices.Count;i++)lengths[indices[i]]=lanes[i];
            var pos=shownPositions.Select(p=>{double a=startX+p.From*scale,b=startX+p.To*scale,half=Text(PositionText(p)).Width/2+7;return new LabelInterval(Math.Min(a,(a+b)/2-half),Math.Max(b,(a+b)/2+half));}).ToList();
            positions=TextLanePlanner.Assign(pos,8);
            rowLanes=TextLanePlanner.Assign(rowDims.Select(d=>{double a=startX+d.From*scale,b=startX+d.To*scale,half=Text(d.Text).Width/2+1;return new LabelInterval(Math.Min(a-14,(a+b)/2-half),Math.Max(b+14,(a+b)/2+half));}).ToList(),3);rowCount=TextLanePlanner.RowCount(rowLanes);
            top=(showLengths?17+Lane*(Math.Max(1,TextLanePlanner.RowCount(lengths))+1)+9:rowCount>0?26:30)+Lane*rowCount;
            bottom=height-18-Lane*TextLanePlanner.RowCount(positions)-(showCrowns&&CrownLegend.Items(part).Count>0?24:0)-12;
            double next=Math.Min(Math.Min((width-320)/total,(bottom-top)/worldHeight),ScaleLimit??double.MaxValue);
            if(bottom-top<85)throw new PdfLayoutException($"Esta pieza necesita más espacio de acotación que el disponible en una hoja A4 (alto {height:0}, bandas {top:0}/{bottom:0}). No se reducen las letras ni se omiten medidas.");
            if(Math.Abs(next-scale)<.001)break;scale=next;
        }
        cy=(top+bottom)/2-(topWorld+bottomWorld)*scale/2;Geometry(projection);
        var crowns=CrownLegend.Items(part).Where((c,i)=>showCrowns&&Selected("c"+i)).ToList();
        var centers=TextLanePlanner.SpreadCenters(crowns.Select(c=>startX+c.Center*scale).ToArray(),crowns.Select(c=>Text(c.Code,15).Width+6).ToArray(),Math.Max(8,startX-40),Math.Min(width-8,startX+total*scale+40),10);
        for(int i=0;i<crowns.Count;i++)
        {
            double px=startX+crowns[i].Center*scale;
            AnnotationLine(new Point(px,audit.GeometryBounds.Bottom+2),new Point(centers[i],bottom+1),"corona");
            CenterLabel(crowns[i].Code,centers[i],bottom+3,"crown",15);
        }
        for(int i=0;i<rowDims.Count;i++)
        {
            double a=startX+rowDims[i].From*scale,b=startX+rowDims[i].To*scale,y=top-12-Lane*rowLanes[i];
            Witness(a,audit.GeometryBounds.Top-5,y-4);Witness(b,audit.GeometryBounds.Top-5,y-4);Horizontal(a,b,y,rowDims[i].Text,false,"length");
        }
        double x=startX;
        for(int i=0;i<part.Elements.Count;i++)
        {
            var e=part.Elements[i];double end=x+e.AxialLength*scale,y=top-12-Lane*(rowCount+lengths[i]);
            if(lengths[i]>=0){Witness(x,audit.GeometryBounds.Top-5,y-4);Witness(end,audit.GeometryBounds.Top-5,y-4);
            Horizontal(x,end,y,$"{e.AxialLength:0.#########}",false,"length");}x=end;
        }
        for(int i=0;i<shownPositions.Count;i++)
        {
            var p=shownPositions[i];double a=startX+p.From*scale,b=startX+p.To*scale,y=bottom+(crowns.Count>0?44:20)+Lane*positions[i];
            Witness(a,audit.GeometryBounds.Bottom+5,y+4);Witness(b,audit.GeometryBounds.Bottom+5,y+4);
            Horizontal(a,b,y,PositionText(p),true,"position");
        }
        // Total como cota auxiliar (entre paréntesis), por fuera de la cadena: no hay cadena cerrada.
        if(showLengths)
        {
            double totalY=top-12-Lane*(rowCount+Math.Max(1,TextLanePlanner.RowCount(lengths)));
            Witness(startX,audit.GeometryBounds.Top-5,totalY-4);Witness(startX+total*scale,audit.GeometryBounds.Top-5,totalY-4);
            Horizontal(startX,startX+total*scale,totalY,$"({total:0.#########})",false,"total");
        }
        bool InteriorFeature(PrintFeature f)=>f.Kind is "screw" or "hole" or "recess"||(f.Kind=="groove"&&f.Model is RetainingGroove g&&g.Target=="Interior");
        foreach(var f in plan.Features.Where(f=>f.View=="side"&&(view=="side"||(Cut?InteriorFeature(f):!InteriorFeature(f)))))
            callouts.Add((Project(f.Axial,f.Radius,f.Angle),f.Description,f.Axial<total/2));
        SideDiameters(total);
        foreach(var edge in part.Edges.Where((e,i)=>Selected("e"+i)&&(view=="side"||(Cut?e.Target=="Interior":e.Target!="Interior"))))
        {
            var e=MachiningGeometry.Element(part,edge.ElementId)!;double local=edge.Side=="Derecha"?e.AxialLength-edge.Size/2:edge.Size/2;
            double axial=MachiningGeometry.GlobalAxial(part,e.Id,local),radius=edge.Target=="Interior"?SectionProfile.InnerTop(part,axial):FinishingGeometry.ExteriorAt(part,e,local,e.Diameter/2);
            callouts.Add((Project(axial,radius,0),FinishingGeometry.Label(edge),axial<total/2));
        }
        foreach(var e in part.Elements.Where((e,i)=>!Cut&&(e.FlatEnabled||e.ExternalThread)&&Selected("s"+i)))
        {
            double at=MachiningGeometry.ElementStart(part,e.Id)+e.AxialLength/2;
            string text=string.Join("\n",new[]{e.ExternalThread?ShaftSurfaceGeometry.ThreadLabel(e):null,e.FlatEnabled?$"Planificado Ø{e.Diameter:0.#########} → {e.FlatRemaining:0.#########} · {e.FlatAngle:0.#########}°":null}.Where(t=>t is not null));
            callouts.Add((Project(at,MachiningGeometry.OuterRadius(e,0),0),text,at<total/2));
            if(e.ExternalThread)ThreadMarks(e);
        }
        Callouts(top+2,bottom-2);
    }
    string PositionText(PrintPosition p)=>$"{p.Reference} · {p.Text}";
    /// <summary>Texto girado 90° (se lee desde la derecha), con su caja real para la auditoría.</summary>
    void VLabel(string text,double x,double yCenter,bool leftOfLine,string role)
    {
        var ft=Text(text);double w=ft.Height,h=ft.Width;double bx=leftOfLine?x-4-w:x+4,by=yCenter-h/2;
        audit.Texts.Add(new PrintTextBox(role,text,new Rect(bx,by,w,h)));
        dc.PushTransform(new RotateTransform(-90,bx,by+h));dc.DrawText(ft,new Point(bx,by+h));dc.Pop();
    }
    void Vertical(double x,double a,double b,string text,bool leftOfLine,string role,double? textY=null)
    {
        AnnotationLine(new Point(x,a),new Point(x,b),"cota");Arrow(new Point(x,a),new Vector(0,1));Arrow(new Point(x,b),new Vector(0,-1));
        VLabel(text,x,textY??(a+b)/2,leftOfLine,role);
    }
    /// <summary>Diámetros de revolución en la vista longitudinal: dentro del escalón si cabe,
    /// fuera con líneas auxiliares si es estrecho, y como llamada solo si no hay sitio.</summary>
    void SideDiameters(double total)
    {
        var features=part.SetScrews.Select(sc=>MachiningGeometry.GlobalAxial(part,sc.ElementId,sc.LocalAxial))
            .Concat(part.ExtraHoles.Where(MachiningGeometry.IsRadial).Select(h=>MachiningGeometry.GlobalAxial(part,h.ElementId,h.LocalAxial))).Select(a=>startX+a*scale).ToList();
        double textH=Text("Ø0").Height;
        bool Near(double x)=>features.Any(fx=>Math.Abs(fx-x)<=10);
        bool LineFree(double x,double a,double b)=>!audit.Texts.Any(t=>{var r=t.Bounds;r.Inflate(2,2);return Intersects(new Point(x,a),new Point(x,b),r);});
        if(Cut){SectionBores();return;}
        var bores=Exterior?new List<PrintDiameter>():plan.Diameters.Where(d=>d.View=="side"&&d.Interior&&!d.Recess).ToList();
        var outers=plan.Diameters.Where(d=>d.View=="side"&&!d.Interior).ToList();
        (double X0,double X1,double S,double YT,double YB,double Bottom) Geo(PrintDiameter d)
        {
            var e=d.Element;double s=MachiningGeometry.ElementStart(part,e.Id),x0=startX+s*scale,x1=startX+(s+e.AxialLength)*scale;
            double r=e.Type=="crown"?d.Value/2:MachiningGeometry.OuterRadius(e,0),rb=e.Type=="crown"?d.Value/2:MachiningGeometry.OuterRadius(e,180);
            return(x0,x1,s,cy-r*scale,cy+rb*scale,cy+rb*scale);
        }
        var pendingBores=new List<PrintDiameter>();var pendingOuters=new List<PrintDiameter>();
        // 1) Media cota del agujero dentro del hueco (una flecha, la línea pasa el eje).
        foreach(var d in bores)
        {
            var g=Geo(d);double w=g.X1-g.X0;var ft=Text(d.Text);double yIn=cy-d.Value/2*scale;bool done=false;
            foreach(double fr in new[]{.3,.2,.45,.7,.85})
            {
                double c=g.X0+w*fr;if(c-4-ft.Height<g.X0+2)continue;
                if(Collides(new Rect(c-4-ft.Height,cy+8,ft.Height,ft.Width))||!LineFree(c,yIn,cy+ft.Width+14))continue;
                AnnotationLine(new Point(c,yIn),new Point(c,cy+ft.Width+14),"cota");Arrow(new Point(c,yIn),new Vector(0,1));
                VLabel(d.Text,c,cy+8+ft.Width/2,true,"inside");done=true;break;
            }
            if(!done)pendingBores.Add(d);
        }
        // 2) Diámetro exterior dentro del escalón, texto en la mitad en vista.
        foreach(var d in outers)
        {
            var e=d.Element;var g=Geo(d);double w=g.X1-g.X0,textY=cy+(g.YB-cy)/2;var shape=Text(d.Text);bool done=false;
            if(e.Type!="crown"&&!e.ExternalThread&&w>=textH+26)
                foreach(double fr in new[]{.62,.75,.5,.85,.38,.25})
                {
                    double x=g.X0+w*fr;if(x+4+textH>g.X1-3||Near(x))continue;
                    if(Collides(new Rect(x+4,textY-shape.Width/2,shape.Height,shape.Width))||!LineFree(x,g.YT,g.YB))continue;
                    Vertical(x,g.YT,g.YB,d.Text,false,"inside",textY);done=true;break;
                }
            if(!done)pendingOuters.Add(d);
        }
        // 3) Pieza delgada: la línea atraviesa el contorno y el valor queda justo debajo.
        foreach(var d in pendingBores.ToList())
        {
            var g=Geo(d);double w=g.X1-g.X0;var ft=Text(d.Text);double yIn=cy-d.Value/2*scale;
            foreach(double fr in new[]{.3,.45,.2,.7})
            {
                double c=g.X0+w*fr;var box=new Rect(c-4-ft.Height,g.Bottom+6,ft.Height,ft.Width);if(Near(c)||Collides(box)||!LineFree(c,yIn,g.Bottom+ft.Width+12))continue;
                AnnotationLine(new Point(c,yIn),new Point(c,g.Bottom+ft.Width+12),"cota");Arrow(new Point(c,yIn),new Vector(0,1));
                VLabel(d.Text,c,g.Bottom+6+ft.Width/2,true,"inside");pendingBores.Remove(d);break;
            }
        }
        foreach(var d in pendingOuters.ToList())
        {
            var e=d.Element;if(e.Type=="crown")continue;var g=Geo(d);double w=g.X1-g.X0;var shape=Text(d.Text);
            foreach(double fr in new[]{.62,.75,.5,.38,.85,.25})
            {
                double x=g.X0+w*fr;if(Near(x))continue;
                var box=new Rect(x+4,g.YB+6,shape.Height,shape.Width);if(Collides(box)||!LineFree(x,g.YT,g.YB+shape.Width+12))continue;
                AnnotationLine(new Point(x,g.YT),new Point(x,g.YB+shape.Width+12),"cota");Arrow(new Point(x,g.YT),new Vector(0,1));Arrow(new Point(x,g.YB),new Vector(0,-1));
                VLabel(d.Text,x,g.YB+6+shape.Width/2,false,"inside");pendingOuters.Remove(d);break;
            }
        }
        // 4) Fuera con líneas auxiliares (pequeñas cerca, grandes lejos), solo si no cruzan textos.
        int laneL=0,laneR=0;
        double Rad(AxialElement n)=>n.Type=="crown"?DrawingMetrics.Outer(n)/2:n.Diameter/2;
        foreach(var d in pendingOuters.OrderBy(d=>d.Value).ToList())
        {
            var e=d.Element;var g=Geo(d);int index=part.Elements.IndexOf(e);double r=(cy-g.YT)/scale;
            bool rightFree=part.Elements.Skip(index+1).All(n=>Rad(n)<r-.01),leftFree=part.Elements.Take(index).All(n=>Rad(n)<r-.01);
            foreach(bool right in new[]{rightFree&&(!leftFree||g.S+e.AxialLength/2>=total/2),!(rightFree&&(!leftFree||g.S+e.AxialLength/2>=total/2))})
            {
                if(right?!rightFree:!leftFree)continue;
                double x=right?audit.GeometryBounds.Right+20+laneR*(textH+14):audit.GeometryBounds.Left-20-laneL*(textH+14);
                double from=right?g.X1+3:g.X0-3,to=x+(right?3:-3);
                var a1=new Point(from,g.YT);var a2=new Point(to,g.YT);var b1=new Point(from,g.YB);var b2=new Point(to,g.YB);
                if(audit.Texts.Any(t=>{var r=t.Bounds;r.Inflate(3,3);return Intersects(a1,a2,r)||Intersects(b1,b2,r);})||!LineFree(x,g.YT-8,g.YB+8))continue;
                var tf=Text(d.Text);if(right?x+4+tf.Height>width-4:x-4-tf.Height<4)continue;
                AnnotationLine(a1,a2,"auxiliar");AnnotationLine(b1,b2,"auxiliar");
                Vertical(x,g.YT,g.YB,d.Text,!right,"diameter",cy+(g.YB-cy)/2);
                if(right){laneR++;rightReserve=Math.Max(rightReserve,20+laneR*(textH+14));}else{laneL++;leftReserve=Math.Max(leftReserve,20+laneL*(textH+14));}
                pendingOuters.Remove(d);break;
            }
        }
        // 5) Último recurso: llamada con línea de referencia.
        foreach(var d in pendingOuters){var g=Geo(d);callouts.Add((Project(g.S+d.Element.AxialLength/2,(cy-g.YT)/scale,0),d.Text,g.S+d.Element.AxialLength/2<total/2));}
        foreach(var d in pendingBores){var g=Geo(d);callouts.Add((Project(g.S+d.Element.AxialLength/2,d.Value/2,0),d.Text+" (agujero)",true));}
    }
    /// <summary>Corte completo: cada agujero de pared a pared. Con chavetero interior la cota va
    /// del fondo del chavetero al lado opuesto (d + t2); sin él, el Ø del agujero.</summary>
    void SectionBores()
    {
        bool keyed=part.DocumentType=="shaft"?part.ShaftInternalKeyway:part.Keyway;
        var done=new HashSet<string>();
        foreach(var e in part.Elements.OrderByDescending(n=>n.AxialLength))
        {
            double bore=part.DocumentType=="shaft"?MachiningGeometry.ShaftBoreDiameter(part,e):part.Bore;if(bore<=0)continue;
            double kd=keyed&&part.KeyDepth>0?part.KeyDepth:0;string text=kd>0?$"{bore+kd:0.#########}":$"Ø{bore:0.#########}";
            if(!done.Add(text))continue;
            double s=MachiningGeometry.ElementStart(part,e.Id),x0=startX+s*scale,w=e.AxialLength*scale;
            double yTop=cy-(bore/2+kd)*scale,yBot=cy+bore/2*scale,outerBottom=cy+MachiningGeometry.OuterRadius(e,180)*scale;
            var ft=Text(text);bool placed=false;
            foreach(double fr in new[]{.5,.35,.65,.2,.8})
            {
                double x=x0+w*fr;if(x+4+ft.Height>x0+w-2)continue;
                double ty=cy+(yBot-cy)/2;var box=new Rect(x+4,ty-ft.Width/2,ft.Height,ft.Width);
                if(yBot-cy<ft.Width+6||Collides(box))continue;
                Vertical(x,yTop,yBot,text,false,"inside",ty);placed=true;break;
            }
            if(!placed)
                foreach(double fr in new[]{.5,.35,.65,.2,.8})
                {
                    double x=x0+w*fr;var box=new Rect(x+4,outerBottom+6,ft.Height,ft.Width);if(Collides(box))continue;
                    AnnotationLine(new Point(x,yTop),new Point(x,outerBottom+ft.Width+12),"cota");Arrow(new Point(x,yTop),new Vector(0,1));Arrow(new Point(x,yBot),new Vector(0,-1));
                    VLabel(text,x,outerBottom+6+ft.Width/2,false,"inside");placed=true;break;
                }
            if(!placed)callouts.Add((Project(s+e.AxialLength/2,bore/2,180),(kd>0?"d+t2 ":"")+text,s+e.AxialLength/2<MachiningGeometry.TotalLength(part)/2));
        }
    }
    /// <summary>¿Una caja de texto pisaría aristas, rayado u otros textos ya colocados?</summary>
    bool Collides(Rect box)
    {
        var b=box;b.Inflate(2,2);
        if(!new Rect(0,0,width,height).Contains(b))return true;
        if(obstacles.Any(o=>Intersects(o.A,o.B,b)))return true;
        if(sections.Any(sc=>sc.Hatched.FillContainsWithDetail(new RectangleGeometry(b))!=IntersectionDetail.Empty))return true;
        if(audit.Texts.Any(t=>t.Bounds.IntersectsWith(b)))return true;
        return audit.Lines.Any(l=>Intersects(l.Start,l.End,b));
    }
    /// <summary>Chavetero del cubo en su frontal: ancho b y la medida d + t2 desde el fondo del
    /// chavetero hasta el lado opuesto del agujero, que es lo que se mide en taller.</summary>
    void KeywayDimensions()
    {
        double sign=view=="right"?-1:1,bore=FaceBore()/2,b=part.KeyWidth/2*scale,top=cy-(bore+part.KeyDepth)*scale,bottom=cy+bore*scale;
        double xa=cx-b,xb=cx+b,yLine=audit.GeometryBounds.Top-14;
        Witness(xa,top-3,yLine-4);Witness(xb,top-3,yLine-4);
        Horizontal(xa,xb,yLine,$"{part.KeyWidth:0.#########}",false,"keyway");
        if(KeyDepthInSection)return;
        // d + t2 en el lado con menos llamadas; las de ese lado pasan al otro para que
        // ninguna línea de referencia cruce la cota.
        bool right=callouts.Count(c=>!c.Left)<=callouts.Count(c=>c.Left);
        for(int i=0;i<callouts.Count;i++)if(callouts[i].Left==!right)callouts[i]=(callouts[i].Target,callouts[i].Text,right);blockedSideLeft=!right;
        double x=right?audit.GeometryBounds.Right+22:audit.GeometryBounds.Left-22,edgeX=right?xb+3:xa-3;
        AnnotationLine(new Point(edgeX,top),new Point(x+(right?3:-3),top),"auxiliar");AnnotationLine(new Point(cx,bottom),new Point(x+(right?3:-3),bottom),"auxiliar");
        Vertical(x,top,bottom,$"{FaceBore()+part.KeyDepth:0.#########}",!right,"keyway");
        if(right)rightReserve=Math.Max(rightReserve,22+Text("00").Height+10);else leftReserve=Math.Max(leftReserve,22+Text("00").Height+10);
    }
    void ThreadMarks(AxialElement e)
    {
        double a=MachiningGeometry.ElementStart(part,e.Id),b=a+e.AxialLength,step=Math.Max(e.ThreadPitch,(b-a)/16);
        var pen=new Pen(Brushes.Black,.7);
        // Solo en la mitad en vista: la mitad superior está en corte.
        for(double x=a+step/2;x<b;x+=step){var p=Project(x,Exterior?e.Diameter/2:0,0);var q=Project(x,e.Diameter/2,180);dc.DrawLine(pen,p,new Point(q.X+(e.ThreadLeftHand?-2:2),q.Y));}
    }
    void Witness(double x,double a,double b)
    {
        witnesses.Add((x,a,b));
    }
    void FlushWitnesses()
    {
        foreach(var witness in witnesses)DrawWitness(witness.X,witness.A,witness.B);
    }
    void DrawWitness(double x,double a,double b)
    {
        double low=Math.Min(a,b),high=Math.Max(a,b),from=low;
        // A feature-reference band may interrupt a witness, never obscure its text.
        foreach(var box in audit.Texts.Where(t=>x>=t.Bounds.Left-2&&x<=t.Bounds.Right+2).Select(t=>t.Bounds).OrderBy(r=>r.Top))
        {
            if(box.Bottom+2<=from||box.Top-2>=high)continue;
            if(box.Top-2>from)AnnotationLine(new Point(x,from),new Point(x,box.Top-2),"auxiliar");
            from=Math.Max(from,box.Bottom+2);
        }
        if(from<high)AnnotationLine(new Point(x,from),new Point(x,high),"auxiliar");
    }
    void Horizontal(double a,double b,double y,string text,bool below,string role)
    {
        var ft=Text(text);double mid=(a+b)/2;bool narrow=b-a<ft.Width+22;
        if(!narrow)
        {
            AnnotationLine(new Point(a,y),new Point(b,y),"cota");Arrow(new Point(a,y),new Vector(1,0));Arrow(new Point(b,y),new Vector(-1,0));
            CenterLabel(text,mid,below?y+5:y-ft.Height-5,role);return;
        }
        // Short segments: arrowheads outside; value above/below its true midpoint.
        // Lane planning reserves the entire measured text interval, not only endpoints.
        AnnotationLine(new Point(a-12,y),new Point(b+12,y),"cota");
        Arrow(new Point(a,y),new Vector(-1,0));Arrow(new Point(b,y),new Vector(1,0));
        CenterLabel(text,mid,below?y+5:y-ft.Height-5,role);
    }
    void Arrow(Point tip,Vector direction)
    {
        if(direction.Length<.01)return;direction.Normalize();var n=new Vector(-direction.Y,direction.X);
        Point a=tip+direction*7+n*2.2,b=tip+direction*7-n*2.2;
        audit.Lines.Add(new PrintAnnotationLine("flecha",tip,a));audit.Lines.Add(new PrintAnnotationLine("flecha",a,b));audit.Lines.Add(new PrintAnnotationLine("flecha",b,tip));
        var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(tip,true,true);c.LineTo(a,true,false);c.LineTo(b,true,false);}dc.DrawGeometry(Blue,null,g);
    }
    void Callouts(double top,double bottom)
    {
        // En la lateral, cada llamada sale hacia el lado donde cruza menos cotas.
        if(Lateral)
        {
            var verticals=audit.Lines.Where(l=>l.Role=="cota"&&Math.Abs(l.Start.X-l.End.X)<.5).ToList();
            int Cross(Point t,bool left)=>verticals.Count(l=>(left?l.Start.X<t.X:l.Start.X>t.X)&&t.Y>=Math.Min(l.Start.Y,l.End.Y)-30&&t.Y<=Math.Max(l.Start.Y,l.End.Y)+30);
            for(int i=0;i<callouts.Count;i++){var c=callouts[i];int l=Cross(c.Target,true),r=Cross(c.Target,false);if(l!=r)callouts[i]=(c.Target,c.Text,l<r);}
        }
        double Room(bool left)=>left?audit.GeometryBounds.Left-leftReserve-30:width-audit.GeometryBounds.Right-rightReserve-30;
        double Required(bool left,IEnumerable<(Point Target,string Text,bool Left)> source)
        {
            var items=source.Where(c=>c.Left==left).ToList();
            return items.Sum(c=>{var t=Text(c.Text);t.MaxTextWidth=Room(left);return t.Height;})+Math.Max(0,items.Count-1)*9;
        }
        // Prefer the nearest gutter, but share its load when axial features all
        // project onto the centreline. Never shrink text or discard a feature.
        for(int pass=0;pass<callouts.Count;pass++)
        {
            double l=Required(true,callouts),r=Required(false,callouts),capacity=bottom-top;
            if(Math.Max(l,r)<=capacity)break;
            bool overloaded=l>r;int best=-1;double bestOverflow=Math.Max(l,r)-capacity;
            if(blockedSideLeft is bool blocked&&overloaded!=blocked)break;
            foreach(int i in Enumerable.Range(0,callouts.Count).Where(i=>callouts[i].Left==overloaded).OrderBy(i=>Math.Abs(callouts[i].Target.X-audit.GeometryBounds.Left-audit.GeometryBounds.Width/2)))
            {
                var trial=callouts.ToList();var item=trial[i];trial[i]=(item.Target,item.Text,!item.Left);
                double overflow=Math.Max(Required(true,trial),Required(false,trial))-capacity;
                if(overflow<bestOverflow-.01){best=i;bestOverflow=overflow;}
            }
            if(best<0)break;
            var chosen=callouts[best];callouts[best]=(chosen.Target,chosen.Text,!chosen.Left);
        }
        foreach(bool left in new[]{true,false})
        {
            var items=callouts.Where(c=>c.Left==left).OrderBy(c=>c.Target.Y).ThenBy(c=>c.Target.X).ToList();if(items.Count==0)continue;
            double edge=left?audit.GeometryBounds.Left-leftReserve:audit.GeometryBounds.Right+rightReserve;
            double anchor=left?edge-22:edge+22,room=left?anchor-8:width-anchor-8;
            var shapes=items.Select(c=>{var t=Text(c.Text);t.MaxTextWidth=room;return t;}).ToArray();
            double required=shapes.Sum(t=>t.Height)+9*(items.Count-1);
            if(required>bottom-top)throw new PdfLayoutException("Las llamadas no caben legiblemente en esta vista. La hoja no se exporta con anotaciones cortadas.");
            var ys=new double[items.Count];
            for(int i=0;i<ys.Length;i++)ys[i]=Math.Max(i==0?top:ys[i-1]+shapes[i-1].Height+9,items[i].Target.Y-shapes[i].Height/2-(Lateral?18:0));
            if(ys[^1]+shapes[^1].Height>bottom){ys[^1]=bottom-shapes[^1].Height;for(int i=ys.Length-2;i>=0;i--)ys[i]=Math.Min(ys[i],ys[i+1]-9-shapes[i].Height);}
            for(int i=0;i<items.Count;i++)
            {
                var item=items[i];var t=shapes[i];double textX=left?anchor-t.Width:anchor+5,y=ys[i],leaderY=y+t.Height/2;
                var box=new Rect(textX,y,t.Width,t.Height);audit.Texts.Add(new PrintTextBox("callout",item.Text,box));dc.DrawText(t,new Point(textX,y));
                // Leaders occupy only the central geometry corridor and their own
                // callout gutter, never a dimension band or another label's box.
                double elbowX=left?edge-10:edge+10;
                Point elbow=new(elbowX,leaderY),end=new(left?anchor+4:anchor,leaderY);
                AnnotationLine(item.Target,elbow,"llamada");AnnotationLine(elbow,end,"llamada");Arrow(item.Target,elbow-item.Target);
            }
        }
    }
}
