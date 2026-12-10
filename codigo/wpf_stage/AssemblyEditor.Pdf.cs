using System.IO;
using System.Windows;

namespace CroquizadorWpf;

// PDF del conjunto: elegir opciones, generarlo en una carpeta temporal y enseñarlo antes de guardar o imprimir.
public partial class AssemblyEditor
{
    /// <summary>Carpeta inicial para guardar planos.</summary>
    public Func<string> PlansFolder { get; set; }=()=>"";

    void Pdf_Click(object sender,RoutedEventArgs e)
    {
        if(SketchCanvas.ChainMode){AppNoticeWindow.Show(Owner,"Cadena sin terminar","Termina la cadena que estás trazando, o cancélala, antes de generar el PDF.");return;}
        EndPhotoTool(true);Pull();
        if(doc.Nodes.Count==0){AppNoticeWindow.Show(Owner,"Conjunto vacío","Coloca al menos un piñón o un tensor en el croquis para generar su plano.");return;}
        PdfOptions().ShowDialog();
    }

    AssemblyPdfWindow PdfOptions()=>new($"{doc.Code} · {doc.CatalogName}",SketchCanvas.PhotoImage is not null&&doc.Photo is not null,AssemblyPdfService.Parts(doc,ResolvePart),GeneratePdf,AssemblyMotion.Solve(doc,ResolvePart) is not null){Owner=Owner};

    async Task<bool> GeneratePdf(AssemblyPdfRequest request,Action<string> progress)
    {
        string folder=Path.Combine(Path.GetTempPath(),"CroquizadorPdf"),temp=Path.Combine(folder,Guid.NewGuid().ToString("N")[..10]+".pdf");
        try
        {
            Directory.CreateDirectory(folder);
            var problems=await AssemblyPdfService.Export(doc,ResolvePart,SketchCanvas.PhotoImage,request,temp,progress);
            if(problems.Count>0)AppNoticeWindow.Show(Owner,"Faltan planos en el PDF","No se ha podido adjuntar el plano de estas piezas; el resto está completo:\n\n"+string.Join("\n",problems),true);
            string safe=string.Join("_",(string.IsNullOrWhiteSpace(doc.Name)?doc.Code:$"{doc.Code} {doc.Name}").Split(Path.GetInvalidFileNameChars(),StringSplitOptions.RemoveEmptyEntries));
            new PdfPreviewWindow($"{doc.Code} · {doc.CatalogName}","El PDF lleva el plano del conjunto"+(request.Attached.Count>problems.Count?" y, detrás, los planos de sus piñones.":"."),temp,$"{safe}.pdf",PlansFolder()){Owner=Owner}.Show();
            return true;
        }
        catch(Exception ex){try{File.Delete(temp);}catch{}AppNoticeWindow.Show(Owner,"Error al generar PDF",$"No se pudo generar el PDF.\n\n{ex.Message}",true);return false;}
    }
}
