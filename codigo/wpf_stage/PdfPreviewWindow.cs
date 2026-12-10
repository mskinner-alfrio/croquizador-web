using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace CroquizadorWpf;

/// <summary>Vista previa del plano antes de guardarlo o imprimirlo.
/// Muestra el PDF real ya generado (en una carpeta temporal); guardar solo copia ese archivo.</summary>
public sealed class PdfPreviewWindow : Window
{
    readonly string tempPdf, suggestedName, initialFolder;
    readonly StackPanel pages=new(){Margin=new Thickness(24,18,24,24)};
    readonly TextBlock status=new(){Foreground=new SolidColorBrush(Color.FromRgb(96,120,140)),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,14,0)};
    readonly List<BitmapSource> printImages=[];
    readonly string heading,savedNote;
    public string? SavedPath { get; private set; }

    public PdfPreviewWindow(Part part,string tempPdf,string suggestedName,string initialFolder)
        :this($"{part.Code} · {part.NameOrFallback()}","El PDF incluye el modelo paramétrico y una isométrica derivada del sólido 3D.",tempPdf,suggestedName,initialFolder){ }

    public PdfPreviewWindow(string heading,string savedNote,string tempPdf,string suggestedName,string initialFolder)
    {
        this.heading=heading;this.savedNote=savedNote;this.tempPdf=tempPdf;this.suggestedName=suggestedName;this.initialFolder=initialFolder;
        Title=$"{heading} - Vista previa del plano · V{AppVersion.Current}";Width=1280;Height=860;MinWidth=760;MinHeight=520;
        Background=new SolidColorBrush(Color.FromRgb(234,242,247));WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var dock=new DockPanel();Content=dock;
        var header=new Border{Background=new SolidColorBrush(Color.FromRgb(22,78,122)),Padding=new Thickness(18,12,18,12)};
        header.Child=new TextBlock{Text=$"{heading} — vista previa del plano",FontSize=20,Foreground=Brushes.White};
        DockPanel.SetDock(header,Dock.Top);dock.Children.Add(header);
        var bar=new DockPanel{Margin=new Thickness(18,10,18,12),LastChildFill=false};
        var save=new Button{Content="Guardar PDF…",Padding=new Thickness(16,6,16,6),Margin=new Thickness(6,0,0,0),FontWeight=FontWeights.SemiBold,Background=new SolidColorBrush(Color.FromRgb(22,136,212)),Foreground=Brushes.White,BorderBrush=new SolidColorBrush(Color.FromRgb(22,136,212))};
        var print=new Button{Content="Imprimir…",Padding=new Thickness(16,6,16,6),Margin=new Thickness(6,0,0,0)};
        var close=new Button{Content="Cerrar",Padding=new Thickness(16,6,16,6),Margin=new Thickness(6,0,0,0)};
        save.Click+=(_,_)=>Save();print.Click+=(_,_)=>Print();close.Click+=(_,_)=>Close();
        foreach(var b in new[]{close,print,save}){DockPanel.SetDock(b,Dock.Right);bar.Children.Add(b);}
        DockPanel.SetDock(status,Dock.Left);bar.Children.Add(status);
        var footer=new Border{Background=Brushes.White,BorderBrush=new SolidColorBrush(Color.FromRgb(209,224,234)),BorderThickness=new Thickness(0,1,0,0),Child=bar};
        DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
        dock.Children.Add(new ScrollViewer{Content=pages,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        status.Text="Preparando la vista previa…";
        Loaded+=async(_,_)=>await LoadPages();
        Closed+=(_,_)=>{try{File.Delete(tempPdf);}catch{}};
    }

    async Task LoadPages()
    {
        try
        {
            var file=await Windows.Storage.StorageFile.GetFileFromPathAsync(tempPdf);
            var doc=await Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file);
            for(uint i=0;i<doc.PageCount;i++)
            {
                using var page=doc.GetPage(i);
                // Pantalla: ancho fijo nítido; impresión: unos 200 ppp sobre A4 apaisado.
                var screen=await Render(page,2000);var paper=await Render(page,2339);printImages.Add(paper);
                var image=new Image{Source=screen,Stretch=Stretch.Uniform,SnapsToDevicePixels=true};RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
                pages.Children.Add(new Border{Background=Brushes.White,BorderBrush=new SolidColorBrush(Color.FromRgb(196,213,226)),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,18),MaxWidth=1600,Child=image,
                    Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=10,ShadowDepth=2,Opacity=.18}});
            }
            status.Text=doc.PageCount==1?"1 hoja · A4 apaisado":$"{doc.PageCount} hojas · A4 apaisado";
        }
        catch(Exception ex){status.Text="No se pudo mostrar la vista previa. Puedes guardarlo igualmente.";pages.Children.Add(new TextBlock{Text=ex.Message,Foreground=Brushes.Firebrick,TextWrapping=TextWrapping.Wrap});}
    }

    static async Task<BitmapSource> Render(Windows.Data.Pdf.PdfPage page,uint width)
    {
        using var stream=new Windows.Storage.Streams.InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(stream,new Windows.Data.Pdf.PdfPageRenderOptions{DestinationWidth=width});
        var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=stream.AsStreamForRead();bitmap.EndInit();bitmap.Freeze();
        return bitmap;
    }

    void Save()
    {
        var dialog=new SaveFileDialog{Filter="Documento PDF|*.pdf",FileName=suggestedName,DefaultExt=".pdf",AddExtension=true,OverwritePrompt=true,Title="Guardar plano PDF",InitialDirectory=initialFolder};
        if(dialog.ShowDialog(this)!=true)return;
        try{File.Copy(tempPdf,dialog.FileName,true);SavedPath=dialog.FileName;status.Text="Guardado en "+dialog.FileName;
            AppNoticeWindow.Show(this,"Plano guardado",$"{heading}\n\n{dialog.FileName}\n\n{savedNote}",pdfPath:dialog.FileName);}
        catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo guardar el PDF",ex.Message,true);}
    }

    void Print()
    {
        if(printImages.Count==0)return;
        var dialog=new PrintDialog();
        if(dialog.PrintTicket is not null)dialog.PrintTicket.PageOrientation=System.Printing.PageOrientation.Landscape;
        if(dialog.ShowDialog()!=true)return;
        var size=new Size(dialog.PrintableAreaWidth,dialog.PrintableAreaHeight);bool landscape=size.Width>=size.Height;
        var document=new FixedDocument();document.DocumentPaginator.PageSize=size;
        foreach(var bitmap in printImages)
        {
            var page=new FixedPage{Width=size.Width,Height=size.Height};
            var image=new Image{Source=bitmap,Stretch=Stretch.Uniform,Width=landscape?size.Width:size.Height,Height=landscape?size.Height:size.Width};
            // Si el controlador no admite apaisado, se gira la hoja para que salga completa.
            if(!landscape){image.LayoutTransform=new RotateTransform(90);}
            page.Children.Add(image);var content=new PageContent();((System.Windows.Markup.IAddChild)content).AddChild(page);document.Pages.Add(content);
        }
        try{dialog.PrintDocument(document.DocumentPaginator,heading);status.Text="Enviado a la impresora.";}
        catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo imprimir",ex.Message,true);}
    }
}
