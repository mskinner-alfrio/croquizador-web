using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CroquizadorWpf;

// Foto de fondo del conjunto: añadir, ocultar, opacidad, recortar, mover y poner a escala.
public partial class AssemblyEditor
{
    /// <summary>Carpeta de fotos de la aplicación; se consulta cada vez porque puede cambiar en Configuración.</summary>
    public Func<PhotoStorage?> PhotoSource { get; set; }=()=>null;
    PhotoTool photoTool;
    AssemblyPhoto? photoBefore;
    string? photoNotice;

    static string? DroppedPhoto(DragEventArgs e)=>e.Data.GetData(DataFormats.FileDrop) is string[] { Length:1 } f&&Path.GetExtension(f[0]).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".bmp"?f[0]:null;

    void AddPhoto_Click(object sender,RoutedEventArgs e)
    {
        var dialog=new Microsoft.Win32.OpenFileDialog{Title="Foto de fondo del conjunto",Filter="Imágenes|*.jpg;*.jpeg;*.png;*.bmp"};
        if(dialog.ShowDialog(Owner)==true)SetPhoto(dialog.FileName);
    }

    public void SetPhoto(string file)
    {
        try
        {
            if(SketchCanvas.ChainMode)ExitChainMode();EndPhotoTool(true);
            if(PhotoSource() is not { } photos)throw new InvalidOperationException("La carpeta de fotos no está disponible. Revisa Configuración.");
            var image=AssemblyPhotoLoader.Load(file);string reference=photos.Import(file);
            doc.Photo=new AssemblyPhoto{Path=reference,Opacity=doc.Photo?.Opacity??0.6};SketchCanvas.SetPhotoImage(image);SketchCanvas.PlaceNewPhoto();
            photoNotice="Foto añadida. Con «Recortar» dejas solo la zona de los piñones; con la barra «Tamaño foto» la agrandas hasta que case, y con «Mover» la cuadras con el croquis.";
            UpdatePhotoUi();
        }
        catch(Exception ex){AppNoticeWindow.Show(Owner,"No se pudo usar la fotografía",ex.Message,true);}
    }

    void LoadPhoto()
    {
        SketchCanvas.SetPhotoImage(null);
        if(doc.Photo is { } photo)
        {
            try{string path=PhotoSource()?.Resolve(photo.Path)??photo.Path;SketchCanvas.SetPhotoImage(AssemblyPhotoLoader.Load(path));}
            catch(Exception ex){photoNotice=ex is FileNotFoundException or DirectoryNotFoundException?"No se encuentra la foto de fondo en la carpeta de fotos. El croquis está completo; puedes quitarla y volver a ponerla.":"No se pudo abrir la foto de fondo: "+ex.Message;}
        }
        UpdatePhotoUi();
    }

    void UpdatePhotoUi()
    {
        bool has=doc.Photo is not null,usable=has&&SketchCanvas.PhotoImage is not null,editing=photoTool!=PhotoTool.None;
        MainBar.Visibility=editing?Visibility.Collapsed:Visibility.Visible;PhotoBar.Visibility=editing?Visibility.Visible:Visibility.Collapsed;
        AddPhotoButton.Visibility=has?Visibility.Collapsed:Visibility.Visible;PhotoTools.Visibility=has?Visibility.Visible:Visibility.Collapsed;
        if(doc.Photo is { } p)
        {
            bool old=binding;binding=true;OpacitySlider.Value=p.Opacity*100;binding=old;OpacityText.Text=$"{p.Opacity*100:0} %";
            TogglePhotoButton.Content=p.Visible?"Ocultar":"Mostrar";TogglePhotoButton.Tag=p.Visible?"\uED1A":"\uE7B3";
            SyncPhotoSize();PhotoSizeSlider.IsEnabled=usable&&p.Visible;OpacitySlider.IsEnabled=usable&&p.Visible;foreach(var b in new[]{TogglePhotoButton,CropPhotoButton,MovePhotoButton,CalibratePhotoButton})b.IsEnabled=usable;
        }
        if(editing)
        {
            (PhotoBarIcon.Text,PhotoBarTitle.Text)=photoTool switch{PhotoTool.Crop=>("\uE7A8","Recortar la foto"),PhotoTool.Move=>("\uE7C2","Mover la foto"),_=>("\uED5E","Poner la foto a escala")};
            MoveFields.Visibility=CalibratePhotoButton.Visibility=photoTool==PhotoTool.Move?Visibility.Visible:Visibility.Collapsed;
            CalibrateFields.Visibility=photoTool==PhotoTool.Calibrate?Visibility.Visible:Visibility.Collapsed;FullPhotoButton.Visibility=photoTool==PhotoTool.Crop?Visibility.Visible:Visibility.Collapsed;
            PhotoApplyButton.Content=photoTool switch{PhotoTool.Crop=>"Recortar",PhotoTool.Move=>"Listo",_=>"Aplicar escala"};
        }
        UpdateCalibration();SketchCanvas.Refresh();
    }

    void StartPhotoTool(PhotoTool tool)
    {
        if(doc.Photo is null||SketchCanvas.PhotoImage is null)return;
        EndPhotoTool(true);photoBefore=doc.Photo.Copy();doc.Photo.Visible=true;photoTool=tool;photoNotice=null;CalibrateBox.Text="";
        SketchCanvas.SetPhotoTool(tool);UpdatePhotoUi();SketchCanvas.Focus();
    }

    /// <summary>Sale de recortar, mover o escala. Si no se acepta, la foto vuelve a como estaba.</summary>
    void EndPhotoTool(bool accept)
    {
        if(photoTool==PhotoTool.None)return;
        if(!accept&&photoBefore is not null)doc.Photo=photoBefore;
        photoTool=PhotoTool.None;photoBefore=null;SketchCanvas.SetPhotoTool(PhotoTool.None);UpdatePhotoUi();
    }

    void PhotoApply()
    {
        if(photoTool==PhotoTool.Calibrate)
        {
            if(!CalibrationReady(out double mm)){UpdateHint();return;}
            if(!SketchCanvas.ApplyCalibration(mm)){photoNotice="Con esa medida la foto quedaría demasiado grande o demasiado pequeña. Revisa los puntos y los milímetros.";UpdateHint();return;}
            EndPhotoTool(true);photoNotice="Foto a escala. Ahora arrastra cada piñón sobre el suyo, o usa «Mover» para cuadrar la foto con los que ya tienes.";UpdateHint();SketchCanvas.FitAll();return;
        }
        EndPhotoTool(true);
    }

    bool CalibrationReady(out double mm){mm=0;return SketchCanvas.CalibrationDistance>1e-6&&NumericInput.TryParse(CalibrateBox.Text,out mm)&&mm>0;}

    void UpdateCalibration(){PhotoApplyButton.IsEnabled=photoTool!=PhotoTool.Calibrate||CalibrationReady(out _);UpdateHint();}

    string? PhotoHint()=>photoNotice??(photoTool switch
    {
        PhotoTool.Crop=>"Arrastra los bordes o las esquinas hasta dejar solo la zona de los piñones. Arrastrando por dentro mueves el recorte. La foto original no se toca: puedes cambiarlo cuando quieras.",
        PhotoTool.Move=>"Arrastra la foto para moverla y usa la barra «Tamaño foto» o las esquinas para agrandarla o reducirla. Los piñones no se mueven.",
        PhotoTool.Calibrate=>SketchCanvas.CalibrationA is null?"Pulsa en la foto el primer punto de algo que sepas cuánto mide: por ejemplo, un lado del diámetro exterior de un piñón."
            :SketchCanvas.CalibrationB is null?"Ahora pulsa el segundo punto: el otro lado."
            :"Escribe cuántos milímetros hay de verdad entre los dos puntos y pulsa «Aplicar escala». Puedes arrastrar los puntos para afinarlos.",
        _=>null
    });

    void OpacitySlider_Changed(object sender,RoutedPropertyChangedEventArgs<double> e){if(binding||doc.Photo is null||OpacityText is null)return;doc.Photo.Opacity=Math.Round(e.NewValue/100,2);OpacityText.Text=$"{e.NewValue:0} %";SketchCanvas.Refresh();}
    void SyncPhotoSize()
    {
        if(doc.Photo is not { } p)return;
        double ratio=p.BaseWidth>0?p.Width/p.BaseWidth:0;
        if(ratio is <1/AssemblyPhotoGeometry.MaxRatio or >AssemblyPhotoGeometry.MaxRatio){p.BaseWidth=p.Width;ratio=1;}
        bool old=binding;binding=true;PhotoSizeSlider.Value=Math.Log(ratio);binding=old;PhotoSizeText.Text=$"{ratio*100:0} %";
    }

    void PhotoSizeSlider_Changed(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(binding||doc.Photo is not { } p||PhotoSizeText is null)return;
        SketchCanvas.ResizePhoto(p.BaseWidth*Math.Exp(e.NewValue));PhotoSizeText.Text=$"{p.Width/p.BaseWidth*100:0} %";
    }
    void PhotoSizeSlider_Wheel(object sender,MouseWheelEventArgs e){if(sender is Slider s)s.Value+=e.Delta>0?.005:-.005;e.Handled=true;}

    void TogglePhoto_Click(object sender,RoutedEventArgs e){if(doc.Photo is null)return;doc.Photo.Visible=!doc.Photo.Visible;photoNotice=null;UpdatePhotoUi();}
    void CropPhoto_Click(object sender,RoutedEventArgs e)=>StartPhotoTool(PhotoTool.Crop);
    void MovePhoto_Click(object sender,RoutedEventArgs e)=>StartPhotoTool(PhotoTool.Move);
    void CalibratePhoto_Click(object sender,RoutedEventArgs e)=>StartPhotoTool(PhotoTool.Calibrate);
    void PhotoApply_Click(object sender,RoutedEventArgs e)=>PhotoApply();
    void PhotoCancel_Click(object sender,RoutedEventArgs e){photoNotice=null;EndPhotoTool(false);}
    void FullPhoto_Click(object sender,RoutedEventArgs e){if(doc.Photo is not { } p)return;p.CropX=p.CropY=0;p.CropW=p.CropH=1;SketchCanvas.Refresh();}
    void CalibrateBox_Changed(object sender,TextChangedEventArgs e){if(photoTool==PhotoTool.Calibrate){photoNotice=null;UpdateCalibration();}}
    void CalibrateBox_KeyDown(object sender,KeyEventArgs e){if(e.Key==Key.Enter){PhotoApply();e.Handled=true;}else if(e.Key==Key.Escape){photoNotice=null;EndPhotoTool(false);e.Handled=true;}}

    void RemovePhoto_Click(object sender,RoutedEventArgs e)
    {
        if(AppNoticeWindow.Ask(Owner,"Quitar la foto de fondo","Se quitará la foto de este conjunto, con su recorte y su escala. Los piñones y las cadenas no cambian.","Quitar foto",null,"Cancelar")!=EditDecision.Save)return;
        doc.Photo=null;photoNotice=null;SketchCanvas.SetPhotoImage(null);UpdatePhotoUi();
    }
}