using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CroquizadorWpf;

/// <summary>Pieza distinta del conjunto y las marcas con las que aparece en el croquis.</summary>
public sealed record AssemblyPdfPart(Part Part,List<int> Marks)
{
    public string MarksText=>(Marks.Count==1?"Marca ":"Marcas ")+string.Join(", ",Marks);
}
public sealed record AssemblyPdfRequest(bool WithPhoto,List<AssemblyPdfPart> Attached,bool WithMotion=true);

/// <summary>PDF del conjunto: hoja del croquis con sus marcas y lista, y detrás, si se piden, los planos de sus piezas.</summary>
public static class AssemblyPdfService
{
    public static List<AssemblyPdfPart> Parts(SprocketAssembly doc,Func<AssemblyNode,Part?> resolve)=>doc.Nodes.Where(n=>n.Kind=="part").OrderBy(n=>n.Mark)
        .Select(n=>(Node:n,Part:resolve(n))).Where(x=>x.Part is not null).GroupBy(x=>x.Part!.DocumentId)
        .Select(g=>new AssemblyPdfPart(g.First().Part!,g.Select(x=>x.Node.Mark).ToList())).ToList();

    /// <summary>Devuelve las piezas que no se han podido adjuntar, con el motivo.</summary>
    public static async Task<List<string>> Export(SprocketAssembly source,Func<AssemblyNode,Part?> resolve,BitmapSource? photo,AssemblyPdfRequest request,string path,Action<string> progress)
    {
        var doc=AssemblyStore.Clone(source);var pages=AssemblySheet.Pages(doc,resolve,request.WithPhoto?photo:null,request.WithMotion);
        var attachments=new List<PdfAttachment>();var problems=new List<string>();var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<request.Attached.Count;i++)
        {
            var item=request.Attached[i];progress($"Preparando {item.Part.Code} · {i+1} de {request.Attached.Count}…");
            try
            {
                var part=CatalogStore.Clone(item.Part);GeometryCode.Validate(part);
                await Task.Run(()=>CadModelService.Build(part));
                pages.AddRange(PdfExportService.Pages(part).Select(p=>new PdfPage(p,Note:$"{doc.Code} · {item.MarksText}")));
                string name=string.Concat(part.Code.Select(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_'?c:'_')),unique=name;for(int k=2;!names.Add(unique);k++)unique=$"{name}_{k}";
                attachments.Add(new(unique+".cep","text#2Fplain",Encoding.ASCII.GetBytes(GeometryCode.Encode(part)),null));
                attachments.Add(new(unique+".json","application#2Fjson",Encoding.UTF8.GetBytes(CatalogStore.SerializeDocument(part)),"Modelo parametrico completo"));
            }
            catch(Exception ex){problems.Add($"{item.Part.Code}: {ex.Message}");}
        }
        progress("Escribiendo el PDF…");
        PdfExportService.WritePdf(path,pages,attachments,$"{doc.Code} - {doc.CatalogName}","Plano de conjunto de pinones");
        return problems;
    }
}

/// <summary>Hoja A4 del conjunto, con la misma cabecera y los mismos paneles que el plano de una pieza.</summary>
internal static class AssemblySheet
{
    const double W=PdfExportService.SheetWidth,H=PdfExportService.SheetHeight,ListW=420,TitleH=104,Top=106;
    sealed record Row(Action<DrawingContext,double,double> Icon,string Title,string Detail,double Height,string Extra="");
    sealed record Section(string Title,Queue<Row> Rows);

    public static List<PdfPage> Pages(SprocketAssembly doc,Func<AssemblyNode,Part?> resolve,BitmapSource? photo,bool turns=true)
    {
        var motion=turns?AssemblyMotion.Solve(doc,resolve):null;
        var queue=new Queue<Section>();queue.Enqueue(new("PIEZAS · MARCAS DEL PLANO",new(Marks(doc,resolve,motion))));
        if(doc.Chains.Count>0)queue.Enqueue(new("CADENAS",new(Chains(doc,resolve))));
        var pages=new List<PdfPage>();double titleY=H-48-TitleH,bottom=titleY-18,listX=42+1600-ListW;
        // Primera hoja: croquis grande y lista a la derecha.
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())
        {
            Frame(dc);var area=new Rect(42,Top,1600-ListW-18,bottom-Top);PdfExportService.Panel(dc,area,photo is null||doc.Photo is null?"CONJUNTO DE PIÑONES":"CONJUNTO DE PIÑONES · SOBRE FOTO DE LA MÁQUINA");
            var inner=new Rect(area.X+14,area.Y+39+14,area.Width-28,area.Height-39-28);
            var print=AssemblyCanvas.Print(doc,resolve,photo,inner.Size,turns);
            dc.PushClip(new RectangleGeometry(new Rect(area.X+1,area.Y+40,area.Width-2,area.Height-41)));dc.PushTransform(new TranslateTransform(inner.X,inner.Y));dc.DrawDrawing(print.Drawing);dc.Pop();dc.Pop();
            Column(dc,queue,listX,Top,ListW,bottom);
            Title(dc,doc,print.ScaleDenominator,titleY);
        }
        pages.Add(Convert(visual));
        // Conjuntos muy grandes: la lista sigue en hojas propias, a tres columnas. Nunca se encoge la letra ni se corta.
        while(queue.Count>0)
        {
            var more=new DrawingVisual();
            using(var dc=more.RenderOpen())
            {
                Frame(dc);PdfExportService.Text(dc,$"{doc.Code} · {doc.CatalogName} · continuación de la lista",44,102,20,PdfExportService.Brush("#164E7A"),true);
                for(int i=0;i<3&&queue.Count>0;i++)Column(dc,queue,42+i*(521+18.5),142,521,H-60);
            }
            pages.Add(Convert(more));
        }
        return pages;
    }

    static PdfPage Convert(DrawingVisual v){var vector=new VectorPdfDrawing{AllowPhoto=true};string content=vector.Convert(v.Drawing);return new(content,vector.Images,vector.Alphas);}

    static void Frame(DrawingContext dc)
    {
        var navy=PdfExportService.Brush("#164E7A");
        dc.DrawRectangle(Brushes.White,null,new Rect(0,0,W,H));dc.DrawRectangle(null,new Pen(navy,2),new Rect(24,24,W-48,H-48));dc.DrawRectangle(navy,null,new Rect(24,24,W-48,64));
        PdfExportService.Text(dc,"CROQUIZADOR DE EJES Y PIÑONES",44,42,24,Brushes.White,true);PdfExportService.TextRight(dc,$"Versión {AppVersion.Current}   ·   Creado por Kolopenco",W-44,48,15,Brushes.White,true);
    }

    /// <summary>Llena una columna con las secciones pendientes; lo que no cabe se queda en la cola.</summary>
    static void Column(DrawingContext dc,Queue<Section> queue,double x,double y,double width,double bottom)
    {
        const double head=39,pad=10;
        while(queue.Count>0)
        {
            var (title,rows)=queue.Peek();if(rows.Count==0){queue.Dequeue();continue;}
            if(y+head+2*pad+rows.Peek().Height>bottom)return;
            double h=head+pad;var fit=new List<Row>();while(rows.Count>0&&y+h+rows.Peek().Height+pad<=bottom){var r=rows.Dequeue();fit.Add(r);h+=r.Height;}
            h+=pad;PdfExportService.Panel(dc,new Rect(x,y,width,h),title);double ry=y+head+pad;
            foreach(var r in fit)
            {
                r.Icon(dc,x+28,ry+r.Height/2);
                PdfExportService.Text(dc,Fit(r.Title,width-72,16,true),x+58,ry+4,16,PdfExportService.Brush("#173B56"),true);PdfExportService.Text(dc,Fit(r.Detail,width-72,13.5,false),x+58,ry+25,13.5,PdfExportService.Brush("#4B657A"));
                if(r.Extra.Length>0)PdfExportService.Text(dc,Fit(r.Extra,width-72,13.5,true),x+58,ry+44,13.5,PdfExportService.Brush("#16609A"),true);
                ry+=r.Height;
            }
            y+=h+18;if(rows.Count>0)return;queue.Dequeue();
        }
    }

    static List<Row> Marks(SprocketAssembly doc,Func<AssemblyNode,Part?> resolve,AssemblyMotionResult? motion)
    {
        var navy=PdfExportService.Brush("#164E7A");
        return doc.Nodes.OrderBy(n=>n.Mark).Select(n=>
        {
            var p=n.Kind=="part"?resolve(n):null;var chains=doc.Chains.Where(c=>c.Stops.Any(s=>s.NodeId==n.Id)).Select(c=>c.Name).ToList();string on=chains.Count==0?"":(chains.Count==1?" · cadena ":" · cadenas ")+string.Join(", ",chains);
            string title=n.Kind=="idler"?(string.IsNullOrWhiteSpace(n.Label)?"Tensor / rodillo":n.Label):p is null?$"{n.PartCode} · no está en el catálogo":$"{p.Code} · {p.CatalogName}";
            string detail=n.Kind=="idler"?$"Ø{n.Diameter:0.#} mm aprox.{(string.IsNullOrWhiteSpace(n.Material)?"":" · "+n.Material)}{on}":p is null?"Sin ficha":AssemblyGeometry.Describe(p,n.Flipped)+(p.Bore>0?$" · agujero Ø{p.Bore:0.###}":"")+on;
            string turn=motion is null||!motion.Nodes.TryGetValue(n.Id,out var m)?"":motion.Broken.Contains(n.Id)?"Giro: no cuadra, se bloquearía":$"{(n.Id==motion.DriveId?"Tracción · ":"")}{(m.Clockwise?"Horario":"Antihorario")}{(n.Id==motion.DriveId?"":" · "+m.Short+" vueltas")}";
            return new Row((dc,cx,cy)=>{dc.DrawEllipse(Brushes.White,new Pen(navy,1.6),new Point(cx,cy),15,15);Centered(dc,n.Mark.ToString(),cx,cy,16,navy);},title,detail,turn.Length>0?68:48,turn);
        }).ToList();
    }

    static List<Row> Chains(SprocketAssembly doc,Func<AssemblyNode,Part?> resolve)=>doc.Chains.Select(c=>
    {
        var layout=AssemblyChainGeometry.Layout(c,id=>doc.Nodes.FirstOrDefault(n=>n.Id==id),resolve);
        string route="Pasa por "+string.Join(" → ",c.Stops.Select(s=>doc.Nodes.FirstOrDefault(n=>n.Id==s.NodeId)?.Mark.ToString()??"?"));
        string title=c.Name+(layout is { Standard.Length:>0 }?$" · {layout.Standard}":"")+(layout is null?"":layout.Pitch>0?$" · ≈ {layout.Links} eslabones":$" · ≈ {layout.Length:0} mm");
        var color=new SolidColorBrush(AssemblyCanvas.ChainColors[c.ColorIndex%AssemblyCanvas.ChainColors.Length]);
        return new Row((dc,cx,cy)=>dc.DrawLine(new Pen(color,6){DashStyle=new DashStyle([1.3,0.55],0),DashCap=PenLineCap.Flat},new Point(cx-17,cy),new Point(cx+18,cy)),title,route,48);
    }).ToList();

    static void Title(DrawingContext dc,SprocketAssembly doc,double scale,double y)
    {
        Brush ink=PdfExportService.Brush("#173B56"),muted=PdfExportService.Brush("#60788C");var line=new Pen(PdfExportService.Brush("#9EB7C9"),1);
        dc.DrawRectangle(PdfExportService.Brush("#F7FAFC"),line,new Rect(42,y,1600,TitleH));double right=42+1600-ListW;dc.DrawLine(line,new Point(right,y),new Point(right,y+TitleH));
        PdfExportService.Text(dc,Fit(doc.CatalogName,right-74,22,true),58,y+12,22,ink,true);
        PdfExportService.Text(dc,$"Código: {doc.Code}",58,y+48,16,ink,true);PdfExportService.Text(dc,Fit($"Máquina: {PdfExportService.Value(doc.Machine)}",right-74,15,false),58,y+73,15,muted);
        PdfExportService.Text(dc,$"Escala aprox. 1:{scale.ToString("0.#",CultureInfo.GetCultureInfo("es-ES"))}",right+16,y+12,16,ink,true);
        // Escala gráfica: sigue valiendo aunque la impresora reduzca la hoja.
        double unit=AssemblyCanvas.SheetUnitsPerMm/scale,mm=new double[]{10,20,50,100,200,500,1000,2000,5000,10000}.Where(v=>v*unit<=230).DefaultIfEmpty(10).Max(),len=mm*unit,bx=right+18,by=y+50;
        dc.DrawRectangle(Brushes.White,new Pen(ink,1),new Rect(bx,by,len,7));dc.DrawRectangle(ink,null,new Rect(bx,by,len/2,7));PdfExportService.Text(dc,$"{mm:0} mm",bx+len+10,by-7,14,ink);
        PdfExportService.Text(dc,$"Fecha creación del plano: {DateTime.Now:dd/MM/yyyy}",right+16,y+76,13,muted);
    }

    static void Centered(DrawingContext dc,string s,double x,double y,double size,Brush b){var ft=Measure(s,size,true,b);dc.DrawText(ft,new Point(x-ft.Width/2,y-ft.Height/2));}
    static FormattedText Measure(string s,double size,bool bold,Brush? b=null)=>new(s,CultureInfo.GetCultureInfo("es-ES"),FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),size,b??Brushes.Black,1);
    static string Fit(string s,double width,double size,bool bold)
    {
        if(Measure(s,size,bold).Width<=width)return s;
        while(s.Length>1&&Measure(s+"…",size,bold).Width>width)s=s[..^1];return s.TrimEnd()+"…";
    }
}
