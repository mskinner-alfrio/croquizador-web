using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CroquizadorWpf;

/// <summary>Croquis preparado para una hoja: dibujo vectorial y escala 1:N sobre A4.</summary>
public sealed record AssemblyPrint(Drawing Drawing,double ScaleDenominator);

// El mismo dibujo de pantalla, sin malla y a una escala de plano, para el PDF del conjunto.
public sealed partial class AssemblyCanvas
{
    /// <summary>Unidades de la hoja (1684 de ancho) por milímetro de papel en A4 apaisado (297 mm).</summary>
    public const double SheetUnitsPerMm=1684.0/297;
    static readonly double[] Scales=[1,1.5,2,2.5,3,3.5,4,5,6,7,8,10,12,15,18,20,25,30,35,40,50,60,75,100,150,200,300,500,1000];

    /// <param name="photo">Foto completa del conjunto, o null para imprimir solo los piñones.</param>
    public static AssemblyPrint Print(SprocketAssembly source,Func<AssemblyNode,Part?> resolve,BitmapSource? photo,Size area,bool turns=true)
    {
        var copy=AssemblyStore.Clone(source);
        var c=new AssemblyCanvas{Resolve=resolve,Document=copy,ui=1.4,printing=true,ShowMotion=turns};c.SolveMotion();
        if(photo is null||copy.Photo is not { } p)copy.Photo=null;
        else
        {
            // Solo viaja al PDF la parte recortada: ni pesa de más ni lleva dentro lo que se ha dejado fuera.
            int x=Math.Clamp((int)Math.Round(p.CropX*photo.PixelWidth),0,photo.PixelWidth-1),y=Math.Clamp((int)Math.Round(p.CropY*photo.PixelHeight),0,photo.PixelHeight-1);
            int w=Math.Clamp((int)Math.Round(p.CropW*photo.PixelWidth),1,photo.PixelWidth-x),h=Math.Clamp((int)Math.Round(p.CropH*photo.PixelHeight),1,photo.PixelHeight-y);
            double mm=p.Width/photo.PixelWidth;
            c.PhotoImage=new CroppedBitmap(photo,new Int32Rect(x,y,w,h));
            p.X+=x*mm;p.Y+=y*mm;p.Width=w*mm;p.CropX=p.CropY=0;p.CropW=p.CropH=1;p.Visible=true;
        }
        Rect bounds=default;double n=Scales[^1];
        foreach(double s in Scales)
        {
            c.zoom=SheetUnitsPerMm/s;c.pan=new Vector();n=s;bounds=c.PrintBounds();
            if(bounds.Width<=area.Width&&bounds.Height<=area.Height)break;
        }
        c.pan=new Vector(area.Width/2-(bounds.X+bounds.Width/2),area.Height/2-(bounds.Y+bounds.Height/2));
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())
        {
            c.DrawPhoto(dc);
            foreach(var node in copy.Nodes){c.DrawNode(dc,node);c.DrawTurn(dc,node);}
            foreach(var chain in copy.Chains)c.DrawChain(dc,chain,ChainColors[chain.ColorIndex%ChainColors.Length],false);
            foreach(var node in copy.Nodes){c.DrawMark(dc,node);c.DrawTurnLabel(dc,node);}
        }
        return new(visual.Drawing??new DrawingGroup(),n);
    }

    /// <summary>Lo que ocupa el dibujo a la escala actual, contando marcas y rótulos, que no encogen con ella.</summary>
    Rect PrintBounds()
    {
        var r=Rect.Empty;
        if(PhotoShown)r.Union(ScreenRect(AssemblyPhotoGeometry.Visible(Photo!,PhotoAspect)));
        foreach(var n in Document!.Nodes)
        {
            var c=ToScreen(n.X,n.Y);double radius=Radius(n)*zoom+2;r.Union(new Rect(c.X-radius,c.Y-radius,2*radius,2*radius));
            if(motion?.Nodes.ContainsKey(n.Id)==true)r.Union(MotionLabel(n));
            var m=MarkCenter(n);double half=Math.Max(15*ui,Format(Tag(n),11.5,Ink).Width/2+6);double tag=TagCenter(n,m).Y;r.Union(new Rect(new Point(m.X-half,Math.Min(m.Y-15*ui,tag-10*ui)),new Point(m.X+half,Math.Max(m.Y+15*ui,tag+10*ui))));
        }
        return r.IsEmpty?new Rect(0,0,1,1):r;
    }
}
