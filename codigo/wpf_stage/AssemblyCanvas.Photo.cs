using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CroquizadorWpf;

public enum PhotoTool{None,Move,Crop,Calibrate}

// Foto de fondo del lienzo: pintarla, recortarla, moverla, cambiarle el tamaño y calibrarla con dos puntos.
public sealed partial class AssemblyCanvas
{
    public BitmapSource? PhotoImage { get; private set; }
    public PhotoTool PhotoTool { get; private set; }
    /// <summary>Puntos de calibración, en mm del croquis.</summary>
    public Point? CalibrationA { get; private set; }
    public Point? CalibrationB { get; private set; }
    public event Action? CalibrationChanged;
    /// <summary>La foto ha cambiado de tamaño arrastrando una esquina.</summary>
    public event Action? PhotoResized;

    AssemblyPhoto? Photo=>Document?.Photo;
    double PhotoAspect=>PhotoImage is { PixelWidth:>0 } i?(double)i.PixelHeight/i.PixelWidth:1;
    bool PhotoShown=>Photo is not null&&PhotoImage is not null&&(Photo.Visible||PhotoTool!=PhotoTool.None);

    // Agarres: 0-3 esquinas (sup-izq, sup-der, inf-der, inf-izq), 4-7 lados (arriba, derecha, abajo, izquierda), 8 interior, 9/10 puntos A/B.
    int grip=-1;AssemblyPhoto? gripStart;

    static readonly Brush Shade=Frozen(new SolidColorBrush(Color.FromArgb(150,12,32,48)));
    static readonly Pen FramePen=FrozenPen(Color.FromRgb(22,136,212),2),ThirdsPen=FrozenPen(Color.FromArgb(120,255,255,255),1),GripPen=FrozenPen(Color.FromRgb(22,136,212),2);
    static readonly Pen CalHalo=FrozenPen(Colors.White,5),CalPen=FrozenPen(Color.FromRgb(216,100,47),2.2);
    static readonly Brush CalFill=Frozen(new SolidColorBrush(Color.FromArgb(70,216,100,47))),CalInk=Frozen(new SolidColorBrush(Color.FromRgb(180,75,30)));
    static readonly Brush GearFillClear=Frozen(new SolidColorBrush(Color.FromArgb(80,150,205,245))),IdlerFillClear=Frozen(new SolidColorBrush(Color.FromArgb(110,244,236,214))),HubFillClear=Frozen(new SolidColorBrush(Color.FromArgb(120,255,255,255)));
    static readonly Brush LabelBack=Frozen(new SolidColorBrush(Color.FromArgb(215,255,255,255)));

    public void SetPhotoImage(BitmapSource? image){PhotoImage=image;InvalidateVisual();}

    public void SetPhotoTool(PhotoTool tool)
    {
        PhotoTool=tool;CalibrationA=CalibrationB=null;grip=-1;if(tool!=PhotoTool.None)Selected=null;
        SelectionChanged?.Invoke();CalibrationChanged?.Invoke();InvalidateVisual();
    }

    public double CalibrationDistance=>CalibrationA is { } a&&CalibrationB is { } b?(b-a).Length:0;

    public bool ApplyCalibration(double mm)
    {
        if(Photo is null||CalibrationA is not { } a||CalibrationB is not { } b||!AssemblyPhotoGeometry.Calibrate(Photo,a,b,mm))return false;
        CalibrationB=a+(b-a)*(mm/(b-a).Length);InvalidateVisual();return true;
    }

    /// <summary>Coloca una foto recién añadida centrada y ocupando casi toda la vista actual.</summary>
    public void PlaceNewPhoto()
    {
        if(Photo is null||PhotoImage is null)return;
        double vw=Math.Max(ActualWidth,200)/zoom,vh=Math.Max(ActualHeight,200)/zoom;var c=ToWorld(new Point(ActualWidth/2,ActualHeight/2));
        Photo.Width=Photo.BaseWidth=Math.Round(Math.Min(vw*0.92,vh*0.92/PhotoAspect),2);Photo.X=Math.Round(c.X-Photo.Width/2,2);Photo.Y=Math.Round(c.Y-Photo.Width*PhotoAspect/2,2);InvalidateVisual();
    }

    /// <summary>Cambia el ancho de la foto. Crece alrededor del elemento seleccionado, o de su propio centro si no hay ninguno.</summary>
    public void ResizePhoto(double width)
    {
        if(Photo is null||PhotoImage is null)return;
        var v=AssemblyPhotoGeometry.Visible(Photo,PhotoAspect);var anchor=Selected is { } n?new Point(n.X,n.Y):new Point(v.X+v.Width/2,v.Y+v.Height/2);
        AssemblyPhotoGeometry.Scale(Photo,anchor,width/Photo.Width);InvalidateVisual();
    }

    Rect ScreenRect(Rect w)=>new(ToScreen(w.Left,w.Top),ToScreen(w.Right,w.Bottom));

    void DrawPhoto(DrawingContext dc)
    {
        if(!PhotoShown)return;
        var full=ScreenRect(AssemblyPhotoGeometry.Full(Photo!,PhotoAspect));var crop=ScreenRect(AssemblyPhotoGeometry.Visible(Photo!,PhotoAspect));
        if(PhotoTool==PhotoTool.Crop)
        {
            dc.DrawImage(PhotoImage,full);
            var outside=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(full),new RectangleGeometry(crop));dc.DrawGeometry(Shade,null,outside);return;
        }
        dc.PushClip(new RectangleGeometry(crop));dc.PushOpacity(PhotoTool==PhotoTool.Calibrate?1:Photo!.Opacity);dc.DrawImage(PhotoImage,full);dc.Pop();dc.Pop();
    }

    void DrawPhotoOverlay(DrawingContext dc)
    {
        if(PhotoTool==PhotoTool.None||!PhotoShown)return;
        var r=ScreenRect(AssemblyPhotoGeometry.Visible(Photo!,PhotoAspect));
        if(PhotoTool is PhotoTool.Move or PhotoTool.Crop)
        {
            dc.DrawRectangle(null,FramePen,r);
            if(PhotoTool==PhotoTool.Crop)for(int i=1;i<3;i++){double x=r.X+r.Width*i/3,y=r.Y+r.Height*i/3;dc.DrawLine(ThirdsPen,new Point(x,r.Top),new Point(x,r.Bottom));dc.DrawLine(ThirdsPen,new Point(r.Left,y),new Point(r.Right,y));}
            var grips=Grips(r);for(int i=0;i<(PhotoTool==PhotoTool.Crop?8:4);i++)dc.DrawEllipse(Brushes.White,GripPen,grips[i],7,7);
            return;
        }
        if(CalibrationA is { } a)
        {
            var sa=ToScreen(a.X,a.Y);
            if(CalibrationB is { } b)
            {
                var sb=ToScreen(b.X,b.Y);dc.DrawLine(CalHalo,sa,sb);dc.DrawLine(CalPen,sa,sb);Target(dc,sb);
            }
            Target(dc,sa);
        }
    }

    static void Target(DrawingContext dc,Point p)
    {
        dc.DrawEllipse(null,CalHalo,p,11,11);dc.DrawEllipse(CalFill,CalPen,p,11,11);dc.DrawEllipse(CalInk,null,p,2.2,2.2);
    }

    static Point[] Grips(Rect r)=>[r.TopLeft,r.TopRight,r.BottomRight,r.BottomLeft,new(r.X+r.Width/2,r.Top),new(r.Right,r.Y+r.Height/2),new(r.X+r.Width/2,r.Bottom),new(r.Left,r.Y+r.Height/2)];

    int HitGrip(Point p)
    {
        if(!PhotoShown)return-1;
        if(PhotoTool==PhotoTool.Calibrate)
        {
            if(CalibrationB is { } b&&(ToScreen(b.X,b.Y)-p).Length<=14)return 10;
            if(CalibrationA is { } a&&(ToScreen(a.X,a.Y)-p).Length<=14)return 9;
            return-1;
        }
        var r=ScreenRect(AssemblyPhotoGeometry.Visible(Photo!,PhotoAspect));var g=Grips(r);
        for(int i=0;i<(PhotoTool==PhotoTool.Crop?8:4);i++)if((g[i]-p).Length<=12)return i;
        return r.Contains(p)?8:-1;
    }

    bool PhotoDown(Point p)
    {
        if(PhotoTool==PhotoTool.None)return false;
        grip=HitGrip(p);gripStart=Photo?.Copy();
        if(grip<0){drag=DragKind.Pan;dragOrigin=(Point)pan;}else{drag=DragKind.Photo;if(grip>=9){var q=grip==9?CalibrationA!.Value:CalibrationB!.Value;dragOrigin=q;}}
        return true;
    }

    /// <summary>Clic sin arrastrar al calibrar: pone el primer punto, el segundo o recoloca el más cercano.</summary>
    void PhotoClick(Point p)
    {
        if(PhotoTool!=PhotoTool.Calibrate||!PhotoShown)return;
        var w=ToWorld(p);if(!AssemblyPhotoGeometry.Visible(Photo!,PhotoAspect).Contains(w))return;
        if(CalibrationA is not { } a)CalibrationA=w;else if(CalibrationB is not { } b)CalibrationB=w;else if((w-a).Length<(w-b).Length)CalibrationA=w;else CalibrationB=w;
        CalibrationChanged?.Invoke();InvalidateVisual();
    }

    void PhotoDrag(Point p)
    {
        if(Photo is null||gripStart is null)return;
        double dx=(p.X-dragStart.X)/zoom,dy=(p.Y-dragStart.Y)/zoom;
        if(grip>=9){var q=new Point(dragOrigin.X+dx,dragOrigin.Y+dy);if(grip==9)CalibrationA=q;else CalibrationB=q;CalibrationChanged?.Invoke();InvalidateVisual();return;}
        var start=gripStart;
        if(PhotoTool==PhotoTool.Move)
        {
            if(grip==8){Photo.X=Math.Round(start.X+dx,2);Photo.Y=Math.Round(start.Y+dy,2);}
            else
            {
                // Esquina: cambia el tamaño sin deformar, con la esquina opuesta quieta.
                var r=AssemblyPhotoGeometry.Visible(start,PhotoAspect);var g=Grips(r);var anchor=g[(grip+2)%4];var diagonal=g[grip]-anchor;
                double f=Vector.Multiply(diagonal+new Vector(dx,dy),diagonal)/diagonal.LengthSquared;
                var next=start.Copy();AssemblyPhotoGeometry.Scale(next,anchor,Math.Max(0.02,f));Photo.X=Math.Round(next.X,2);Photo.Y=Math.Round(next.Y,2);Photo.Width=Math.Round(next.Width,2);PhotoResized?.Invoke();
            }
        }
        else if(PhotoTool==PhotoTool.Crop)
        {
            var full=AssemblyPhotoGeometry.Full(start,PhotoAspect);double fx=dx/full.Width,fy=dy/full.Height,m=AssemblyPhotoGeometry.MinCrop;
            double x0=start.CropX,y0=start.CropY,x1=x0+start.CropW,y1=y0+start.CropH;
            if(grip==8){x0=Math.Clamp(x0+fx,0,1-start.CropW);y0=Math.Clamp(y0+fy,0,1-start.CropH);x1=x0+start.CropW;y1=y0+start.CropH;}
            else
            {
                if(grip is 0 or 3 or 7)x0=Math.Clamp(x0+fx,0,x1-m);if(grip is 1 or 2 or 5)x1=Math.Clamp(x1+fx,x0+m,1);
                if(grip is 0 or 1 or 4)y0=Math.Clamp(y0+fy,0,y1-m);if(grip is 2 or 3 or 6)y1=Math.Clamp(y1+fy,y0+m,1);
            }
            Photo.CropX=x0;Photo.CropY=y0;Photo.CropW=x1-x0;Photo.CropH=y1-y0;
        }
        InvalidateVisual();
    }

    Cursor PhotoCursor(Point p)=>(drag==DragKind.Photo?grip:HitGrip(p)) switch
    {
        0 or 2=>Cursors.SizeNWSE,1 or 3=>Cursors.SizeNESW,4 or 6=>Cursors.SizeNS,5 or 7=>Cursors.SizeWE,8=>Cursors.SizeAll,9 or 10=>Cursors.Hand,
        _=>PhotoTool==PhotoTool.Calibrate?Cursors.Cross:Cursors.Arrow
    };
}

public enum AssemblyIconKind{Chain,Gear,Idler}

/// <summary>Iconos del conjunto, dibujados igual que en el croquis: cadena de rodillos, piñón y tensor.</summary>
public sealed class AssemblyIcon : FrameworkElement
{
    public AssemblyIconKind Kind { get; set; }
    Brush line=Brushes.White,hole=new SolidColorBrush(Color.FromRgb(22,136,212));
    public Brush Line { get=>line; set{line=value;InvalidateVisual();} }
    public Brush Hole { get=>hole; set{hole=value;InvalidateVisual();} }

    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;var c=new Point(w/2,h/2);
        if(Kind==AssemblyIconKind.Chain)
        {
            // Cadena de rodillos vista de lado: mallas exteriores llenas, unidas por la interior más fina, con sus bulones.
            double r=h/2-0.5,first=r+0.5,step=(w-2*first)/3;double Pin(int i)=>first+step*i;
            dc.DrawRectangle(Line,null,new Rect(Pin(1),c.Y-r*0.62,step,r*0.34));dc.DrawRectangle(Line,null,new Rect(Pin(1),c.Y+r*0.28,step,r*0.34));
            foreach(int i in new[]{0,2})dc.DrawRoundedRectangle(Line,null,new Rect(Pin(i)-r,c.Y-r,step+2*r,2*r),r,r);
            for(int i=0;i<4;i++)dc.DrawEllipse(Hole,null,new Point(Pin(i),c.Y),r*0.42,r*0.42);
            return;
        }
        double radius=Math.Min(w,h)/2-1;
        if(Kind==AssemblyIconKind.Gear)AssemblyCanvas.PaintGearIcon(dc,c,radius);else AssemblyCanvas.PaintIdlerIcon(dc,c,radius);
    }
}
