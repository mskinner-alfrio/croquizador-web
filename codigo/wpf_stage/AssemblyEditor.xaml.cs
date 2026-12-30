using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CroquizadorWpf;

public sealed record AssemblyPartItem(Part Part)
{
    public string Code=>Part.Code;
    public string CatalogName=>Part.CatalogName;
    public string Summary=>AssemblyGeometry.Describe(Part)+(Part.Bore>0?$" · Ø{Part.Bore:0.###}":"");
}
public sealed record AssemblyMarkRow(AssemblyNode Node,int Mark,string Title,string Detail);
public sealed record AssemblyChainRow(AssemblyChain Chain,System.Windows.Media.Brush Color,string Title,string Detail);

/// <summary>Editor del conjunto de piñones (fase 1: ficha, añadir, mover, marcas y lista de piezas).</summary>
public partial class AssemblyEditor : UserControl
{
    public const string DragFormat="CroquizadorAssemblyPart";
    SprocketAssembly doc=new();
    AssemblyStore? store;
    Func<List<Part>> loadParts=()=>[];
    List<Part> parts=[];
    string savedSnapshot="";
    bool binding;
    Point dragStart;

    public event Action? HomeRequested;
    public event Action? CatalogRequested;
    public event Action<Part>? OpenPartRequested;
    public event Action? NewPartRequested;
    public Window Owner=>Window.GetWindow(this);
    public SprocketAssembly Document=>doc;

    public AssemblyEditor()
    {
        InitializeComponent();
        SketchCanvas.Resolve=ResolvePart;
        SketchCanvas.SelectionChanged+=ShowSelection;
        SketchCanvas.Edited+=RefreshMarks;
        SketchCanvas.ZoomChanged+=SyncZoom;
        SketchCanvas.ChainNodeClicked+=ChainNodeClicked;
        // El selector de corona/lado se queda abierto hasta elegir una opción o pulsar fuera de él.
        PreviewMouseDown+=(_,_)=>{if(CrownPopup.IsOpen&&CrownPopup.Child?.IsMouseOver!=true)CrownPopup.IsOpen=false;};
        Loaded+=(_,_)=>{if(Window.GetWindow(this) is { } w){w.Deactivated+=(_,_)=>CrownPopup.IsOpen=false;w.LocationChanged+=(_,_)=>CrownPopup.IsOpen=false;}};
        IdlerDiameter.PreviewMouseWheel+=(_,e)=>{if(SketchCanvas.Selected is { Kind:"idler" } n){double d=Math.Clamp(n.Diameter+(e.Delta>0?5:-5),5,2000);IdlerDiameter.Text=d.ToString("0.###");e.Handled=true;}};
        SketchCanvas.PhotoResized+=SyncPhotoSize;
        SketchCanvas.CalibrationChanged+=()=>
        {
            if(photoTool==PhotoTool.Calibrate)photoNotice=null;UpdateCalibration();
            if(SketchCanvas.CalibrationB is not null&&CalibrateBox.Text.Length==0)Dispatcher.BeginInvoke(()=>CalibrateBox.Focus());
        };
        UpdateHint();
    }

    public void Open(SprocketAssembly assembly,AssemblyStore assemblyStore,Func<List<Part>> partSource)
    {
        store=assemblyStore;loadParts=partSource;doc=AssemblyStore.Clone(assembly);
        binding=true;CodeBox.Text=doc.Code;NameBox.Text=doc.Name;MachineBox.Text=doc.Machine;binding=false;
        TitleText.Text=$"Conjunto de piñones · V{AppVersion.Current}";
        photoTool=PhotoTool.None;photoBefore=null;photoNotice=null;ExitChainMode();ReloadParts();savedSnapshot=Snapshot();SketchCanvas.Load(doc);LoadPhoto();RefreshMarks();
    }

    /// <summary>Vuelve del editor de piezas: relee el catálogo y, si se acaba de crear una pieza, la coloca.</summary>
    public void Resume(Part? created)
    {
        ReloadParts();
        if(created is not null&&parts.FirstOrDefault(p=>p.DocumentId==created.DocumentId) is { } stored&&doc.Nodes.All(n=>n.PartId!=stored.DocumentId))AddPart(stored,null);
        SketchCanvas.Refresh();RefreshMarks();ShowSelection();
    }

    void ReloadParts(){parts=loadParts();FilterParts();}
    Part? ResolvePart(AssemblyNode n)=>parts.FirstOrDefault(p=>p.DocumentId==n.PartId)??parts.FirstOrDefault(p=>!string.IsNullOrEmpty(n.PartCode)&&p.Code.Equals(n.PartCode,StringComparison.OrdinalIgnoreCase)&&string.IsNullOrEmpty(n.PartId));

    string Snapshot(){Pull();return JsonSerializer.Serialize(doc);}
    void Pull(){doc.Name=NameBox.Text.Trim();doc.Machine=MachineBox.Text.Trim();}
    public bool HasChanges=>store is not null&&Snapshot()!=savedSnapshot;

    public bool Save(bool notify)
    {
        if(store is null)return false;EndPhotoTool(true);
        try
        {
            Pull();
            try{store.Upsert(doc);}
            catch(StaleDocumentException ex)
            {
                // Con Google Drive el código o el propio conjunto pueden haber llegado antes desde otro dispositivo: el trabajo no se pierde.
                if(!ex.CodeTaken)
                {
                    if(AppNoticeWindow.Ask(Owner,"Hay una versión más reciente",$"{doc.Code} se ha guardado después desde otro sitio.\n\nPuedes guardar lo tuyo como una copia, con otro código. No se sustituye nada.","Guardar como copia",null,"Cancelar")!=EditDecision.Save)return false;
                    doc.DocumentId=Guid.NewGuid().ToString("N");doc.Name=$"{doc.CatalogName} (copia)";
                }
                string old=doc.Code;doc.Code=store.NextCode();store.Upsert(doc);
                binding=true;CodeBox.Text=doc.Code;NameBox.Text=doc.Name;binding=false;
                AppNoticeWindow.Show(Owner,"Guardado con otro código",$"{old} ya estaba en el catálogo. Este conjunto pasa a ser {doc.Code}.");notify=false;
            }
            savedSnapshot=Snapshot();if(notify)AppNoticeWindow.Show(Owner,"Conjunto guardado",$"{doc.Code} · {doc.CatalogName}\n\n{doc.Nodes.Count} elemento{(doc.Nodes.Count==1?"":"s")} en el croquis.");return true;
        }
        catch(Exception ex){AppNoticeWindow.Show(Owner,"No se pudo guardar el conjunto",ex.Message,true);return false;}
    }

    /// <summary>Pregunta antes de salir si hay cambios. Devuelve false si el usuario cancela.</summary>
    public bool ConfirmLeave(bool evenHidden=false)
    {
        if((!evenHidden&&!IsVisible)||!HasChanges)return true;
        var choice=AppNoticeWindow.Ask(Owner,"Cambios sin guardar",$"{doc.Code} · {doc.CatalogName}\n\nHas modificado este conjunto. ¿Quieres guardar los cambios antes de salir?","Guardar","Descartar","Cancelar");
        if(choice==EditDecision.Cancel)return false;if(choice==EditDecision.Discard){savedSnapshot=Snapshot();return true;}
        return Save(false);
    }

    void FilterParts()
    {
        string q=PartSearch.Text.Trim();
        PartList.ItemsSource=parts.Where(p=>p.Elements.Any(e=>e.Type=="crown"))
            .Where(p=>q.Length==0||$"{p.Code} {p.Name} {p.Machine} {p.Position} {AssemblyGeometry.Describe(p)}".Contains(q,StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(p=>p.Code,StringComparer.OrdinalIgnoreCase).Select(p=>new AssemblyPartItem(p)).ToList();
    }

    AssemblyNode AddPart(Part p,Point? world)
    {
        EndPhotoTool(true);
        var at=world??SketchCanvas.ToWorld(new Point(SketchCanvas.ActualWidth/2,SketchCanvas.ActualHeight/2));
        var n=new AssemblyNode{Kind="part",PartId=p.DocumentId,PartCode=p.Code,Mark=doc.Nodes.Count+1};
        double r=AssemblyGeometry.Shape(p).Outer/2;n.MarkDx=-(r+25);n.MarkDy=-(r+15);
        doc.Nodes.Add(n);var placed=SketchCanvas.Place(n,at);n.X=Math.Round(placed.X,2);n.Y=Math.Round(placed.Y,2);AssemblyGeometry.Renumber(doc);SketchCanvas.Select(n);RefreshMarks();return n;
    }

    void RefreshMarks()
    {
        MarkList.ItemsSource=doc.Nodes.OrderBy(n=>n.Mark).Select(n=>
        {
            var p=n.Kind=="part"?ResolvePart(n):null;
            if(n.Kind=="idler")return new AssemblyMarkRow(n,n.Mark,string.IsNullOrWhiteSpace(n.Label)?"Tensor / rodillo":n.Label,$"Sin ficha{(string.IsNullOrWhiteSpace(n.Material)?"":" · "+n.Material)} · Ø{n.Diameter:0.#} mm aprox."+ChainsOf(n));
            if(p is null)return new AssemblyMarkRow(n,n.Mark,$"{n.PartCode} · no encontrada","La pieza ya no está en el catálogo");
            return new AssemblyMarkRow(n,n.Mark,$"{p.Code} · {p.CatalogName}",AssemblyGeometry.Describe(p,n.Flipped)+ChainsOf(n));
        }).ToList();
        RefreshChains();RefreshMotion();SketchCanvas.Refresh();
    }

    void ShowSelection()
    {
        var n=SketchCanvas.Selected;
        NoSelection.Visibility=n is null?Visibility.Visible:Visibility.Hidden;SelectionCard.Visibility=n is null?Visibility.Hidden:Visibility.Visible;
        if(n is null){MarkList.SelectedItem=null;return;}
        if(photoNotice is not null){photoNotice=null;UpdateHint();}
        SelMark.Text=n.Mark.ToString();var p=n.Kind=="part"?ResolvePart(n):null;ShowDriveButton(n,p);
        IdlerFields.Visibility=n.Kind=="idler"?Visibility.Visible:Visibility.Collapsed;PartFields.Visibility=n.Kind=="idler"?Visibility.Collapsed:Visibility.Visible;PartButtons.Visibility=p is null?Visibility.Collapsed:Visibility.Visible;
        if(n.Kind=="idler"){SelTitle.Text="Tensor / rodillo · sin ficha";binding=true;IdlerName.Text=n.Label;IdlerMaterial.Text=n.Material;IdlerDiameter.Text=n.Diameter.ToString("0.###");binding=false;}
        else if(p is null){SelTitle.Text=n.PartCode;SelDetail.Text="Esta pieza ya no está en el catálogo. Puedes quitarla del croquis.";}
        else{var s=AssemblyGeometry.Shape(p);SelTitle.Text=$"{p.Code} · {p.CatalogName}";FlipPartText.Text=n.Flipped?"Volver a su cara":"Dar la vuelta";SelDetail.Text=$"{AssemblyGeometry.Describe(p,n.Flipped)}\nØ exterior {s.Outer:0.###} mm"+(p.Bore>0?$" · agujero Ø{p.Bore:0.###}":"")+(string.IsNullOrWhiteSpace(p.Machine)?"":$"\nMáquina en la ficha: {p.Machine}");}
        MarkList.SelectedItem=(MarkList.ItemsSource as IEnumerable<AssemblyMarkRow>)?.FirstOrDefault(r=>r.Node==n);
    }

    void SyncZoom(){binding=true;ZoomSlider.Value=Math.Log(SketchCanvas.Zoom);ZoomText.Text=$"{SketchCanvas.Zoom/1.6*100:0} %";binding=false;}

    void Field_Changed(object sender,TextChangedEventArgs e){ }
    void PartSearch_Changed(object sender,TextChangedEventArgs e)=>FilterParts();
    void ZoomSlider_Changed(object sender,RoutedPropertyChangedEventArgs<double> e){if(binding)return;SketchCanvas.Zoom=Math.Exp(e.NewValue);}
    void Fit_Click(object sender,RoutedEventArgs e)=>SketchCanvas.FitAll();
    void Save_Click(object sender,RoutedEventArgs e)=>Save(true);
    void Home_Click(object sender,RoutedEventArgs e){if(ConfirmLeave())HomeRequested?.Invoke();}
    void Catalog_Click(object sender,RoutedEventArgs e){if(ConfirmLeave())CatalogRequested?.Invoke();}
    void NewPart_Click(object sender,RoutedEventArgs e)=>NewPartRequested?.Invoke();
    void OpenPart_Click(object sender,RoutedEventArgs e){if(SketchCanvas.Selected is { } n&&ResolvePart(n) is { } p)OpenPartRequested?.Invoke(p);}

    /// <summary>Monta la pieza al revés solo en este conjunto; la ficha del catálogo no cambia.</summary>
    void FlipPart_Click(object sender,RoutedEventArgs e){if(SketchCanvas.Selected is not { Kind:"part" } n)return;n.Flipped=!n.Flipped;RefreshMarks();ShowSelection();}

    void AddIdler_Click(object sender,RoutedEventArgs e)
    {
        EndPhotoTool(true);
        var at=SketchCanvas.ToWorld(new Point(SketchCanvas.ActualWidth/2,SketchCanvas.ActualHeight/2));
        var n=new AssemblyNode{Kind="idler",Label="Tensor",Diameter=60,X=Math.Round(at.X,1),Y=Math.Round(at.Y,1),MarkDx=-55,MarkDy=-45,Mark=doc.Nodes.Count+1};
        doc.Nodes.Add(n);var placed=SketchCanvas.Place(n,at);n.X=Math.Round(placed.X,2);n.Y=Math.Round(placed.Y,2);AssemblyGeometry.Renumber(doc);SketchCanvas.Select(n);RefreshMarks();
    }

    void RemoveSelected_Click(object sender,RoutedEventArgs e)=>RemoveSelected();
    void RemoveSelected(){if(SketchCanvas.Selected is not { } n)return;doc.Nodes.Remove(n);foreach(var c in doc.Chains)c.Stops.RemoveAll(s=>s.NodeId==n.Id);doc.Chains.RemoveAll(c=>c.Stops.Count<2);AssemblyGeometry.Renumber(doc);SketchCanvas.Select(null);RefreshMarks();}
    void Canvas_KeyDown(object sender,KeyEventArgs e)
    {
        if(SketchCanvas.ChainMode){if(e.Key==Key.Z&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){UndoChain();e.Handled=true;}else if(e.Key==Key.Escape){ExitChainMode();e.Handled=true;}else if(e.Key==Key.Enter){FinishChain();e.Handled=true;}return;}
        if(SketchCanvas.PhotoTool!=PhotoTool.None){if(e.Key==Key.Escape){EndPhotoTool(false);e.Handled=true;}else if(e.Key==Key.Enter){PhotoApply();e.Handled=true;}return;}
        if(e.Key==Key.Delete){RemoveSelected();e.Handled=true;}
    }

    void IdlerField_Changed(object sender,TextChangedEventArgs e)
    {
        if(binding||SketchCanvas.Selected is not { Kind:"idler" } n)return;
        n.Label=IdlerName.Text.Trim();
        if(NumericInput.TryParse(IdlerDiameter.Text,out var d)&&d>=5&&d<=2000)n.Diameter=d;
        RefreshMarks();
    }

    void IdlerMaterial_Changed(object sender,RoutedEventArgs e)
    {
        if(binding||SketchCanvas.Selected is not { Kind:"idler" } n)return;
        string m=(IdlerMaterial.SelectedItem as ComboBoxItem)?.Content as string??IdlerMaterial.Text;
        if(e is SelectionChangedEventArgs&&IdlerMaterial.SelectedItem is null)return;
        if(n.Material!=m.Trim()){n.Material=m.Trim();RefreshMarks();}
    }

    /// <summary>Pliega o despliega una sección del panel derecho con una animación suave.</summary>
    void Section_Click(object sender,RoutedEventArgs e)
    {
        if(sender is not Button b||FindName(b.Tag as string??"") is not FrameworkElement body)return;
        bool collapse=body.Tag is not "collapsed";body.Tag=collapse?"collapsed":null;
        var ease=new System.Windows.Media.Animation.CubicEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseInOut};var time=TimeSpan.FromMilliseconds(260);
        double from=body.ActualHeight,to;
        if(collapse)to=0;else{var child=(body as Border)?.Child as FrameworkElement;child?.Measure(new Size(body.ActualWidth>0?body.ActualWidth:300,double.PositiveInfinity));to=child?.DesiredSize.Height??0;}
        var anim=new System.Windows.Media.Animation.DoubleAnimation(from,to,time){EasingFunction=ease};
        if(!collapse)anim.Completed+=(_,_)=>{if(body.Tag is null){body.BeginAnimation(HeightProperty,null);body.Height=double.NaN;}};
        body.BeginAnimation(HeightProperty,anim);
        body.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(collapse?0:1,time){EasingFunction=ease});
        // La flecha viene de una plantilla (objetos congelados): se le pone un giro propio antes de animarlo.
        if(FindChevron(b) is { } chevron)
        {
            var rot=new System.Windows.Media.RotateTransform(collapse?0:-90);chevron.RenderTransform=rot;
            rot.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,new System.Windows.Media.Animation.DoubleAnimation(collapse?-90:0,time){EasingFunction=ease});
        }
    }

    static TextBlock? FindChevron(DependencyObject root)
    {
        for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);i++)
        {
            var c=System.Windows.Media.VisualTreeHelper.GetChild(root,i);
            if(c is TextBlock { RenderTransform: System.Windows.Media.RotateTransform } tb)return tb;
            if(FindChevron(c) is { } found)return found;
        }
        return null;
    }

    void MarkList_SelectionChanged(object sender,SelectionChangedEventArgs e){if(MarkList.SelectedItem is AssemblyMarkRow r&&SketchCanvas.Selected!=r.Node)SketchCanvas.Select(r.Node);}

    void PartList_MouseDown(object sender,MouseButtonEventArgs e)=>dragStart=e.GetPosition(null);
    void PartList_MouseMove(object sender,MouseEventArgs e)
    {
        if(e.LeftButton!=MouseButtonState.Pressed||PartList.SelectedItem is not AssemblyPartItem item)return;
        var d=e.GetPosition(null)-dragStart;if(Math.Abs(d.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(d.Y)<SystemParameters.MinimumVerticalDragDistance)return;
        DragDrop.DoDragDrop(PartList,new DataObject(DragFormat,item.Part),DragDropEffects.Copy);
    }
    void PartList_DoubleClick(object sender,MouseButtonEventArgs e){if(PartList.SelectedItem is AssemblyPartItem item)AddPart(item.Part,null);}
    void Canvas_DragOver(object sender,DragEventArgs e){e.Effects=e.Data.GetDataPresent(DragFormat)||DroppedPhoto(e) is not null?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;}
    void Canvas_Drop(object sender,DragEventArgs e){if(e.Data.GetData(DragFormat) is Part p){AddPart(p,SketchCanvas.ToWorld(e.GetPosition(SketchCanvas)));SketchCanvas.Focus();}else if(DroppedPhoto(e) is { } file)Dispatcher.BeginInvoke(()=>SetPhoto(file));}

    // ---------- Cadenas ----------
    string ChainsOf(AssemblyNode n){var names=doc.Chains.Where(c=>c.Stops.Any(s=>s.NodeId==n.Id)).Select(c=>c.Name).ToList();return names.Count==0?"":" · "+string.Join(", ",names);}

    void RefreshChains()
    {
        var rows=doc.Chains.Select(c=>
        {
            var layout=AssemblyChainGeometry.Layout(c,id=>doc.Nodes.FirstOrDefault(n=>n.Id==id),ResolvePart);
            string route=string.Join(" → ",c.Stops.Select(s=>doc.Nodes.FirstOrDefault(n=>n.Id==s.NodeId)?.Mark.ToString()??"?"));
            string detail=layout is null?route:$"{route} · "+(layout.Pitch>0?$"≈ {layout.Links} eslabones":$"≈ {layout.Length:0} mm");
            var color=AssemblyCanvas.ChainColors[c.ColorIndex%AssemblyCanvas.ChainColors.Length];var brush=new System.Windows.Media.SolidColorBrush(color);brush.Freeze();
            return new AssemblyChainRow(c,brush,$"{c.Name}"+(layout is { Standard.Length:>0 }?$" · {layout.Standard}":""),detail);
        }).ToList();
        var selected=(ChainList.SelectedItem as AssemblyChainRow)?.Chain;
        ChainList.ItemsSource=rows;ChainList.SelectedItem=rows.FirstOrDefault(r=>r.Chain==selected);
        NoChains.Visibility=rows.Count==0?Visibility.Visible:Visibility.Collapsed;
    }

    void ChainList_SelectionChanged(object sender,SelectionChangedEventArgs e){SketchCanvas.HighlightChain=(ChainList.SelectedItem as AssemblyChainRow)?.Chain;SketchCanvas.Refresh();}

    void DeleteChain_Click(object sender,RoutedEventArgs e)
    {
        if((sender as FrameworkElement)?.Tag is not AssemblyChain c)return;
        doc.Chains.Remove(c);if(SketchCanvas.HighlightChain==c)SketchCanvas.HighlightChain=null;RefreshMarks();
    }

    public sealed record CrownOption(string NodeId,string CrownId,string Big,string Small,string Action="crown",bool Active=false);
    AssemblyChain? editingChain;
    readonly Stack<List<ChainStop>> chainHistory=new();

    void ChainButton_Click(object sender,RoutedEventArgs e){if(SketchCanvas.ChainMode)FinishChain();else EnterChainMode(null);}
    void CancelChain_Click(object sender,RoutedEventArgs e)=>ExitChainMode();
    void UndoChain_Click(object sender,RoutedEventArgs e)=>UndoChain();
    void EditChain_Click(object sender,RoutedEventArgs e){if((sender as FrameworkElement)?.Tag is AssemblyChain c){if(SketchCanvas.ChainMode)ExitChainMode();EnterChainMode(c);}}

    void EnterChainMode(AssemblyChain? edit)
    {
        EndPhotoTool(true);photoNotice=null;
        editingChain=edit;chainHistory.Clear();SketchCanvas.ChainDraft.Clear();if(edit is not null)SketchCanvas.ChainDraft.AddRange(edit.Stops.Select(s=>new ChainStop{NodeId=s.NodeId,CrownId=s.CrownId,Side=s.Side}));
        SketchCanvas.EditingChain=edit;SketchCanvas.ChainMode=true;SketchCanvas.Select(null);
        ChainButtonText.Text=edit is null?"Terminar cadena":$"Guardar {edit.Name}";AddChainText.Text=ChainButtonText.Text;PaintChainButtons(true);CancelChainButton.Visibility=Visibility.Visible;UndoChainButton.Visibility=Visibility.Visible;PhotoGroup.Visibility=Visibility.Collapsed;
        UpdateChainUi();SketchCanvas.Focus();
    }

    void ExitChainMode()
    {
        CrownPopup.IsOpen=false;SketchCanvas.ChainMode=false;SketchCanvas.ChainDraft.Clear();SketchCanvas.EditingChain=null;editingChain=null;chainHistory.Clear();
        ChainButtonText.Text="Nueva cadena";AddChainText.Text="Añadir cadena";PaintChainButtons(false);CancelChainButton.Visibility=Visibility.Collapsed;UndoChainButton.Visibility=Visibility.Collapsed;PhotoGroup.Visibility=Visibility.Visible;UpdateChainUi();
    }

    /// <summary>Mientras se traza una cadena, los dos botones pasan a naranja: es lo que hay que pulsar para terminar.</summary>
    void PaintChainButtons(bool active)
    {
        var orange=FrozenBrush(212,90,24);var blue=FrozenBrush(22,136,212);
        ChainButton.Background=active?orange:blue;ChainButtonIcon.Hole=active?orange:blue;
        AddChainButton.Style=(Style)FindResource(active?"BarPrimary":"SmallButton");if(active)AddChainButton.Background=orange;else AddChainButton.ClearValue(BackgroundProperty);
        AddChainIcon.Line=active?System.Windows.Media.Brushes.White:blue;AddChainIcon.Hole=active?orange:FrozenBrush(238,246,252);
    }
    static System.Windows.Media.Brush FrozenBrush(byte r,byte g,byte b){var x=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(r,g,b));x.Freeze();return x;}

    void UpdateChainUi(){UndoChainButton.IsEnabled=chainHistory.Count>0;UpdateHint();SketchCanvas.Refresh();}

    void FinishChain()
    {
        var draft=SketchCanvas.ChainDraft;
        if(draft.Count<2){if(editingChain is not null){chainNotice="Una cadena necesita al menos dos ruedas. Añade otra o pulsa Cancelar.";UpdateHint();return;}ExitChainMode();return;}
        AssemblyChain chain;
        if(editingChain is not null){chain=editingChain;chain.Stops=draft.ToList();}
        else
        {
            int next=doc.Chains.Select(c=>int.TryParse(c.Name.TrimStart('C'),out var k)?k:0).DefaultIfEmpty(0).Max()+1;
            int color=Enumerable.Range(0,AssemblyCanvas.ChainColors.Length).FirstOrDefault(i=>doc.Chains.All(c=>c.ColorIndex%AssemblyCanvas.ChainColors.Length!=i),doc.Chains.Count);
            chain=new AssemblyChain{Name=$"C{next}",ColorIndex=color,Stops=draft.ToList()};doc.Chains.Add(chain);
        }
        ExitChainMode();RefreshMarks();ChainList.SelectedItem=(ChainList.ItemsSource as IEnumerable<AssemblyChainRow>)?.FirstOrDefault(r=>r.Chain==chain);
    }

    void PushHistory()=>chainHistory.Push(SketchCanvas.ChainDraft.Select(s=>new ChainStop{NodeId=s.NodeId,CrownId=s.CrownId,Side=s.Side}).ToList());
    void UndoChain()
    {
        if(chainHistory.Count==0)return;CrownPopup.IsOpen=false;
        var prev=chainHistory.Pop();SketchCanvas.ChainDraft.Clear();SketchCanvas.ChainDraft.AddRange(prev);chainNotice=null;UpdateChainUi();
    }

    string? chainNotice;

    /// <summary>Coronas por las que puede pasar una cadena: solo las de cadena. Si la cadena ya tiene norma
    /// (por ejemplo 08B-1), se prefieren las coronas de esa misma norma.</summary>
    List<AxialElement> ChainCrowns(Part part)
    {
        var all=part.Elements.Where(e=>e.Type=="crown"&&e.Family=="chain").ToList();
        string? standard=SketchCanvas.ChainDraft.Select(s=>doc.Nodes.FirstOrDefault(n=>n.Id==s.NodeId) is { } n&&ResolvePart(n) is { } p?p.Elements.FirstOrDefault(e=>e.Id==s.CrownId&&e.Family=="chain")?.ChainCode:null).FirstOrDefault(c=>c is not null);
        var same=standard is null?all:all.Where(c=>c.ChainCode==standard).ToList();
        return same.Count>0?same:all;
    }

    void ChainNodeClicked(AssemblyNode n,Point at)
    {
        var draft=SketchCanvas.ChainDraft;chainNotice=null;
        if(editingChain is null&&draft.Count>=2&&draft[0].NodeId==n.Id){FinishChain();return;}
        if(draft.FirstOrDefault(s=>s.NodeId==n.Id) is { } existing)
        {
            // Rueda que ya está en la cadena: elegir por qué lado pasa o quitarla del recorrido.
            string name=n.Kind=="idler"?(string.IsNullOrWhiteSpace(n.Label)?"Tensor":n.Label):ResolvePart(n)?.Code??n.PartCode;
            ShowOptions("¿Por qué lado pasa la cadena?",$"{n.Mark} · {name}",at,
            [
                new(n.Id,"","Automático","según el recorrido","side",existing.Side==""),
                new(n.Id,"out","Estira hacia fuera","la rueda queda dentro del lazo","side",existing.Side=="out"),
                new(n.Id,"in","Empuja hacia dentro","la rueda queda fuera del lazo","side",existing.Side=="in"),
                new(n.Id,"","Quitar","de esta cadena","remove"),
            ]);
            return;
        }
        if(n.Kind=="idler"){AddStop(n,"");return;}
        var part=ResolvePart(n);
        if(part is null){chainNotice="Esta pieza ya no está en el catálogo.";UpdateHint();return;}
        var crowns=ChainCrowns(part);
        if(crowns.Count==0){chainNotice=$"{part.Code} no tiene ninguna corona de cadena: una cadena no puede pasar por ella.";UpdateHint();return;}
        if(crowns.Count==1){AddStop(n,crowns[0].Id);return;}
        var all=part.Elements.Where(e=>e.Type=="crown").ToList();
        ShowOptions("¿Por qué corona pasa la cadena?",$"{part.Code} · {part.CatalogName}",at,crowns.Select(c=>{int i=all.IndexOf(c);string pos=AssemblyGeometry.CrownPlace(i,all.Count,n.Flipped);return new CrownOption(n.Id,c.Id,$"Z{c.Teeth}",$"{c.ChainCode} · {pos}");}).ToList());
    }

    void ShowOptions(string title,string subtitle,Point at,List<CrownOption> options)
    {
        CrownPopupTitle.Text=title;CrownPopupPart.Text=subtitle;CrownOptions.ItemsSource=options;
        CrownPopup.HorizontalOffset=at.X+8;CrownPopup.VerticalOffset=at.Y+8;CrownPopup.IsOpen=true;
    }

    void CrownOption_Click(object sender,RoutedEventArgs e)
    {
        CrownPopup.IsOpen=false;
        if((sender as FrameworkElement)?.Tag is CrownOption o&&doc.Nodes.FirstOrDefault(n=>n.Id==o.NodeId) is { } node)
        {
            var draft=SketchCanvas.ChainDraft;
            if(o.Action=="crown")AddStop(node,o.CrownId);
            else if(o.Action=="remove"){PushHistory();draft.RemoveAll(s=>s.NodeId==node.Id);UpdateChainUi();}
            else if(draft.FirstOrDefault(s=>s.NodeId==node.Id) is { } stop&&stop.Side!=o.CrownId){PushHistory();int i=draft.IndexOf(stop);draft[i]=new ChainStop{NodeId=stop.NodeId,CrownId=stop.CrownId,Side=o.CrownId};UpdateChainUi();}
        }
        SketchCanvas.Focus();
    }

    void AddStop(AssemblyNode n,string crownId)
    {
        var draft=SketchCanvas.ChainDraft;
        if(draft.Any(s=>s.NodeId==n.Id&&s.CrownId==crownId))return;
        PushHistory();var stop=new ChainStop{NodeId=n.Id,CrownId=crownId};
        if(editingChain is not null&&draft.Count>=2)draft.Insert(BestInsert(draft,n),stop);else draft.Add(stop);
        UpdateChainUi();
    }

    /// <summary>Al editar, una rueda nueva se intercala donde menos alarga el recorrido.</summary>
    int BestInsert(List<ChainStop> draft,AssemblyNode add)
    {
        Point P(string id){var n=doc.Nodes.First(x=>x.Id==id);return new(n.X,n.Y);}
        var x=new Point(add.X,add.Y);int best=draft.Count;double cost=double.MaxValue;
        for(int i=0;i<draft.Count;i++){var a=P(draft[i].NodeId);var b=P(draft[(i+1)%draft.Count].NodeId);double c=(x-a).Length+(b-x).Length-(b-a).Length;if(c<cost){cost=c;best=i+1;}}
        return best;
    }
    void UpdateHint()
    {
        if(PhotoHint() is { } photoHint)
        {
            HintBar.Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(232,244,253));HintText.Foreground=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(22,78,122));
            HintText.Text=photoHint;
        }
        else if(SketchCanvas.ChainMode)
        {
            HintBar.Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255,246,229));HintText.Foreground=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(122,75,8));
            int k=SketchCanvas.ChainDraft.Count;
            HintText.Text=chainNotice??(editingChain is not null
                ?$"Editando {editingChain.Name}: pulsa una rueda nueva para añadirla (se intercala sola) o una de la cadena para elegir por qué lado pasa o quitarla. «Deshacer» vuelve atrás; «Guardar {editingChain.Name}» termina."
                :k==0?"Modo cadena: pulsa los piñones y tensores por los que pasa la cadena, en orden. Solo se ofrecen coronas de cadena; si un piñón tiene varias, te pregunta."
                :$"Modo cadena: {k} parada{(k==1?"":"s")}. Sigue pulsando en orden; pulsa el primero otra vez, Intro o «Terminar cadena» para cerrarla. Pulsa una ya añadida para elegir su lado. «Deshacer» quita el último paso; Esc cancela.");
        }
        else
        {
            HintBar.Background=System.Windows.Media.Brushes.Transparent;HintText.Foreground=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(106,132,152));
            HintText.Text="Arrastra un piñón para moverlo: no se monta sobre otro y los engranajes del mismo módulo encajan solos a su distancia (Alt para moverlo libre). Arrastra su marca para recolocarla y el fondo para desplazar la vista; la rueda acerca o aleja.";
        }
    }
}