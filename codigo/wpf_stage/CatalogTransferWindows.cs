using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;

namespace CroquizadorWpf;

public sealed record ImportOption(ImportChoice Choice,string Label){public override string ToString()=>Label;}
public sealed class ExportCatalogWindow:StyledDialog
{
    readonly ListBox list;
    public IReadOnlyList<Part>? Selection { get; private set; }
    /// <summary>Conjuntos elegidos; sus piñones van siempre con ellos aunque no estén marcados en la lista.</summary>
    public IReadOnlyList<SprocketAssembly> Assemblies { get; private set; }=[];
    public ExportCatalogWindow(IReadOnlyList<Part> docs,IReadOnlyList<SprocketAssembly>? sets=null):base("Exportar catálogo · piezas y fotografías",760)
    {
        MaxHeight=SystemParameters.WorkArea.Height-30;
        Body.Children.Add(Note("El archivo .cecatalogo conserva las piezas completamente editables, su ficha y fotografías, y los conjuntos de piñones con su foto de fondo. Puedes enviarlo a otro PC o al móvil. No sincroniza ni elimina nada."));
        var commands=new StackPanel{Orientation=Orientation.Horizontal};var all=Action("Seleccionar todas");var none=Action("Quitar selección");commands.Children.Add(all);commands.Children.Add(none);Body.Children.Add(commands);
        list=new ListBox{ItemsSource=docs,SelectionMode=SelectionMode.Extended,Height=Math.Min(sets is { Count:>0 }?300:370,SystemParameters.WorkArea.Height-(sets is { Count:>0 }?560:360)),Margin=new Thickness(0,10,0,10),ItemTemplate=PartTemplate()};
        all.Click+=(_,_)=>list.SelectAll();none.Click+=(_,_)=>list.UnselectAll();list.SelectAll();Body.Children.Add(list);
        var count=Note("");Body.Children.Add(count);
        var boxes=new List<(CheckBox Box,SprocketAssembly Set)>();
        IReadOnlyList<SprocketAssembly> Chosen()=>boxes.Where(b=>b.Box.IsChecked==true).Select(b=>b.Set).ToList();
        List<Part> Parts(){var chosen=Chosen();return docs.Where(p=>list.SelectedItems.Contains(p)||chosen.Any(a=>AssemblyTransfer.PartsOf(a,[p]).Any())).ToList();}
        void Update(){int all=Parts().Count,extra=all-list.SelectedItems.Count;count.Text=$"{list.SelectedItems.Count} de {docs.Count} piezas seleccionadas"+(extra>0?$", y {extra} más que van con sus conjuntos":"")+". Usa Ctrl/clic o Mayús para cambiar la selección.";}
        if(sets is { Count:>0 })
        {
            Body.Children.Add(Heading("Conjuntos de piñones"));var panel=new StackPanel{Margin=new Thickness(12,4,12,4)};
            foreach(var a in sets.OrderBy(a=>a.Code,StringComparer.OrdinalIgnoreCase)){var box=new CheckBox{Content=$"{a.Code} · {a.CatalogName}   ({a.CatalogMeta})",IsChecked=true,Margin=new Thickness(0,5,0,5),VerticalContentAlignment=VerticalAlignment.Center};box.Click+=(_,_)=>Update();boxes.Add((box,a));panel.Children.Add(box);}
            Body.Children.Add(new Border{Background=new SolidColorBrush(Color.FromRgb(246,250,253)),BorderBrush=new SolidColorBrush(Color.FromRgb(211,226,236)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Margin=new Thickness(0,4,0,14),Child=new ScrollViewer{MaxHeight=130,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=panel}});
        }
        list.SelectionChanged+=(_,_)=>Update();Update();
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};var cancel=Action("Cancelar");var export=Action("Elegir archivo y exportar",true);cancel.Click+=(_,_)=>Close();export.Click+=(_,_)=>{var parts=Parts();if(parts.Count==0&&Chosen().Count==0){AppNoticeWindow.Show(this,"Selecciona piezas","Selecciona al menos una pieza o un conjunto para exportar.",true);return;}Selection=parts;Assemblies=Chosen();DialogResult=true;};buttons.Children.Add(cancel);buttons.Children.Add(export);Body.Children.Add(buttons);
    }
    static DataTemplate PartTemplate()
    {
        var panel=new FrameworkElementFactory(typeof(StackPanel));panel.SetValue(FrameworkElement.MarginProperty,new Thickness(8));
        foreach(var property in new[]{"Code","CatalogName","CatalogSummary"}){var t=new FrameworkElementFactory(typeof(TextBlock));t.SetBinding(TextBlock.TextProperty,new Binding(property));t.SetValue(TextBlock.ForegroundProperty,new SolidColorBrush(Color.FromRgb(22,78,122)));t.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);panel.AppendChild(t);}return new DataTemplate{VisualTree=panel};
    }
}
public sealed class ImportCatalogWindow:StyledDialog
{
    public CatalogImportPlan Plan { get; }
    public ImportCatalogWindow(CatalogImportPlan plan):base("Importar catálogo · revisión previa",860)
    {
        Plan=plan;MaxHeight=SystemParameters.WorkArea.Height-30;
        Body.Children.Add(Note($"Origen: {plan.Package.Manifest.Origin} · {plan.Rows.Count} piezas{(plan.AssemblyRows.Count==0?"":$" · {plan.AssemblyRows.Count} conjunto{(plan.AssemblyRows.Count==1?"":"s")}")} · {plan.Package.Photos.Count} fotografías. Revisa los conflictos antes de importar. Se guardará una copia del catálogo actual."));
        Body.Children.Add(Note("Conservar ambas asigna un código nuevo a la copia entrante. Sustituir cambia solamente la pieza local indicada. Las demás piezas se mantienen; nunca se propagan eliminaciones."));
        var list=new ListBox{ItemsSource=plan.AssemblyRows.Cast<object>().Concat(plan.Rows).ToList(),Height=Math.Min(420,SystemParameters.WorkArea.Height-350),Margin=new Thickness(0,5,0,15),ItemTemplate=RowTemplate()};Body.Children.Add(list);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};var cancel=Action("Cancelar");var apply=Action("Importar lo revisado",true);cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{try{_=plan.Build();if(plan.AssemblyRows.Any(r=>r.Choice is null))throw new System.IO.InvalidDataException("Decide cómo resolver todos los conflictos antes de importar.");DialogResult=true;}catch(Exception e){AppNoticeWindow.Show(this,"Revisa los conflictos",e.Message,true);}};buttons.Children.Add(cancel);buttons.Children.Add(apply);Body.Children.Add(buttons);
    }
    static DataTemplate RowTemplate()
    {
        var border=new FrameworkElementFactory(typeof(Border));border.SetValue(Border.BorderBrushProperty,new SolidColorBrush(Color.FromRgb(190,212,227)));border.SetValue(Border.BorderThicknessProperty,new Thickness(1));border.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));border.SetValue(FrameworkElement.MarginProperty,new Thickness(4));border.SetValue(Border.PaddingProperty,new Thickness(12));
        var panel=new FrameworkElementFactory(typeof(StackPanel));border.AppendChild(panel);
        foreach(var (path,prefix) in new[]{("Incoming.Code","Entrante: "),("Incoming.CatalogName","Nombre: "),("Incoming.CatalogSummary",""),("Local.Code","Local: "),("Local.CatalogName","Nombre local: "),("Status","")}){var text=new FrameworkElementFactory(typeof(TextBlock));text.SetBinding(TextBlock.TextProperty,new Binding(path){StringFormat=prefix+"{0}"});text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);text.SetValue(TextBlock.ForegroundProperty,new SolidColorBrush(Color.FromRgb(22,78,122)));panel.AppendChild(text);}
        var hint=new FrameworkElementFactory(typeof(TextBlock));hint.SetValue(TextBlock.TextProperty,"Decisión · selecciona una opción si hay conflicto");hint.SetValue(FrameworkElement.MarginProperty,new Thickness(0,8,0,0));panel.AppendChild(hint);
        var combo=new FrameworkElementFactory(typeof(ComboBox));combo.SetValue(FrameworkElement.StyleProperty,Application.Current.FindResource("CatalogFilterCombo"));combo.SetBinding(ItemsControl.ItemsSourceProperty,new Binding("DecisionOptions"));combo.SetValue(ItemsControl.DisplayMemberPathProperty,"Label");combo.SetValue(System.Windows.Controls.Primitives.Selector.SelectedValuePathProperty,"Choice");combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedValueProperty,new Binding("Choice"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});combo.SetValue(FrameworkElement.WidthProperty,600d);combo.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left);combo.SetValue(FrameworkElement.MarginProperty,new Thickness(0,8,0,0));panel.AppendChild(combo);return new DataTemplate{VisualTree=border};
    }
}
public partial class MainWindow
{
    async void ExportCatalog_Click(object sender,RoutedEventArgs args)
    {
        try
        {
            EnsureStorage();var snapshot=catalogStore.Snapshot();var sets=Assemblies().Load();if(snapshot.Documents.Count==0&&sets.Count==0){AppNoticeWindow.Show(this,"Catálogo vacío","Guarda alguna pieza antes de exportar.");return;}
            var choose=new ExportCatalogWindow(snapshot.Documents,sets){Owner=this};if(choose.ShowDialog()!=true||choose.Selection is null)return;
            var picker=new SaveFileDialog{Filter="Catálogo portable Croquizador|*.cecatalogo",DefaultExt=CatalogTransfer.Extension,FileName=$"Catalogo-Croquizador-{DateTime.Now:yyyyMMdd}",InitialDirectory=DataFolderPath,OverwritePrompt=true};if(picker.ShowDialog(this)!=true)return;
            IsEnabled=false;try{await Task.Run(()=>CatalogTransfer.Export(picker.FileName,snapshot,choose.Selection,storage?.Photos,choose.Assemblies));}finally{IsEnabled=true;}
            AppNoticeWindow.Show(this,"Catálogo exportado",$"{choose.Selection.Count} piezas completamente editables"+(choose.Assemblies.Count==0?"":$", {choose.Assemblies.Count} conjunto{(choose.Assemblies.Count==1?"":"s")} de piñones")+$" y sus fotografías.\n\n{picker.FileName}\n\nLa importación es manual: no conecta ni sincroniza las aplicaciones.");
        }
        catch(Exception e){AppNoticeWindow.Show(this,"No se pudo exportar",e.Message,true);}
    }
    async void ImportCatalog_Click(object sender,RoutedEventArgs args)
    {
        try
        {
            EnsureStorage();var picker=new OpenFileDialog{Filter="Catálogo portable Croquizador|*.cecatalogo",Multiselect=false,InitialDirectory=DataFolderPath};if(picker.ShowDialog(this)!=true)return;
            IsEnabled=false;CatalogPackage package;try{package=await Task.Run(()=>CatalogTransfer.Read(picker.FileName));}finally{IsEnabled=true;}
            var plan=new CatalogImportPlan(catalogStore.Snapshot(),package,Assemblies().Load());var review=new ImportCatalogWindow(plan){Owner=this};if(review.ShowDialog()!=true)return;
            IsEnabled=false;(int added,int replaced,int skipped) result;(int Added,int Replaced,int Skipped) sets=default;var assemblies=Assemblies();try{result=await Task.Run(()=>CatalogTransfer.Apply(catalogStore,storage?.Photos,plan,assemblies,storage?.Paths.Backups,out sets));}finally{IsEnabled=true;}
            RefreshCatalog();RefreshAssemblies();AppNoticeWindow.Show(this,"Importación terminada",(plan.AssemblyRows.Count==0?"":$"Conjuntos · añadidos: {sets.Added} · sustituidos: {sets.Replaced} · omitidos: {sets.Skipped}\n\nPiezas\n")+$"Añadidas: {result.added}\nSustituidas: {result.replaced}\nConservadas / idénticas omitidas: {result.skipped}\n\nLos códigos importados se conservan. Los nuevos documentos creados aquí seguirán usando P- y E-."+(result.added+result.replaced>0?"\n\nHay una copia de seguridad anterior a la importación.":"\n\nNo se han añadido ni sustituido piezas. La numeración reservada se conserva."));
        }
        catch(Exception e){AppNoticeWindow.Show(this,"No se pudo importar el catálogo",e.Message+"\n\nRevisa el catálogo: si se llegó a cambiar alguna pieza, hay una copia anterior en «Restaurar».",true);}
    }
}
