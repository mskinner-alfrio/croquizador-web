using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace CroquizadorWpf;

/// <summary>Lienzo del conjunto: malla, piñones a escala real entre ellos, marcas numeradas.
/// Arrastrar un piñón lo mueve; arrastrar una marca la recoloca; arrastrar el fondo desplaza la vista;
/// la rueda acerca o aleja sin cambiar la proporción entre piezas.</summary>
public sealed partial class AssemblyCanvas : FrameworkElement
{
    public SprocketAssembly? Document { get; private set; }
    public Func<AssemblyNode,Part?> Resolve { get; set; } = _=>null;
    public AssemblyNode? Selected { get; private set; }
    public event Action? SelectionChanged;
    public event Action? Edited;
    public event Action? ZoomChanged;
    /// <summary>Modo cadena: los clics sobre elementos se envían aquí en vez de seleccionar o arrastrar.</summary>
    public bool ChainMode { get; set; }
    public event Action<AssemblyNode,Point>? ChainNodeClicked;
    /// <summary>Paradas de la cadena que se está trazando (se dibujan como borrador).</summary>
    public List<ChainStop> ChainDraft { get; } = [];
    public AssemblyChain? HighlightChain { get; set; }
    /// <summary>Cadena que se está editando: se oculta y se dibuja en su lugar el borrador.</summary>
    public AssemblyChain? EditingChain { get; set; }
    AssemblyNode? meshedWith;
    /// <summary>Tamaño de marcas y letras: 1 en pantalla, mayor en la hoja impresa.</summary>
    double ui=1;bool printing;

    public static readonly Color[] ChainColors=[Color.FromRgb(43,58,72),Color.FromRgb(216,100,47),Color.FromRgb(29,158,117),Color.FromRgb(127,119,221),Color.FromRgb(186,117,23),Color.FromRgb(212,83,126)];
    static readonly Pen MeshPen=FrozenPen(Color.FromRgb(29,158,117),1.6,true);

    double zoom=1.6;           // píxeles por mm
    Vector pan=new(400,300);   // posición en pantalla del origen del croquis
    enum DragKind{None,Node,Mark,Pan,Photo}
    DragKind drag;Point dragStart;Point dragOrigin;bool moved;

    static readonly Brush Back=Frozen(new SolidColorBrush(Color.FromRgb(251,253,255)));
    static readonly Pen GridMinor=FrozenPen(Color.FromRgb(234,241,247),1),GridMajor=FrozenPen(Color.FromRgb(216,229,239),1);
    static readonly Brush GearFill=Frozen(new SolidColorBrush(Color.FromArgb(235,204,228,246)));
    static readonly Pen GearPen=FrozenPen(Color.FromRgb(22,136,212),1.6),InnerPen=FrozenPen(Color.FromRgb(22,136,212),1.1,true);
    static readonly Brush BossFill=Frozen(new SolidColorBrush(Color.FromRgb(233,242,249)));
    static readonly Pen BossPen=FrozenPen(Color.FromRgb(22,136,212),1.1);
    static readonly Brush IdlerFill=Frozen(new SolidColorBrush(Color.FromRgb(244,241,234)));
    static readonly Pen IdlerPen=FrozenPen(Color.FromRgb(138,135,127),1.6);
    static readonly Brush MissingFill=Frozen(new SolidColorBrush(Color.FromRgb(252,234,232)));
    static readonly Pen MissingPen=FrozenPen(Color.FromRgb(192,57,43),1.6,true);
    static readonly Pen HubPen=FrozenPen(Color.FromRgb(22,78,122),1.4),LeaderPen=FrozenPen(Color.FromRgb(22,78,122),1),SelectPen=FrozenPen(Color.FromRgb(22,136,212),2,true);
    static readonly Brush Ink=Frozen(new SolidColorBrush(Color.FromRgb(22,78,122))),Muted=Frozen(new SolidColorBrush(Color.FromRgb(106,132,152)));
    static readonly Typeface Face=new(new FontFamily("Segoe UI Variable Text, Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
    static T Frozen<T>(T f) where T:Freezable{f.Freeze();return f;}
    static Pen FrozenPen(Color c,double w,bool dashed=false){var p=new Pen(new SolidColorBrush(c),w);if(dashed)p.DashStyle=new DashStyle([4,3],0);p.Freeze();return p;}

    public AssemblyCanvas(){Focusable=true;ClipToBounds=true;AllowDrop=true;RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);}

    public double Zoom{get=>zoom;set=>SetZoom(value,new Point(ActualWidth/2,ActualHeight/2));}
    public const double MinZoom=0.25,MaxZoom=8;

    public void Load(SprocketAssembly a){Document=a;Selected=null;PhotoTool=PhotoTool.None;SelectionChanged?.Invoke();Dispatcher.BeginInvoke(FitAll,System.Windows.Threading.DispatcherPriority.Loaded);}
    public void Refresh()=>InvalidateVisual();
    public void Select(AssemblyNode? n){Selected=n;SelectionChanged?.Invoke();InvalidateVisual();}

    public Point ToWorld(Point screen)=>new((screen.X-pan.X)/zoom,(screen.Y-pan.Y)/zoom);
    Point ToScreen(double x,double y)=>new(x*zoom+pan.X,y*zoom+pan.Y);

    public double Radius(AssemblyNode n){var p=n.Kind=="part"?Resolve(n):null;return(p is null?(n.Kind=="part"?50:n.Diameter):AssemblyGeometry.Shape(p).Outer)/2;}

    public void FitAll()
    {
        if(Document is null||ActualWidth<10)return;
        bool photo=PhotoShown;if(Document.Nodes.Count==0&&!photo){zoom=1.6;pan=new(ActualWidth/2,ActualHeight/2);ZoomChanged?.Invoke();InvalidateVisual();return;}
        double x0=double.MaxValue,y0=double.MaxValue,x1=double.MinValue,y1=double.MinValue;
        foreach(var n in Document.Nodes){double r=Radius(n);x0=Math.Min(x0,Math.Min(n.X-r,n.X+n.MarkDx-12));y0=Math.Min(y0,Math.Min(n.Y-r,n.Y+n.MarkDy-12));x1=Math.Max(x1,Math.Max(n.X+r,n.X+n.MarkDx+12));y1=Math.Max(y1,Math.Max(n.Y+r,n.Y+n.MarkDy+12));}
        if(photo){var f=AssemblyPhotoGeometry.Visible(Photo!,PhotoAspect);x0=Math.Min(x0,f.Left);y0=Math.Min(y0,f.Top);x1=Math.Max(x1,f.Right);y1=Math.Max(y1,f.Bottom);}
        double w=Math.Max(x1-x0,40),h=Math.Max(y1-y0,40);
        zoom=Math.Clamp(Math.Min((ActualWidth-80)/w,(ActualHeight-80)/h),MinZoom,MaxZoom);
        pan=new(ActualWidth/2-(x0+w/2)*zoom,ActualHeight/2-(y0+h/2)*zoom);ZoomChanged?.Invoke();InvalidateVisual();
    }

    void SetZoom(double value,Point anchor)
    {
        value=Math.Clamp(value,MinZoom,MaxZoom);if(Math.Abs(value-zoom)<1e-9)return;
        var w=ToWorld(anchor);zoom=value;pan=new(anchor.X-w.X*zoom,anchor.Y-w.Y*zoom);ZoomChanged?.Invoke();InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size=RenderSize;dc.DrawRectangle(Back,null,new Rect(size));
        DrawGrid(dc,size);
        if(Document is null)return;
        DrawPhoto(dc);
        if(PhotoTool is PhotoTool.Crop or PhotoTool.Calibrate&&PhotoShown){DrawPhotoOverlay(dc);return;}  // sin piezas encima, para ver bien la foto
        SolveMotion();
        foreach(var n in Document.Nodes){DrawNode(dc,n);DrawTurn(dc,n);}
        if(meshedWith is not null&&Selected is not null&&drag==DragKind.Node)dc.DrawLine(MeshPen,ToScreen(Selected.X,Selected.Y),ToScreen(meshedWith.X,meshedWith.Y));
        foreach(var c in Document.Chains)if(!(ChainMode&&c==EditingChain))DrawChain(dc,c,ChainColors[c.ColorIndex%ChainColors.Length],c==HighlightChain);
        if(ChainMode)DrawDraft(dc);
        foreach(var n in Document.Nodes){DrawMark(dc,n);DrawTurnLabel(dc,n);}
        DrawPhotoOverlay(dc);
    }

    AssemblyNode? NodeById(string id)=>Document?.Nodes.FirstOrDefault(n=>n.Id==id);

    void DrawChain(DrawingContext dc,AssemblyChain chain,Color color,bool highlight)
    {
        var layout=AssemblyChainGeometry.Layout(chain,NodeById,Resolve);if(layout is null)return;
        double w=Math.Clamp(3.2*Math.Sqrt(zoom),2.2,7)*(highlight?1.4:1);
        var pen=new Pen(new SolidColorBrush(color),w){DashStyle=new DashStyle([1.3,0.55],0),DashCap=PenLineCap.Flat};pen.Freeze();
        var g=new StreamGeometry();
        using(var ctx=g.Open())
        {
            for(int i=0;i<layout.Arcs.Count;i++)
            {
                var arc=layout.Arcs[i];var line=layout.Lines[i];
                ctx.BeginFigure(ToScreen(arc.From.X,arc.From.Y),true,false);  // «rellena» aunque no lleve relleno: si no, WPF la descarta al pasarla a PDF
                if(arc.Sweep>1e-4)ctx.ArcTo(ToScreen(arc.To.X,arc.To.Y),new Size(arc.Radius*zoom,arc.Radius*zoom),0,arc.Sweep>Math.PI,arc.Clockwise?SweepDirection.Clockwise:SweepDirection.Counterclockwise,true,false);
                ctx.LineTo(ToScreen(line.B.X,line.B.Y),true,false);
            }
        }
        g.Freeze();dc.DrawGeometry(null,pen,g);DrawChainFlow(dc,chain,layout,color);
        if(printing)
        {
            // En papel, el nombre va sobre la propia cadena: se distingue aunque se imprima en blanco y negro.
            var longest=layout.Lines.OrderByDescending(l=>(l.B-l.A).Length).First();var at=ToScreen((longest.A.X+longest.B.X)/2,(longest.A.Y+longest.B.Y)/2);
            Text(dc,chain.Name,at,13,new SolidColorBrush(color),true);
        }
    }

    void DrawDraft(DrawingContext dc)
    {
        if(ChainDraft.Count==0)return;
        var color=EditingChain is not null?ChainColors[EditingChain.ColorIndex%ChainColors.Length]:ChainColors[(Document?.Chains.Count??0)%ChainColors.Length];
        if(ChainDraft.Count>=2)DrawChain(dc,new AssemblyChain{Stops=ChainDraft.ToList()},Color.FromArgb(150,color.R,color.G,color.B),false);
        var ring=new Pen(new SolidColorBrush(color),2.4);ring.Freeze();
        for(int i=0;i<ChainDraft.Count;i++)if(NodeById(ChainDraft[i].NodeId) is { } n)
        {
            var c=ToScreen(n.X,n.Y);double r=Radius(n)*zoom+5;dc.DrawEllipse(null,ring,c,r,r);
            var b=new Point(c.X+r*0.72,c.Y-r*0.72);dc.DrawEllipse(new SolidColorBrush(color),null,b,10,10);Text(dc,(i+1).ToString(CultureInfo.InvariantCulture),b,11,Brushes.White);
        }
    }

    void DrawGrid(DrawingContext dc,Size size)
    {
        double step=10;while(step*zoom<14)step*=5;  // malla de 10 mm, más gruesa cada 5 pasos
        var a=ToWorld(new Point(0,0));var b=ToWorld(new Point(size.Width,size.Height));
        for(double x=Math.Floor(a.X/step)*step;x<=b.X;x+=step){double sx=x*zoom+pan.X;bool major=Math.Abs(Math.Round(x/(step*5))*(step*5)-x)<1e-6;dc.DrawLine(major?GridMajor:GridMinor,new Point(sx,0),new Point(sx,size.Height));}
        for(double y=Math.Floor(a.Y/step)*step;y<=b.Y;y+=step){double sy=y*zoom+pan.Y;bool major=Math.Abs(Math.Round(y/(step*5))*(step*5)-y)<1e-6;dc.DrawLine(major?GridMajor:GridMinor,new Point(0,sy),new Point(size.Width,sy));}
    }

    void DrawNode(DrawingContext dc,AssemblyNode n)
    {
        // Sobre la foto, las piezas se dibujan translúcidas para poder casarlas con las de verdad.
        bool clear=PhotoShown;Brush gearFill=clear?GearFillClear:GearFill,idlerFill=clear?IdlerFillClear:IdlerFill,hubFill=clear?HubFillClear:Brushes.White,bossFill=clear?HubFillClear:BossFill;
        var c=ToScreen(n.X,n.Y);var part=n.Kind=="part"?Resolve(n):null;
        if(n.Kind=="part"&&part is null){double r=50*zoom;dc.DrawEllipse(MissingFill,MissingPen,c,r,r);Text(dc,$"{n.PartCode} no está en el catálogo",c,11,Brushes.Firebrick);}
        else if(part is null){double r=n.Diameter/2*zoom;dc.DrawEllipse(idlerFill,IdlerPen,c,r,r);dc.DrawEllipse(hubFill,HubPen,c,Math.Max(3,r*0.22),Math.Max(3,r*0.22));}
        else
        {
            foreach(var l in AssemblyGeometry.Layers(part,n.Flipped))
            {
                double r=l.Diameter/2*zoom;
                if(l.Hidden)dc.DrawEllipse(null,InnerPen,c,r,r);
                else if(!l.Crown)dc.DrawEllipse(bossFill,BossPen,c,r,r);
                else if(l.Teeth>=6)dc.DrawGeometry(gearFill,GearPen,Gear(c,r,l.Teeth));else dc.DrawEllipse(gearFill,GearPen,c,r,r);
            }
            double hub=Math.Max(3,Math.Max(0,part.Bore)/2*zoom);dc.DrawEllipse(hubFill,HubPen,c,hub,hub);
        }
        if(n==Selected){double r=Radius(n)*zoom+7;dc.DrawEllipse(null,SelectPen,c,r,r);}
    }

    public static void PaintGearIcon(DrawingContext dc,Point c,double r){dc.DrawGeometry(GearFill,GearPen,Gear(c,r,14));dc.DrawEllipse(Brushes.White,HubPen,c,r*0.3,r*0.3);}
    public static void PaintIdlerIcon(DrawingContext dc,Point c,double r){dc.DrawEllipse(IdlerFill,IdlerPen,c,r,r);dc.DrawEllipse(null,new Pen(IdlerPen.Brush,1),c,r*0.72,r*0.72);dc.DrawEllipse(Brushes.White,HubPen,c,r*0.28,r*0.28);}

    static Geometry Gear(Point c,double r,int z)
    {
        double root=r*(1-Math.Min(0.18,2.6/z+0.04));var g=new StreamGeometry();
        using(var ctx=g.Open())
        {
            double step=2*Math.PI/z;
            for(int i=0;i<z;i++)
            {
                double a=i*step-Math.PI/2;
                Point P(double ang,double rad)=>new(c.X+rad*Math.Cos(ang),c.Y+rad*Math.Sin(ang));
                var p0=P(a-step*0.5,root);if(i==0)ctx.BeginFigure(p0,true,true);
                ctx.LineTo(P(a-step*0.22,root),true,false);ctx.LineTo(P(a-step*0.12,r),true,false);ctx.LineTo(P(a+step*0.12,r),true,false);ctx.LineTo(P(a+step*0.22,root),true,false);ctx.LineTo(P(a+step*0.5,root),true,false);
            }
        }
        g.Freeze();return g;
    }

    void DrawMark(DrawingContext dc,AssemblyNode n)
    {
        var c=ToScreen(n.X,n.Y);var m=MarkCenter(n);var v=m-c;double len=v.Length,r=Radius(n)*zoom;
        if(len>r+14*ui){v.Normalize();dc.DrawLine(LeaderPen,c+v*Math.Max(4,r*0.5),m-v*14*ui);}
        dc.DrawEllipse(Brushes.White,new Pen(Ink,1.6),m,14*ui,14*ui);
        Text(dc,n.Mark.ToString(CultureInfo.InvariantCulture),m,14,Ink);
        Text(dc,Tag(n),TagCenter(n,m),11.5,PhotoShown||printing?Ink:Muted,PhotoShown||printing);
    }

    /// <summary>En papel el código va al lado contrario de la pieza, para no tapar la línea que lleva a ella.</summary>
    Point TagCenter(AssemblyNode n,Point m)=>new(m.X,m.Y+(printing&&m.Y<ToScreen(n.X,n.Y).Y?-24:24)*ui);
    string Tag(AssemblyNode n)=>(n.Kind=="part"?Resolve(n):null)?.Code??(n.Kind=="idler"?(string.IsNullOrWhiteSpace(n.Label)?"Tensor":n.Label):n.PartCode);

    FormattedText Format(string s,double size,Brush b)=>new(s,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,Face,size*ui,b,VisualTreeHelper.GetDpi(this).PixelsPerDip);
    void Text(DrawingContext dc,string s,Point center,double size,Brush b,bool plate=false)
    {
        var ft=Format(s,size,b);
        if(plate)dc.DrawRoundedRectangle(LabelBack,null,new Rect(center.X-ft.Width/2-5,center.Y-ft.Height/2-1,ft.Width+10,ft.Height+2),5,5);
        dc.DrawText(ft,new Point(center.X-ft.Width/2,center.Y-ft.Height/2));
    }

    Point MarkCenter(AssemblyNode n)
    {
        // La marca guarda su sitio en mm, pero nunca queda dentro del piñón aunque se aleje la vista.
        var c=ToScreen(n.X,n.Y);var v=new Vector(n.MarkDx,n.MarkDy)*zoom;double r=Radius(n)*zoom+22*ui;
        if(v.Length<r){if(v.Length<1e-6)v=new Vector(-1,-1);v.Normalize();v*=r;}
        return c+v;
    }

    AssemblyNode? HitMark(Point p)=>Document?.Nodes.LastOrDefault(n=>(MarkCenter(n)-p).Length<=15);
    AssemblyNode? HitNode(Point p)=>Document?.Nodes.LastOrDefault(n=>(ToScreen(n.X,n.Y)-p).Length<=Math.Max(8,Radius(n)*zoom));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);Focus();var p=e.GetPosition(this);moved=false;dragStart=p;
        if(PhotoDown(p)){CaptureMouse();e.Handled=true;return;}
        if(ChainMode){if(HitNode(p) is { } cn){ChainNodeClicked?.Invoke(cn,p);drag=DragKind.None;e.Handled=true;return;}drag=DragKind.Pan;dragOrigin=(Point)pan;CaptureMouse();e.Handled=true;return;}
        if(HitMark(p) is { } m){Select(m);drag=DragKind.Mark;dragOrigin=new Point(m.MarkDx,m.MarkDy);}
        else if(HitNode(p) is { } n){Select(n);drag=DragKind.Node;dragOrigin=new Point(n.X,n.Y);}
        else{drag=DragKind.Pan;dragOrigin=(Point)pan;}
        CaptureMouse();e.Handled=true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);var p=e.GetPosition(this);
        Cursor=drag==DragKind.Pan&&IsMouseCaptured?Cursors.SizeAll:PhotoTool!=PhotoTool.None?PhotoCursor(p):HitMark(p) is not null||HitNode(p) is not null?Cursors.Hand:Cursors.Arrow;
        if(drag==DragKind.None||!IsMouseCaptured)return;
        var d=p-dragStart;if(!moved&&d.Length<3)return;moved=true;
        if(drag==DragKind.Pan){pan=(Vector)dragOrigin+d;InvalidateVisual();return;}
        if(drag==DragKind.Photo){PhotoDrag(p);return;}
        if(Selected is null)return;
        if(drag==DragKind.Node)
        {
            var wanted=new Point(dragOrigin.X+d.X/zoom,dragOrigin.Y+d.Y/zoom);
            var at=Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)?wanted:Place(Selected,wanted);
            if(Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))meshedWith=null;
            Selected.X=Math.Round(at.X,2);Selected.Y=Math.Round(at.Y,2);
        }
        else{Selected.MarkDx=Math.Round(dragOrigin.X+d.X/zoom,1);Selected.MarkDy=Math.Round(dragOrigin.Y+d.Y/zoom,1);}
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);ReleaseMouseCapture();
        if(PhotoTool!=PhotoTool.None){if(drag==DragKind.Pan&&!moved)PhotoClick(e.GetPosition(this));drag=DragKind.None;grip=-1;InvalidateVisual();return;}
        if(drag==DragKind.Pan&&!moved)Select(null);
        if(moved&&drag is DragKind.Node or DragKind.Mark)Edited?.Invoke();
        drag=DragKind.None;meshedWith=null;InvalidateVisual();
    }

    /// <summary>Posición permitida más cercana: sin montarse sobre otra pieza y encajando engranajes del mismo módulo.</summary>
    public Point Place(AssemblyNode n,Point wanted)=>Document is null?wanted:AssemblyPlacement.Constrain(n,wanted,Document.Nodes,Radius,Resolve,out meshedWith);

    protected override void OnMouseWheel(MouseWheelEventArgs e){base.OnMouseWheel(e);SetZoom(zoom*Math.Pow(1.15,e.Delta/120.0),e.GetPosition(this));e.Handled=true;}
    protected override void OnRenderSizeChanged(SizeChangedInfo info){base.OnRenderSizeChanged(info);if(info.PreviousSize.Width<10)FitAll();}
}
