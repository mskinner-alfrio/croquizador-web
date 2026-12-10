using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace CroquizadorWpf;

// Solid contours come from OCCT. Thread curves are surface symbols with solid ray occlusion.
public sealed class IsometricDrawingControl : FrameworkElement
{
    public CadModel? Model { get; set; }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);dc.DrawRectangle(Brushes.White,null,new Rect(RenderSize));
        if(Model is null)return;
        var points=Model.Visible.SelectMany(line=>line).ToArray();
        if(points.Length==0)return;
        double minX=points.Min(p=>p[0]),maxX=points.Max(p=>p[0]),minY=points.Min(p=>p[1]),maxY=points.Max(p=>p[1]);
        double availableW=RenderSize.Width-72,availableH=RenderSize.Height-62;
        double scale=Math.Min(availableW/Math.Max(1,maxX-minX),availableH/Math.Max(1,maxY-minY));
        double x=(RenderSize.Width-(maxX-minX)*scale)/2,y=(RenderSize.Height-(maxY-minY)*scale)/2;
        var pen=new Pen(Brushes.Black,1.2){LineJoin=PenLineJoin.Round};
        foreach(var line in Model.Visible.Concat(Model.ThreadVisible))
        {
            if(line.Length<2)continue;
            var geometry=new StreamGeometry();using(var ctx=geometry.Open())
            {
                ctx.BeginFigure(new Point(x+(line[0][0]-minX)*scale,y+(line[0][1]-minY)*scale),false,false);
                for(int i=1;i<line.Length;i++)ctx.LineTo(new Point(x+(line[i][0]-minX)*scale,y+(line[i][1]-minY)*scale),true,false);
            }
            geometry.Freeze();dc.DrawGeometry(null,pen,geometry);
        }
        var text=new FormattedText(Model.ThreadVisible.Length>0?"Proyección del sólido 3D · rosca simplificada":"Proyección ortográfica del sólido 3D",CultureInfo.GetCultureInfo("es-ES"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),11,Brushes.DimGray,1);
        dc.DrawText(text,new Point(16,RenderSize.Height-25));
    }
}
