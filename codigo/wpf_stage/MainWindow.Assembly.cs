using System.Windows;
using System.Windows.Input;

namespace CroquizadorWpf;

// Conjuntos de piñones: lista en el catálogo, editor propio y viaje de ida y vuelta a las fichas de pieza.
public partial class MainWindow
{
    bool assemblyHooked;
    bool returnToAssembly;
    string? partCreatedForAssembly;

    AssemblyStore Assemblies(){EnsureStorage();return new AssemblyStore(System.IO.Path.GetDirectoryName(catalogStore.FilePath)!);}

    string AssembliesFile()=>System.IO.Path.Combine(System.IO.Path.GetDirectoryName(catalogStore.FilePath)!,AssemblyStore.FileName);

    void HookAssemblyEditor()
    {
        if(assemblyHooked)return;assemblyHooked=true;
        AssemblyView.HomeRequested+=()=>{AssemblyView.Visibility=Visibility.Collapsed;HomeView.Visibility=Visibility.Visible;};
        AssemblyView.CatalogRequested+=()=>{AssemblyView.Visibility=Visibility.Collapsed;CatalogView.Visibility=Visibility.Visible;CatalogTabs.SelectedIndex=2;RefreshCatalog();RefreshAssemblies();};
        AssemblyView.OpenPartRequested+=OpenPartFromAssembly;
        AssemblyView.NewPartRequested+=()=>{OpenNew("sprocket");if(EditorView.Visibility!=Visibility.Visible)return;partCreatedForAssembly=current.DocumentId;EnterAssemblyDetour();};
    }

    void ShowAssembly(SprocketAssembly a)
    {
        HookAssemblyEditor();
        HomeView.Visibility=Visibility.Collapsed;CatalogView.Visibility=Visibility.Collapsed;EditorView.Visibility=Visibility.Collapsed;AssemblyView.Visibility=Visibility.Visible;
        AssemblyView.PhotoSource=()=>storage?.Photos;AssemblyView.PlansFolder=()=>storage?.Paths.Plans??"";
        AssemblyView.Open(a,Assemblies(),()=>catalogStore.Load());
    }

    void NewAssembly_Click(object sender,RoutedEventArgs e)
    {
        if(!ConfirmLeave())return;
        try{var store=Assemblies();ShowAssembly(new SprocketAssembly{Code=store.NextCode()});}
        catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo crear el conjunto",ex.Message,true);}
    }

    void RefreshAssemblies()
    {
        try{var items=Assemblies().Load().OrderBy(a=>a.Code,StringComparer.OrdinalIgnoreCase).ToList();AssemblyList.ItemsSource=items;AssemblyEmptyText.Visibility=items.Count==0?Visibility.Visible:Visibility.Collapsed;}
        catch(Exception ex){AssemblyList.ItemsSource=null;AssemblyEmptyText.Text="No se pudieron leer los conjuntos: "+ex.Message;AssemblyEmptyText.Visibility=Visibility.Visible;}
        AssemblyList_SelectionChanged(this,null!);
    }

    void AssemblyList_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){bool any=AssemblyList.SelectedItem is SprocketAssembly;OpenAssemblyButton.IsEnabled=any;DeleteAssemblyButton.IsEnabled=any;}
    void AssemblyList_DoubleClick(object sender,MouseButtonEventArgs e)=>OpenAssembly_Click(sender,e);
    void OpenAssembly_Click(object sender,RoutedEventArgs e){if(AssemblyList.SelectedItem is SprocketAssembly a)try{ShowAssembly(a);}catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo abrir el conjunto",ex.Message,true);}}

    void DeleteAssembly_Click(object sender,RoutedEventArgs e)
    {
        if(AssemblyList.SelectedItem is not SprocketAssembly a)return;
        if(AppNoticeWindow.Ask(this,"Eliminar conjunto",$"¿Eliminar {a.Code} · {a.CatalogName}?\n\nSolo se borra el croquis del conjunto. Las piezas del catálogo no se tocan.","Eliminar",null,"Cancelar")!=EditDecision.Save)return;
        try{Assemblies().Delete(a.DocumentId);RefreshAssemblies();}catch(Exception ex){AppNoticeWindow.Show(this,"No se pudo eliminar",ex.Message,true);}
    }

    void OpenPartFromAssembly(Part part)
    {
        current=CatalogStore.Clone(part);
        EditorTitle.Text=current.DocumentType=="shaft"?$"Editor de eje de máquina · V{AppVersion.Current}":$"Editor de piñón · V{AppVersion.Current}";
        AddCrownButton.Visibility=current.DocumentType=="shaft"?Visibility.Collapsed:Visibility.Visible;
        ShowEditor();BindForm();editing.Accept(current);partCreatedForAssembly=null;EnterAssemblyDetour();
    }

    void EnterAssemblyDetour(){returnToAssembly=true;BackToAssemblyButton.Visibility=Visibility.Visible;}
    void ExitAssemblyDetour(){returnToAssembly=false;partCreatedForAssembly=null;BackToAssemblyButton.Visibility=Visibility.Collapsed;}

    void BackToAssembly_Click(object sender,RoutedEventArgs e)
    {
        if(!ConfirmLeave())return;
        Part? created=partCreatedForAssembly is null?null:new Part{DocumentId=partCreatedForAssembly};
        ExitAssemblyDetour();
        EditorView.Visibility=Visibility.Collapsed;AssemblyView.Visibility=Visibility.Visible;AssemblyView.Resume(created);
    }

    /// <summary>Al salir del editor de piezas a otra parte, el conjunto pendiente se cierra: avisa si tenía cambios.</summary>
    bool LeaveAssemblyContext()
    {
        if(!returnToAssembly)return true;
        if(!AssemblyView.ConfirmLeave(true))return false;
        ExitAssemblyDetour();return true;
    }

    /// <summary>Usos de cada pieza en los conjuntos guardados, por DocumentId (o código si la marca es antigua).</summary>
    sealed record PartUse(SprocketAssembly Assembly,List<int> Marks)
    {
        public string Line=>$"{Assembly.Code}{(string.IsNullOrWhiteSpace(Assembly.Name)?"":" · "+Assembly.Name)}{(string.IsNullOrWhiteSpace(Assembly.Machine)?"":" · máquina "+Assembly.Machine)} · marca{(Marks.Count==1?"":"s")} {string.Join(", ",Marks)}";
    }
    List<SprocketAssembly> assemblyCache=[];
    void ReloadAssemblyCache(){try{assemblyCache=Assemblies().Load();}catch{assemblyCache=[];}}

    List<PartUse> UsesOf(Part part)=>assemblyCache.OrderBy(a=>a.Code,StringComparer.OrdinalIgnoreCase)
        .Select(a=>new PartUse(a,a.Nodes.Where(n=>n.Kind=="part"&&(n.PartId==part.DocumentId||(string.IsNullOrEmpty(n.PartId)&&n.PartCode.Equals(part.Code,StringComparison.OrdinalIgnoreCase)))).Select(n=>n.Mark).OrderBy(k=>k).ToList()))
        .Where(u=>u.Marks.Count>0).ToList();

    /// <summary>La búsqueda del catálogo también encuentra las piezas de los conjuntos cuyo código, nombre o máquina coincide.</summary>
    bool UsedInMatches(Part part,string query)=>UsesOf(part).Any(u=>Contains(u.Assembly.Code,query)||Contains(u.Assembly.Name,query)||Contains(u.Assembly.Machine,query));

    /// <summary>Rellena un recuadro «Usada en»: como mucho 3 líneas y «y N más», con la lista completa al pasar el ratón.</summary>
    static void FillUsedIn(FrameworkElement box,System.Windows.Controls.TextBlock text,List<PartUse> uses)
    {
        const int shown=3;
        box.Visibility=uses.Count==0?Visibility.Collapsed:Visibility.Visible;
        text.Text=string.Join("\n",uses.Take(shown).Select(u=>u.Line))+(uses.Count>shown?$"\ny {uses.Count-shown} más…":"");
        box.ToolTip=uses.Count>shown?string.Join("\n",uses.Select(u=>u.Line)):null;
    }

    void ShowUsedIn(Part part){ReloadAssemblyCache();FillUsedIn(UsedInBox,UsedInText,UsesOf(part));}
}