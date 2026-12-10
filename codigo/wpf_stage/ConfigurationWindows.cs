using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace CroquizadorWpf;

public abstract class StyledDialog : Window
{
    protected readonly StackPanel Body=new(){Margin=new Thickness(24,20,24,22)};
    protected readonly Brush Navy=new SolidColorBrush(Color.FromRgb(22,78,122));
    protected StyledDialog(string title,double width)
    {
        Title=title;Width=width;SizeToContent=SizeToContent.Height;MaxHeight=900;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var border=new Border{Background=Brushes.White,BorderBrush=new SolidColorBrush(Color.FromRgb(156,190,212)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),ClipToBounds=true};var content=new StackPanel();border.Child=content;Content=border;
        var header=new DockPanel{Background=Navy};var close=new Button{Content="×",Width=32,FontSize=20,Padding=new Thickness(0),Margin=new Thickness(0,9,12,9),IsCancel=true};close.Click+=(_,_)=>Close();DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);header.Children.Add(new TextBlock{Text=title,Foreground=Brushes.White,FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(22,16,12,16)});header.MouseLeftButtonDown+=(_,e)=>{if(e.Source is not Button&&e.LeftButton==MouseButtonState.Pressed)DragMove();};content.Children.Add(header);content.Children.Add(Body);
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){Close();e.Handled=true;}};
    }
    protected TextBlock Note(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.FromRgb(73,105,129)),FontSize=14,LineHeight=21,Margin=new Thickness(0,0,0,16)};
    protected TextBlock Heading(string text)=>new(){Text=text,Foreground=Navy,FontSize=15,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,5,0,5)};
    protected Button Action(string text,bool primary=false)=>new(){Content=text,Padding=new Thickness(17,8,17,8),Background=primary?Navy:Brushes.White,Foreground=primary?Brushes.White:Navy,BorderBrush=primary?Navy:new SolidColorBrush(Color.FromRgb(159,195,223))};
}

public sealed class SettingsWindow : StyledDialog
{
    readonly DataStorageService storage;
    readonly TextBox root=new(),catalog=new(),photos=new(),plans=new(),backups=new();
    public bool Applied { get; private set; }
    public SettingsWindow(DataStorageService storage):base("Configuración · carpetas de datos",760)
    {
        this.storage=storage;Body.Children.Add(Note("El catálogo guarda las piezas completas. Las fotografías, planos y copias de seguridad se organizan en las carpetas indicadas. Cambiar rutas copia los datos; los originales se conservan."));
        AddPath("Carpeta principal",root,true);var defaults=Action("Organizar las carpetas dentro de la principal");defaults.HorizontalAlignment=HorizontalAlignment.Left;defaults.Margin=new Thickness(0,0,0,12);defaults.Click+=(_,_)=>{try{SetPaths(StoragePaths.Under(Path.GetFullPath(root.Text)));}catch(Exception ex){AppNoticeWindow.Show(this,"Ruta no válida",ex.Message,true);}};Body.Children.Add(defaults);
        AddPath("Catálogo y piezas paramétricas · documents.json",catalog);AddPath("Fotografías de las piezas",photos);AddPath("Planos PDF · carpeta inicial del selector",plans);AddPath("Copias de seguridad del catálogo",backups);SetPaths(storage.Paths);
        var restore=Action("Restaurar una copia de seguridad…");restore.HorizontalAlignment=HorizontalAlignment.Left;restore.Margin=new Thickness(0,0,0,10);
        restore.Click+=(_,_)=>{var dialog=new RestoreBackupWindow(storage.Store()){Owner=this};if(dialog.ShowDialog()==true)AppNoticeWindow.Show(this,"Catálogo restaurado","Se han recuperado las piezas. El catálogo anterior queda en una copia de seguridad y los códigos no se reutilizan.");};Body.Children.Add(restore);
        Body.Children.Add(Note($"Se conservan las últimas {CatalogStore.BackupLimit} copias automáticas. Las anteriores se envían a la Papelera. Las fotografías y las copias de migración no se eliminan."));
        Body.Children.Add(Note("Si seleccionas otra carpeta de catálogo, debe estar vacía: no se sustituye un catálogo ajeno. Los planos anteriores permanecen donde se guardaron."));
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};var cancel=Action("Cancelar");cancel.IsCancel=true;cancel.Click+=(_,_)=>Close();actions.Children.Add(cancel);var apply=Action("Guardar configuración",true);apply.IsDefault=true;apply.Click+=(_,_)=>Apply();actions.Children.Add(apply);Body.Children.Add(actions);
    }
    void AddPath(string title,TextBox box,bool isRoot=false)
    {
        Body.Children.Add(Heading(title));var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});box.ToolTip="Ruta absoluta de la carpeta";box.TextChanged+=(_,_)=>box.ToolTip=box.Text;box.MinWidth=0;row.Children.Add(box);var browse=Action("Elegir…");browse.Margin=new Thickness(10,3,0,7);browse.Click+=(_,_)=>{var picker=new OpenFolderDialog{Title=title,Multiselect=false};if(Directory.Exists(box.Text))picker.InitialDirectory=box.Text;if(picker.ShowDialog(this)==true){box.Text=picker.FolderName;if(isRoot)SetPaths(StoragePaths.Under(picker.FolderName));}};Grid.SetColumn(browse,1);row.Children.Add(browse);Body.Children.Add(row);
    }
    void SetPaths(StoragePaths p){root.Text=p.Root;catalog.Text=p.Catalog;photos.Text=p.Photos;plans.Text=p.Plans;backups.Text=p.Backups;}
    public void Apply()
    {
        try{storage.ChangePaths(new StoragePaths{Root=root.Text,Catalog=catalog.Text,Photos=photos.Text,Plans=plans.Text,Backups=backups.Text});Applied=true;DialogResult=true;}
        catch(Exception ex){AppNoticeWindow.Show(this,"No se pudieron guardar las rutas",ex.Message,true);}
    }
}

public sealed class RestoreBackupWindow : StyledDialog
{
    public RestoreBackupWindow(CatalogStore store):base("Restaurar catálogo",700)
    {
        Body.Children.Add(Note("Selecciona una copia. Antes de restaurar se guarda el catálogo actual. Las fotos se mantienen y la numeración nunca retrocede."));
        var list=new ListBox{Height=330,Margin=new Thickness(0,8,0,18)};
        foreach(string file in store.ListRestorePoints())list.Items.Add(new ListBoxItem{Content=$"{File.GetLastWriteTime(file):dd/MM/yyyy HH:mm:ss}  ·  {Path.GetFileName(file)}",Tag=file,Padding=new Thickness(8)});
        Body.Children.Add(list);var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=Action("Cancelar");cancel.IsCancel=true;cancel.Click+=(_,_)=>Close();actions.Children.Add(cancel);
        var restore=Action("Restaurar copia",true);restore.Click+=(_,_)=>
        {
            if(list.SelectedItem is not ListBoxItem item)return;
            if(AppNoticeWindow.Ask(this,"Confirmar restauración","Las piezas del catálogo serán sustituidas por las de esta copia. Se conservará una copia del estado actual.","Restaurar",null)!=EditDecision.Save)return;
            try{store.RestoreBackup((string)item.Tag);DialogResult=true;}catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo restaurar",ex.Message,true);}
        };actions.Children.Add(restore);Body.Children.Add(actions);
    }
}

public sealed class ImportCodeWindow : StyledDialog
{
    public TextBox CodeInput { get; }=new(){Height=175,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontFamily=new FontFamily("Consolas"),FontSize=13,VerticalContentAlignment=VerticalAlignment.Top};
    readonly string expectedType;
    public Part? Imported { get; private set; }
    public ImportCodeWindow(string expectedType,Part current):base("Importar pieza con código",690)
    {
        this.expectedType=expectedType;Body.Children.Add(Heading(expectedType=="shaft"?"Reconstruir un eje":"Reconstruir un piñón"));Body.Children.Add(Note("Copia el código CEP1–CEP5 completo del plano y pégalo aquí. Se recupera únicamente la geometría: la ficha queda vacía y se asigna un código local nuevo. No requiere internet."));Body.Children.Add(CodeInput);
        Body.Children.Add(Note("Se admiten saltos de línea al copiar del PDF. No incluyas el título ni otros textos. La pieza importada no se guarda hasta que pulses Guardar."));
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};var copy=Action("Copiar código de esta pieza");copy.Click+=(_,_)=>{try{Clipboard.SetText(GeometryCode.Encode(current));AppNoticeWindow.Show(this,"Código copiado","Puedes pegarlo en otro Croquizador compatible. Contiene únicamente la geometría.");}catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo copiar",ex.Message,true);}};actions.Children.Add(copy);var cancel=Action("Cancelar");cancel.IsCancel=true;cancel.Click+=(_,_)=>Close();actions.Children.Add(cancel);var import=Action("Reconstruir pieza",true);import.IsDefault=true;import.Click+=(_,_)=>Reconstruct();actions.Children.Add(import);Body.Children.Add(actions);Loaded+=(_,_)=>CodeInput.Focus();
    }
    public void Reconstruct()
    {
        try{var imported=GeometryCode.Decode(CodeInput.Text);if(imported.DocumentType!=expectedType)throw new InvalidDataException(imported.DocumentType=="shaft"?"Este código corresponde a un eje. Abre el editor de ejes para importarlo.":"Este código corresponde a un piñón. Abre el editor de piñones para importarlo.");Imported=imported;DialogResult=true;}
        catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo reconstruir la pieza",ex.Message,true);}
    }
}
