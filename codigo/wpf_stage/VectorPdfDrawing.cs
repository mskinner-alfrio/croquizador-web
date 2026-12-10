using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CroquizadorWpf;

/// <summary>Exports the retained WPF drawing, never a screenshot. Curves and glyph
/// outlines remain vector paths, with exactly the same clipping and transforms.</summary>
public sealed class VectorPdfDrawing
{
    readonly StringBuilder content=new();
    /// <summary>Solo en la hoja del conjunto: admite colores translúcidos y la foto de fondo (única imagen no vectorial).</summary>
    public bool AllowPhoto { get; init; }
    public List<PdfImage> Images { get; }=[];
    public SortedSet<int> Alphas { get; }=[];
    double opacity=1;
    public int PathCount { get; private set; }
    public int GlyphRunCount { get; private set; }
    public string Convert(Drawing drawing)
    {
        content.Clear();PathCount=0;GlyphRunCount=0;
        content.Append("q 0.5 0 0 -0.5 0 595 cm\n");
        Visit(drawing);content.Append("Q\n");return content.ToString();
    }
    void Visit(Drawing drawing)
    {
        switch(drawing)
        {
            case DrawingGroup group:
                if(group.OpacityMask is not null||group.Opacity<.999&&!(AllowPhoto&&group.Children.Count<=1))throw new InvalidOperationException("El plano vectorial no admite transparencias no verificadas.");
                content.Append("q\n");
                if(group.Transform is not null&&!group.Transform.Value.IsIdentity)
                {
                    var m=group.Transform.Value;content.Append($"{F(m.M11)} {F(m.M12)} {F(m.M21)} {F(m.M22)} {F(m.OffsetX)} {F(m.OffsetY)} cm\n");
                }
                if(group.ClipGeometry is not null){Path(group.ClipGeometry);content.Append(group.ClipGeometry.GetFlattenedPathGeometry().FillRule==FillRule.EvenOdd?"W* n\n":"W n\n");}
                double before=opacity;opacity*=group.Opacity;foreach(var child in group.Children)Visit(child);opacity=before;
                content.Append("Q\n");break;
            case GeometryDrawing geometry:
                Paint(geometry.Geometry,geometry.Brush,geometry.Pen);break;
            case GlyphRunDrawing glyph:
                GlyphRunCount++;Paint(glyph.GlyphRun.BuildGeometry(),glyph.ForegroundBrush,null);break;
            case ImageDrawing { ImageSource: BitmapSource bitmap } image when AllowPhoto:
                Images.Add(PdfImage.From(bitmap));content.Append("q\n");Alpha(opacity);
                content.Append($"{F(image.Rect.Width)} 0 0 {F(-image.Rect.Height)} {F(image.Rect.X)} {F(image.Rect.Bottom)} cm /Im{Images.Count} Do\nQ\n");break;
            default:
                throw new InvalidOperationException($"No se puede exportar {drawing.GetType().Name} sin rasterizar. No se ha generado un PDF de menor calidad.");
        }
    }
    void Paint(Geometry geometry,Brush? fill,Pen? pen)
    {
        if(geometry.IsEmpty())return;
        content.Append("q\n");
        if(AllowPhoto)
        {
            static double A(Brush? b)=>b is SolidColorBrush s?s.Color.A/255.0*s.Opacity:1;
            double a=A(fill),b=A(pen?.Brush);
            if(fill is not null&&pen is not null&&Math.Abs(a-b)>.004){Paint(geometry,fill,null);Paint(geometry,null,pen);content.Append("Q\n");return;}
            Alpha(opacity*(fill is not null?a:b));
        }
        if(fill is not null)Color(fill,false);
        if(pen is not null)
        {
            Color(pen.Brush,true);content.Append($"{F(pen.Thickness)} w\n");
            content.Append($"{(pen.LineJoin==PenLineJoin.Round?1:pen.LineJoin==PenLineJoin.Bevel?2:0)} j\n");
            content.Append($"{(pen.StartLineCap==PenLineCap.Round?1:pen.StartLineCap==PenLineCap.Square?2:0)} J\n");
            content.Append($"{F(pen.MiterLimit)} M\n");
            content.Append("["+string.Join(" ",pen.DashStyle.Dashes.Select(n=>F(n*pen.Thickness)))+$"] {F(pen.DashStyle.Offset*pen.Thickness)} d\n");
        }
        Path(geometry);
        bool evenOdd=PathGeometry.CreateFromGeometry(geometry).FillRule==FillRule.EvenOdd;
        content.Append(fill is not null?(pen is not null?evenOdd?"B*\n":"B\n":evenOdd?"f*\n":"f\n"):pen is not null?"S\n":"n\n");
        content.Append("Q\n");
    }
    void Path(Geometry geometry)
    {
        PathCount++;
        // WPF flattens only arc segments; cubic/quadratic Beziers stay analytic.
        var path=PathGeometry.CreateFromGeometry(geometry);
        if(path.Figures.Any(f=>f.Segments.Any(s=>s is ArcSegment)))
            path=geometry.GetFlattenedPathGeometry(.005,ToleranceType.Absolute);
        Matrix transform=path.Transform?.Value??Matrix.Identity;
        foreach(var figure in path.Figures)
        {
            Point prior=transform.Transform(figure.StartPoint);Move(prior);
            foreach(var segment in figure.Segments)
            {
                switch(segment)
                {
                    case LineSegment line:prior=transform.Transform(line.Point);Line(prior);break;
                    case PolyLineSegment lines:
                        foreach(var p in lines.Points){prior=transform.Transform(p);Line(prior);}break;
                    case BezierSegment bezier:
                        Curve(transform.Transform(bezier.Point1),transform.Transform(bezier.Point2),transform.Transform(bezier.Point3));prior=transform.Transform(bezier.Point3);break;
                    case PolyBezierSegment beziers:
                        for(int i=0;i<beziers.Points.Count;i+=3){Curve(transform.Transform(beziers.Points[i]),transform.Transform(beziers.Points[i+1]),transform.Transform(beziers.Points[i+2]));prior=transform.Transform(beziers.Points[i+2]);}break;
                    case QuadraticBezierSegment quadratic:
                        var q=transform.Transform(quadratic.Point1);var end=transform.Transform(quadratic.Point2);
                        Curve(prior+(q-prior)*2/3,end+(q-end)*2/3,end);prior=end;break;
                    case PolyQuadraticBezierSegment quadratics:
                        for(int i=0;i<quadratics.Points.Count;i+=2){var p=transform.Transform(quadratics.Points[i]);var last=transform.Transform(quadratics.Points[i+1]);Curve(prior+(p-prior)*2/3,last+(p-last)*2/3,last);prior=last;}break;
                    default:throw new InvalidOperationException("Segmento vectorial no reconocido.");
                }
            }
            if(figure.IsClosed)content.Append("h\n");
        }
    }
    void Color(Brush brush,bool stroke)
    {
        if(brush is not SolidColorBrush solid||!AllowPhoto&&(solid.Color.A!=255||brush.Opacity<.999))throw new InvalidOperationException("Utiliza colores sólidos en el plano vectorial.");
        var c=solid.Color;content.Append($"{F(c.R/255.0)} {F(c.G/255.0)} {F(c.B/255.0)} {(stroke?"RG":"rg")}\n");
    }
    void Alpha(double a){int k=(int)Math.Round(Math.Clamp(a,0,1)*1000);if(k>=1000)return;Alphas.Add(k);content.Append($"/A{k} gs\n");}
    void Move(Point p)=>content.Append($"{F(p.X)} {F(p.Y)} m\n");
    void Line(Point p)=>content.Append($"{F(p.X)} {F(p.Y)} l\n");
    void Curve(Point a,Point b,Point c)=>content.Append($"{F(a.X)} {F(a.Y)} {F(b.X)} {F(b.Y)} {F(c.X)} {F(c.Y)} c\n");
    static string F(double n)=>n.ToString("0.#####",CultureInfo.InvariantCulture);
}
