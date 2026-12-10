using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CroquizadorWpf;

/// <summary>Carga de la foto de fondo: respeta el giro que guardan los móviles (EXIF) y limita la memoria.</summary>
public static class AssemblyPhotoLoader
{
    public const int MaxPixels=2600;

    public static BitmapSource Load(string path)
    {
        int orientation=1,width,height;
        using(var s=File.OpenRead(path))
        {
            var frame=BitmapFrame.Create(s,BitmapCreateOptions.DelayCreation|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
            width=frame.PixelWidth;height=frame.PixelHeight;
            try{if((frame.Metadata as BitmapMetadata)?.GetQuery("/app1/ifd/{ushort=274}") is ushort o)orientation=o;}
            catch(Exception ex) when(ex is NotSupportedException or ArgumentException or InvalidOperationException or IOException or System.Runtime.InteropServices.COMException){ }
        }
        var image=new BitmapImage();
        using(var s=File.OpenRead(path))
        {
            image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
            if(Math.Max(width,height)>MaxPixels){if(width>=height)image.DecodePixelWidth=MaxPixels;else image.DecodePixelHeight=MaxPixels;}
            image.StreamSource=s;image.EndInit();
        }
        image.Freeze();
        double angle=orientation switch{3=>180,6=>90,8=>270,_=>0};if(angle==0)return image;
        var turned=new TransformedBitmap(image,new RotateTransform(angle));turned.Freeze();return turned;
    }
}

/// <summary>Cuentas de la foto de fondo, en mm del croquis. El recorte no mueve ni escala la foto: solo la enmascara.</summary>
public static class AssemblyPhotoGeometry
{
    public const double MinWidth=5,MaxWidth=50000,MinCrop=0.03;
    /// <summary>Recorrido de la barra de tamaño: de un tercio al triple del 100 %.</summary>
    public const double MaxRatio=3;

    public static Rect Full(AssemblyPhoto p,double aspect)=>new(p.X,p.Y,p.Width,p.Width*aspect);
    public static Rect Visible(AssemblyPhoto p,double aspect){var f=Full(p,aspect);return new(f.X+p.CropX*f.Width,f.Y+p.CropY*f.Height,p.CropW*f.Width,p.CropH*f.Height);}

    /// <summary>Cambia el tamaño de la foto dejando quieto el punto <paramref name="anchor"/>.</summary>
    public static void Scale(AssemblyPhoto p,Point anchor,double factor)
    {
        double w=Math.Clamp(p.Width*factor,MinWidth,MaxWidth),f=w/p.Width;
        p.X=anchor.X+(p.X-anchor.X)*f;p.Y=anchor.Y+(p.Y-anchor.Y)*f;p.Width=w;
    }

    /// <summary>Ajusta la escala para que la distancia entre a y b mida los mm indicados.</summary>
    public static bool Calibrate(AssemblyPhoto p,Point a,Point b,double mm)
    {
        double d=(b-a).Length;if(d<1e-6||!double.IsFinite(mm)||mm<=0)return false;
        double w=p.Width*mm/d;if(w<MinWidth||w>MaxWidth)return false;
        Scale(p,a,mm/d);return true;
    }

    public static void Sanitize(AssemblyPhoto p)
    {
        static double F(double v,double fallback)=>double.IsFinite(v)?v:fallback;
        p.Path??="";p.X=F(p.X,0);p.Y=F(p.Y,0);p.Width=Math.Clamp(F(p.Width,400),MinWidth,MaxWidth);p.Opacity=Math.Clamp(F(p.Opacity,0.5),0.05,1);
        if(!double.IsFinite(p.BaseWidth)||p.BaseWidth<MinWidth||p.Width/p.BaseWidth is <1/MaxRatio or >MaxRatio)p.BaseWidth=p.Width;
        p.CropW=Math.Clamp(F(p.CropW,1),MinCrop,1);p.CropH=Math.Clamp(F(p.CropH,1),MinCrop,1);
        p.CropX=Math.Clamp(F(p.CropX,0),0,1-p.CropW);p.CropY=Math.Clamp(F(p.CropY,0),0,1-p.CropH);
    }
}
