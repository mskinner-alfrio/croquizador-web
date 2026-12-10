using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace CroquizadorWpf;

/// <summary>Overflow is explicit: unchanged overview, full-size dimension sheets,
/// complete textual data, and a copyable geometry code. Never shrink annotations.</summary>
internal static class PdfSupplement
{
    static readonly Brush Navy=new SolidColorBrush(Color.FromRgb(22,78,122));
    static void Label(DrawingContext dc,string text,double x,double y,double size=20,Brush? brush=null)
    { dc.DrawText(new FormattedText(text,CultureInfo.GetCultureInfo("es-ES"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush??Navy,1),new Point(x,y)); }
    static DrawingVisual Page(Part part,string heading,out DrawingContext dc)
    {
        var v=new DrawingVisual();dc=v.RenderOpen();dc.DrawRectangle(Brushes.White,new Pen(Navy,1),new Rect(24,24,1636,1143));
        dc.DrawRectangle(Navy,null,new Rect(24,24,1636,64));Label(dc,"CROQUIZADOR DE EJES Y PIÑONES",44,42,24,Brushes.White);
        Label(dc,$"V{AppVersion.Current} · Creado por Kolopenco",1180,47,17,Brushes.White);
        Label(dc,$"{part.Code} · {heading}",44,107,22);return v;
    }
    static string Vector(DrawingVisual v)=>new VectorPdfDrawing().Convert(v.Drawing);
    public static string Overview(Part part,CadModel model)
    {
        var v=Page(part,"Plano general - acotación en hojas siguientes",out var dc);
        using(dc)
        {
            foreach(var (view,label,x,y) in new[]{("left","Frontal izquierda",42.0,170.0),("right","Frontal derecha",860.0,170.0),("side","Lateral",42.0,630.0)})
            { Label(dc,label,x+12,y,19);Projection(dc,part,model,view,new Rect(x+18,y+40,746,370)); }
            Label(dc,"Isométrica",872,630,19);
            var iso=new IsometricDrawingControl{Model=model,Width=746,Height=370};iso.Measure(new Size(746,370));iso.Arrange(new Rect(0,0,746,370));iso.UpdateLayout();
            dc.PushTransform(new TranslateTransform(878,670));dc.DrawDrawing(VisualTreeHelper.GetDrawing(iso));dc.Pop();
            Label(dc,"La geometría y todas las anotaciones se conservan. Consulte las hojas de detalle y la ficha completa.",44,1102,17);
        }
        return Vector(v);
    }
    static void Projection(DrawingContext dc,Part part,CadModel model,string view,Rect target)
    {
        var projection=model.Views[view];var points=projection.Visible.SelectMany(l=>l).ToArray();
        double minX=points.Min(p=>p[0]),maxX=points.Max(p=>p[0]),minY=points.Min(p=>p[1]),maxY=points.Max(p=>p[1]);
        double scale=Math.Min((target.Width-40)/(maxX-minX),(target.Height-40)/(maxY-minY));
        Point Map(double[] p)=>new(target.X+target.Width/2+(p[0]-(minX+maxX)/2)*scale,target.Y+target.Height/2+(p[1]-(minY+maxY)/2)*scale);
        var hidden=view=="side"?SideHiddenContours.Filter(part,projection):FrontHiddenContours.Filter(part,view,projection);
        foreach(var (lines,pen) in new[]{(hidden,new Pen(Brushes.Gray,.8){DashStyle=new DashStyle(new[]{5.0,3.0},0)}),(projection.Visible,new Pen(Brushes.Black,1.35))})
        foreach(var line in lines)
        {
            if(line.Length<2)continue;var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(Map(line[0]),false,false);foreach(var p in line.Skip(1))c.LineTo(Map(p),true,false);}dc.DrawGeometry(null,pen,g);
        }
    }
    public static IEnumerable<string> Details(Part part,CadModel model,List<PrintViewAudit> audits)
    {
        foreach(string view in new[]{"left","right","side"})
        {
            string[] keys=PrintDrawing.AnnotationKeys(part,view);
            foreach(string[] batch in keys.Chunk(4))
            {
                var v=Page(part,$"Detalle {view switch{"left"=>"frontal izquierda","right"=>"frontal derecha",_=>"lateral"}}",out var dc);
                using(dc)
                {
                    var result=new PrintDrawing(part,model,view,1560,910,batch.ToHashSet()).Build();audits.Add(result.Audit);
                    dc.PushTransform(new TranslateTransform(62,180));dc.DrawDrawing(result.Drawing);dc.Pop();
                }
                yield return Vector(v);
            }
        }
    }
    static IEnumerable<string> Wrap(string text,int columns)
    {
        foreach(string paragraph in text.Replace("\r","").Split('\n'))
        {
            string remaining=paragraph;
            while(remaining.Length>columns)
            {
                int cut=remaining.LastIndexOf(' ',columns,columns);if(cut<columns/2)cut=columns;
                yield return remaining[..cut];remaining=remaining[cut..].TrimStart();
            }
            yield return remaining;
        }
    }
    public static IEnumerable<string> Metadata(Part part)
    {
        string manufacturing=string.Join(" · ",new[]{part.Material,part.Treatment,part.Hardness,part.Finish}.Where(s=>!string.IsNullOrWhiteSpace(s)));
        var text=new[]{"Nombre: "+part.NameOrFallback(),"Código: "+part.Code,"Máquina: "+part.Machine,"Posición: "+part.Position,"Material / acabado: "+manufacturing,"Observaciones: "+part.Notes};
        foreach(var lines in text.SelectMany(s=>Wrap(s,60).Append("")).Chunk(32))
        {
            var v=Page(part,"Ficha completa",out var dc);using(dc){double y=180;foreach(string line in lines){Label(dc,line,54,y,21);y+=28;}Label(dc,$"Fecha creación del plano: {DateTime.Now:dd/MM/yyyy}",54,1110,17);}yield return Vector(v);
        }
    }
    public static IEnumerable<string> Exchange(Part part)
    {
        var block=new GeometryPrintBlock(part,true);const double font=16,leading=22;
        double x=54+block.QrSize+40;int columns=(int)((1620-x)/(font*.6));
        var all=Enumerable.Range(0,(block.Code.Length+columns-1)/columns).Select(i=>block.Code.Substring(i*columns,Math.Min(columns,block.Code.Length-i*columns))).ToArray();
        int page=0;
        foreach(string[] lines in all.Chunk(40))
        {
            var v=Page(part,"Código completo de reconstrucción",out var dc);
            using(dc)
            {
                if(page==0&&block.Modules.Length>0)
                {
                    double module=block.QrSize/block.Modules.Length;
                    for(int r=0;r<block.Modules.Length;r++)for(int c=0;c<block.Modules[r].Length;c++)if(block.Modules[r][c])dc.DrawRectangle(Brushes.Black,null,new Rect(54+c*module,190+r*module,module+.025,module+.025));
                    Label(dc,"Geometría completa",54,204+block.QrSize,16);
                }
                if(block.Modules.Length==0)Label(dc,"Código demasiado extenso para un único QR. Copie el código completo de todas las hojas.",54,145,17);
            }
            var vector=new StringBuilder(Vector(v));for(int i=0;i<lines.Length;i++)vector.Append(PdfExportService.CodeText(lines[i],x,190+i*leading,font));
            yield return vector.ToString();page++;
        }
    }
}
