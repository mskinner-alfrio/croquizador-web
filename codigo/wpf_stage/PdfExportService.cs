using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CroquizadorWpf;

public static class PdfExportService
{
    internal const double SheetWidth=1684,SheetHeight=1191;
    public static void Export(Part part,string path)
    {
        var pages=Pages(part);
        WritePdf(path,pages.Select(p=>new PdfPage(p)).ToList(),[
            new("modelo_parametrico.json","application#2Fjson",Encoding.UTF8.GetBytes(CatalogStore.SerializeDocument(part)),"Modelo parametrico completo"),
            new("geometria.cep","text#2Fplain",Ascii(GeometryCode.Encode(part)),null)],
            part.Code+" - "+part.NameOrFallback(),"Plano tecnico parametrico vectorial");
    }
    /// <summary>Hojas del plano de una pieza, sin escribir el archivo: sirven para su PDF y para el del conjunto.</summary>
    internal static List<string> Pages(Part part)
    {
        GeometryCode.Validate(part);continuedMetadata=false;LastLayoutProblem=null;
        var pages=new List<string>();
        try
        {
            var visual=CreateSheet(part);pages.Add(AddCode(new VectorPdfDrawing().Convert(visual.Drawing),part));
            if(continuedMetadata)pages.AddRange(PdfSupplement.Metadata(part));
        }
        catch(PdfLayoutException problem)
        {
            LastLayoutProblem=problem.Message;LastAudit=[];var model=CadModelService.Build(part);
            pages.Add(PdfSupplement.Overview(part,model));
            pages.AddRange(PdfSupplement.Details(part,model,LastAudit));
            pages.AddRange(PdfSupplement.Metadata(part));
            pages.AddRange(PdfSupplement.Exchange(part));
        }
        LastPageCount=pages.Count;return pages;
    }
    static bool continuedMetadata;
    [ThreadStatic] static double sideBoost;
    public static int LastPageCount { get; private set; }
    /// <summary>Motivo por el que la hoja única no cupo y se pasó a hojas de detalle (diagnóstico).</summary>
    public static string? LastLayoutProblem { get; private set; }
    public static List<PrintViewAudit> LastAudit { get; private set; }=[];
    static DrawingVisual CreateSheet(Part part)
    {
        _=new GeometryPrintBlock(part);var model=CadModelService.Build(part);
        // Primero con la vista lateral más alta (la que lleva casi todas las cotas); si una
        // frontal muy cargada no cabe, se repite con el reparto clásico antes de pasar a hojas de detalle.
        foreach(double boost in new[]{0.0})
        {
            sideBoost=boost;LastAudit=[];var visual=new DrawingVisual();
            try{using(var dc=visual.RenderOpen())DrawSheet(dc,part,model);return visual;}
            catch(PdfLayoutException)when(boost>0){}
        }
        throw new InvalidOperationException("Reparto de hoja no resuelto.");
    }

    public static byte[] RenderSheet(Part part)
    {
        var visual=CreateSheet(part);
        var bitmap=new RenderTargetBitmap(3368,2382,192,192,PixelFormats.Pbgra32);bitmap.Render(visual);var encoder=new JpegBitmapEncoder{QualityLevel=96};encoder.Frames.Add(BitmapFrame.Create(bitmap));using var stream=new MemoryStream();encoder.Save(stream);return stream.ToArray();
    }

    static void DrawSheet(DrawingContext dc,Part part,CadModel model)
    {
        SolidColorBrush navy=Brush("#164E7A"),ink=Brush("#173B56"),muted=Brush("#60788C");Pen line=new(Brush("#9EB7C9"),1),heavy=new(navy,2);dc.DrawRectangle(Brushes.White,null,new Rect(0,0,SheetWidth,SheetHeight));dc.DrawRectangle(null,heavy,new Rect(24,24,SheetWidth-48,SheetHeight-48));
        dc.DrawRectangle(navy,null,new Rect(24,24,SheetWidth-48,64));Text(dc,"CROQUIZADOR DE EJES Y PIÑONES",44,42,24,Brushes.White,true);
        TextRight(dc,$"Versión {AppVersion.Current}   ·   Creado por Kolopenco",SheetWidth-44,48,15,Brushes.White,true);
        var crowns=CrownLegend.Items(part);var exchange=new GeometryPrintBlock(part);
        bool table=crowns.Count is >0 and <=3;double titleHeight=TitleHeight(part,exchange),titleY=SheetHeight-48-titleHeight;
        double viewHeight=(titleY-106-24-19)/2;
        if(viewHeight<270)throw new PdfLayoutException("La geometría y su código necesitan hojas de detalle A4.");
        // A multi-crown profile needs more stacked length bands than a simple
        // shaft. Reallocate height within the same four-view grid, not font size.
        // Izquierda: lateral exterior y lateral cortada (mismo ancho, una encima de otra).
        // Derecha: las dos frontales en un panel y debajo la isométrica. El ancho de la
        // columna izquierda se ajusta a la esbeltez de la pieza (ejes largos piden más).
        const double gap=18;double usable=1600-gap,rowH=viewHeight;
        double total=MachiningGeometry.TotalLength(part),maxD=part.Elements.Max(e=>e.Type=="crown"?DrawingMetrics.Outer(e):e.Diameter);
        double drawH=Math.Max(60,rowH-57-170),need=total*(drawH/Math.Max(1,maxD))+380;
        static Rect Inner(Rect r)=>new(r.X+12,r.Y+45,r.Width-24,r.Height-57);
        (DrawingGroup Drawing,PrintViewAudit Audit) Lat(string v,Rect r,double? limit)=>new PrintDrawing(part,model,v,r.Width,r.Height){KeyDepthInSection=true,ScaleLimit=limit}.Build();
        // Las dos laterales apiladas a la misma escala (la menor de ambas).
        ((DrawingGroup Drawing,PrintViewAudit Audit) Ext,(DrawingGroup Drawing,PrintViewAudit Audit) Cut,Rect ExtR,Rect CutR,double Scale)? Arrange(Rect extR,Rect cutR)
        {
            try
            {
                Rect extIn=Inner(extR),cutIn=Inner(cutR);var ext=Lat("exterior",extIn,null);var cut=Lat("section",cutIn,null);double common=Math.Min(ext.Audit.Scale,cut.Audit.Scale);
                if(ext.Audit.Scale>common+1e-6)ext=Lat("exterior",extIn,common);if(cut.Audit.Scale>common+1e-6)cut=Lat("section",cutIn,common);
                return(ext,cut,extR,cutR,common);
            }
            catch(PdfLayoutException){return null;}
        }
        // La cortada lleva menos bandas de cotas que la exterior: se busca el reparto de alto que
        // deja ambas laterales más grandes.
        ((DrawingGroup Drawing,PrintViewAudit Audit) Ext,(DrawingGroup Drawing,PrintViewAudit Audit) Cut,Rect ExtR,Rect CutR,double Scale)? Best(double w)
        {
            ((DrawingGroup Drawing,PrintViewAudit Audit) Ext,(DrawingGroup Drawing,PrintViewAudit Audit) Cut,Rect ExtR,Rect CutR,double Scale)? best=null;
            foreach(double fr in new[]{.50,.53,.56,.59,.62,.65,.68,.72})
            {
                double h=2*rowH*fr;var c=Arrange(new(42,106,w,h),new(42,106+h+19,w,2*rowH-h));
                if(c is not null&&(best is null||c.Value.Scale>best.Value.Scale+1e-6))best=c;
            }
            return best;
        }
        // Ancho de la columna izquierda según la esbeltez de la pieza. En piezas cortas (piñones)
        // se estrecha hasta lo que piden las laterales sin perder tamaño y el resto va a las frontales.
        double leftW=Math.Clamp(need,usable*.44,usable*.70);var lat=Best(leftW);
        if(lat is not null&&leftW<=usable*.44+1)
            foreach(double fr in new[]{.32,.35,.38,.41})
            {
                var c=Best(usable*fr);
                if(c is not null&&c.Value.Scale>=lat.Value.Scale*.995){leftW=usable*fr;lat=c;break;}
            }
        if(lat is null){double h=2*rowH*.56;Lat("exterior",Inner(new(42,106,leftW,h)),null);Lat("section",Inner(new(42,106+h+19,leftW,2*rowH-h)),null);}
        double rightW=usable-leftW;var (extD,cutD,extRect,cutRect,_)=lat!.Value;
        Rect frontRect=new(42+leftW+gap,106,rightW,rowH),isoRect=new(42+leftW+gap,106+rowH+19,rightW,rowH);
        Panel(dc,extRect,"VISTA LATERAL");Panel(dc,cutRect,"VISTA LATERAL CORTADA · A–A");Panel(dc,frontRect,"VISTAS FRONTALES");Panel(dc,isoRect,"VISTA ISOMÉTRICA");
        double half=(frontRect.Width-24)/2,fy=frontRect.Y+45,mid=frontRect.X+12+half;
        V(dc,mid,fy+4,mid,frontRect.Bottom-12,line);
        Text(dc,"Izquierda",frontRect.X+20,fy+2,13,muted);Text(dc,"Derecha",mid+8,fy+2,13,muted);
        DrawPrint(dc,part,model,"left",new Rect(frontRect.X+12,fy+20,half-6,frontRect.Height-77),true);
        DrawPrint(dc,part,model,"right",new Rect(mid+6,fy+20,half-6,frontRect.Height-77),true);
        foreach(var (res,r) in new[]{(extD,Inner(extRect)),(cutD,Inner(cutRect))}){LastAudit.Add(res.Audit);dc.PushTransform(new TranslateTransform(r.X,r.Y));dc.DrawDrawing(res.Drawing);dc.Pop();}
        DrawControl(dc,new IsometricDrawingControl{Model=model},Inner(isoRect));

        var title=new Rect(42,titleY,1600,titleHeight);dc.DrawRectangle(Brush("#F7FAFC"),line,title);double x=title.X,y=title.Y;
        double split=part.DocumentType=="shaft"?1150:675;
        const double exchangeStart=1150;
        V(dc,x+split,y,x+split,y+titleHeight,line);H(dc,x,y+58,x+split,y+58,line);
        if(part.DocumentType!="shaft")V(dc,x+exchangeStart,y,x+exchangeStart,y+titleHeight,line);
        Wrapped(dc,part.NameOrFallback(),x+16,y+10,split-32,42,19,ink,true);
        Text(dc,$"Código: {part.Code}",x+16,y+70,16,ink,true);
        Wrapped(dc,$"Máquina: {Value(part.Machine)}",x+16,y+99,split-32,40,14,muted);
        Wrapped(dc,$"Posición: {Value(part.Position)}",x+16,y+137,split-32,28,14,muted);
        string manufacturing=string.Join(" · ",new[]{part.Material,part.Treatment,part.Hardness,part.Finish}.Where(s=>!string.IsNullOrWhiteSpace(s)));
        Wrapped(dc,$"Material / acabado: {Value(manufacturing)}",x+16,y+175,split-32,24,14,ink);
        Wrapped(dc,$"Observaciones: {Value(part.Notes)}",x+16,y+202,split-32,titleHeight-209,13,muted);
        if(part.DocumentType!="shaft")
        {
            if(table)
            {
                // Tabla de datos de la rueda (práctica ISO 606 / ISO 2203): una columna por corona.
                Text(dc,"Datos de la corona",x+split+18,y+14,17,ink,true);
                double labelW=200,colW=(exchangeStart-split-36-labelW)/crowns.Count,rowY=y+50;
                for(int c=0;c<crowns.Count;c++)TextRight(dc,crowns[c].Code,x+split+18+labelW+colW*(c+1)-8,rowY,14,navy,true);
                rowY+=24;H(dc,x+split+18,rowY-3,x+exchangeStart-18,rowY-3,line);
                var rows=CrownRows(part);
                for(int r=0;r<rows.Length;r++)
                {
                    Text(dc,rows[r],x+split+18,rowY+r*23,14,muted);
                    for(int c=0;c<crowns.Count;c++)TextRight(dc,CrownValue(crowns[c].Element,r),x+split+18+labelW+colW*(c+1)-8,rowY+r*23,14,ink,true);
                }
            }
            else
            {
            Text(dc,"Coronas en esta pieza",x+split+18,y+14,17,ink,true);
            Text(dc,"Orden de izquierda a derecha",x+split+18,y+39,13,muted);
            double listTop=y+67,listBottom=y+titleHeight-20;
            double firstY=listTop+Math.Max(0,(listBottom-listTop-crowns.Count*24)/2);
            foreach(var crown in crowns){Text(dc,$"{crown.Code}   {crown.Description}",x+split+22,firstY,15,ink,true);firstY+=24;}
            }
        }
        double exchangeX=x+exchangeStart;
        Text(dc,"Geometría · QR / código",exchangeX+16,y+12,17,ink,true);
        double module=exchange.QrSize/exchange.Modules.Length,qrX=exchangeX+16,qrY=y+43;
        dc.DrawRectangle(Brushes.White,null,new Rect(qrX,qrY,exchange.QrSize,exchange.QrSize));
        for(int r=0;r<exchange.Modules.Length;r++)for(int c=0;c<exchange.Modules[r].Length;c++)if(exchange.Modules[r][c])dc.DrawRectangle(Brushes.Black,null,new Rect(qrX+c*module,qrY+r*module,module+.025,module+.025));
        Text(dc,"Escanea el QR",exchangeX+16,qrY+exchange.QrSize+4,12,muted);
        // Code is genuine selectable PDF text, added by WritePdf (not outlined twice).
        TextRight(dc,$"Fecha creación del plano: {DateTime.Now:dd/MM/yyyy}",x+title.Width-16,y+titleHeight-23,12,muted);
    }

    static readonly string[] CrownRowNames={"Tipo","Paso p / módulo m","Ø rodillo d1 / alambre","Nº de dientes z","Ø primitivo d","Ø exterior da","Ø de fondo df","Ancho del diente"};
    static string[] CrownRows(Part part)=>part.Elements.Any(e=>ChainRows.Count(e)>1)?[..CrownRowNames[..^1],"Ancho total","Ancho de cada fila","Paso entre filas"]:CrownRowNames;
    static double TitleHeight(Part part,GeometryPrintBlock exchange)
    {
        int crowns=CrownLegend.Items(part).Count;return Math.Max(exchange.Height,crowns is >0 and <=3?86+CrownRows(part).Length*23:75+crowns*24);
    }
    static string CrownValue(AxialElement e,int row)
    {
        static string N(double v)=>v>0?v.ToString("0.##"):"—";
        return row switch
        {
            0=>e.Family=="gear"?"Engranaje":e.Family=="mesh"?"Banda metálica":$"Cadena {e.ChainCode}",
            1=>e.Family=="gear"?$"m {N(e.Module)}":N(e.Pitch),
            2=>e.Family=="gear"?"—":e.Family=="mesh"?N(e.MeshWire):N(e.RollerDiameter),
            3=>e.Teeth.ToString(),
            4=>N(DrawingMetrics.Pitch(e)),
            5=>N(DrawingMetrics.Outer(e)),
            6=>N(SectionProfile.Root(e)),
            7=>N(e.Width),
            8=>N(ChainRows.Width(e)),
            _=>N(ChainRows.Step(e))
        };
    }
    static void DrawControl(DrawingContext dc,FrameworkElement control,Rect target)
    {
        control.Width=target.Width;control.Height=target.Height;control.Measure(target.Size);control.Arrange(new Rect(new Point(0,0),target.Size));control.UpdateLayout();
        var drawing=VisualTreeHelper.GetDrawing(control)??throw new InvalidOperationException("La vista no produjo un dibujo vectorial.");
        dc.PushTransform(new TranslateTransform(target.X,target.Y));dc.DrawDrawing(drawing);dc.Pop();
    }
    static void DrawPrint(DrawingContext dc,Part part,CadModel model,string view,Rect target,bool cutSheet=false,double? scaleLimit=null)
    {
        var result=new PrintDrawing(part,model,view,target.Width,target.Height){KeyDepthInSection=cutSheet,ScaleLimit=scaleLimit}.Build();LastAudit.Add(result.Audit);
        dc.PushTransform(new TranslateTransform(target.X,target.Y));dc.DrawDrawing(result.Drawing);dc.Pop();
    }
    internal static void Panel(DrawingContext dc,Rect r,string title){var line=new Pen(Brush("#A8BECE"),1);dc.DrawRectangle(Brushes.White,line,r);dc.DrawRectangle(Brush("#EFF6FA"),null,new Rect(r.X,r.Y,r.Width,39));Text(dc,title,r.X+13,r.Y+10,14,Brush("#164E7A"),true);}
    internal static string Value(string value)=>string.IsNullOrWhiteSpace(value)?"-":value;
    internal static SolidColorBrush Brush(string hex)=>(SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
    internal static void Text(DrawingContext dc,string text,double x,double y,double size,Brush brush,bool bold=false){var ft=new FormattedText(text,CultureInfo.GetCultureInfo("es-ES"),FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),size,brush,1);dc.DrawText(ft,new Point(x,y));}
    static void Mono(DrawingContext dc,string text,double x,double y,double size,Brush brush){var ft=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Courier New"),size,brush,1);dc.DrawText(ft,new Point(x,y));}
    static void Wrapped(DrawingContext dc,string text,double x,double y,double width,double height,double size,Brush brush,bool bold=false)
    {
        var ft=new FormattedText(text,CultureInfo.GetCultureInfo("es-ES"),FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),size,brush,1){MaxTextWidth=width};
        if(ft.Height>Math.Max(size*1.5,height)){continuedMetadata=true;Text(dc,"Ficha completa en hojas siguientes",x,y,size,brush,bold);return;}
        dc.DrawText(ft,new Point(x,y));
    }
    static void H(DrawingContext dc,double x1,double y,double x2,double _,Pen p)=>dc.DrawLine(p,new Point(x1,y),new Point(x2,y));
    internal static void TextRight(DrawingContext dc,string text,double right,double y,double size,Brush brush,bool bold=false){var ft=new FormattedText(text,CultureInfo.GetCultureInfo("es-ES"),FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),size,brush,1);dc.DrawText(ft,new Point(right-ft.Width,y));}
    static void V(DrawingContext dc,double x,double y1,double _,double y2,Pen p)=>dc.DrawLine(p,new Point(x,y1),new Point(x,y2));

    static string AddCode(string vector,Part part)
    {
        var exchange=new GeometryPrintBlock(part);var result=new StringBuilder(vector);
        double titleHeight=TitleHeight(part,exchange),titleY=SheetHeight-48-titleHeight;
        double codeX=42+1150+exchange.CodeXOffset,codeY=titleY+exchange.CodeOffset;
        for(int i=0;i<exchange.Lines.Length;i++)result.Append(CodeText(exchange.Lines[i],codeX,codeY+i*GeometryPrintBlock.CodeLeading,GeometryPrintBlock.CodeFont));
        return result.ToString();
    }
    internal static string CodeText(string text,double x,double y,double font)
    {
        string F(double n)=>n.ToString("0.#########",CultureInfo.InvariantCulture);
        return $"BT /FCode {F(font*.5)} Tf 0.09 0.231 0.337 rg 1 0 0 1 {F(x*.5)} {F(595-(y+font)*595/SheetHeight)} Tm ({Escape(text)}) Tj ET\n";
    }
    internal static void WritePdf(string path,List<PdfPage> pages,List<PdfAttachment> attachments,string title,string subject)
    {
        // Numeración: 1 catálogo, 2 páginas, 3 letra, dos objetos por adjunto, ficha del documento, dos por hoja y las imágenes al final.
        int info=4+attachments.Count*2,first=info+1,nextImage=first+pages.Count*2;
        int Spec(PdfAttachment a)=>5+attachments.IndexOf(a)*2;
        string names=string.Join(" ",attachments.OrderBy(a=>a.Name,StringComparer.Ordinal).Select(a=>$"({a.Name}) {Spec(a)} 0 R"));
        var objects=new List<byte[]>
        {
            Ascii("<< /Type /Catalog /Pages 2 0 R"+(attachments.Count==0?"":$" /Names << /EmbeddedFiles << /Names [{names}] >> >> /AF [{string.Join(" ",attachments.Select(a=>$"{Spec(a)} 0 R"))}]")+" >>"),
            Ascii($"<< /Type /Pages /Kids [{string.Join(" ",Enumerable.Range(0,pages.Count).Select(i=>$"{first+i*2} 0 R"))}] /Count {pages.Count} >>"),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>")
        };
        foreach(var a in attachments)
        {
            objects.Add(Stream($"<< /Type /EmbeddedFile /Subtype /{a.Mime} /Length {a.Data.Length} /Params << /Size {a.Data.Length} >> >>",a.Data));
            objects.Add(Ascii($"<< /Type /Filespec /F ({a.Name}) /UF ({a.Name}){(a.Description is null?"":$" /Desc ({Escape(a.Description)})")} /AFRelationship /Data /EF << /F {objects.Count} 0 R /UF {objects.Count} 0 R >> >>"));
        }
        objects.Add(Ascii($"<< /Title ({Escape(title)}) /Author (Croquizador de Ejes y Pinones) /Subject ({Escape(subject)}) /Creator (Croquizador V{AppVersion.Current}) /CreationDate (D:{DateTime.Now:yyyyMMddHHmmss}) >>"));
        var images=new List<PdfImage>();
        for(int i=0;i<pages.Count;i++)
        {
            int page=first+i*2;var p=pages[i];string resources="/Font << /FCode 3 0 R >>";
            if(p.Alphas is { Count:>0 })resources+=" /ExtGState << "+string.Join(" ",p.Alphas.Select(k=>{string v=(k/1000.0).ToString("0.###",CultureInfo.InvariantCulture);return $"/A{k} << /Type /ExtGState /ca {v} /CA {v} >>";}))+" >>";
            if(p.Images is { Count:>0 }){int from=nextImage+images.Count;resources+=" /XObject << "+string.Join(" ",p.Images.Select((_,k)=>$"/Im{k+1} {from+k} 0 R"))+" >>";images.AddRange(p.Images);}
            objects.Add(Ascii($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 842 595] /Resources << {resources} >> /Contents {page+1} 0 R >>"));
            byte[] content=Ascii(p.Content+(p.Note is null?"":CodeText(p.Note,44,1149,12))+CodeText($"Hoja {i+1} de {pages.Count}",1460,1149,12));
            objects.Add(Stream($"<< /Length {content.Length} >>",content));
        }
        foreach(var image in images)objects.Add(Stream($"<< /Type /XObject /Subtype /Image /Width {image.Width} /Height {image.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {image.Jpeg.Length} >>",image.Jpeg));
        AtomicFile.Write(path,file=>
        {
            Write(file,Ascii("%PDF-1.7\n"));var offsets=new long[objects.Count+1];
            for(int i=0;i<objects.Count;i++){offsets[i+1]=file.Position;Write(file,Ascii($"{i+1} 0 obj\n"));Write(file,objects[i]);Write(file,Ascii("\nendobj\n"));}
            long xref=file.Position;Write(file,Ascii($"xref\n0 {objects.Count+1}\n0000000000 65535 f \n"));
            for(int i=1;i<offsets.Length;i++)Write(file,Ascii($"{offsets[i]:D10} 00000 n \n"));
            Write(file,Ascii($"trailer\n<< /Size {objects.Count+1} /Root 1 0 R /Info {info} 0 R >>\nstartxref\n{xref}\n%%EOF"));
        });
    }
    static byte[] Stream(string dictionary,byte[] data){using var ms=new MemoryStream();Write(ms,Ascii(dictionary+"\nstream\n"));Write(ms,data);Write(ms,Ascii("\nendstream"));return ms.ToArray();}
    static byte[] Ascii(string value)=>Encoding.Latin1.GetBytes(value);
    static string Escape(string value)=>value.Replace("\\","\\\\").Replace("(","\\(").Replace(")","\\)").Replace("ñ","n").Replace("Ñ","N");
    static void Write(System.IO.Stream stream,byte[] data)=>stream.Write(data,0,data.Length);
}

/// <summary>Una hoja ya convertida, con lo que usa además de trazos y la nota del pie.</summary>
internal sealed record PdfPage(string Content,IReadOnlyList<PdfImage>? Images=null,IReadOnlyCollection<int>? Alphas=null,string? Note=null);
internal sealed record PdfAttachment(string Name,string Mime,byte[] Data,string? Description);
public sealed record PdfImage(byte[] Jpeg,int Width,int Height)
{
    public static PdfImage From(BitmapSource source)
    {
        var rgb=new FormatConvertedBitmap(source,PixelFormats.Bgr24,null,0);var encoder=new JpegBitmapEncoder{QualityLevel=88};encoder.Frames.Add(BitmapFrame.Create(rgb));
        using var stream=new MemoryStream();encoder.Save(stream);return new(stream.ToArray(),rgb.PixelWidth,rgb.PixelHeight);
    }
}

static class PdfPartExtensions
{
    public static string NameOrFallback(this Part part)=>string.IsNullOrWhiteSpace(part.Name)?(part.DocumentType=="shaft"?"Eje sin nombre":"Piñón sin nombre"):part.Name;
}



