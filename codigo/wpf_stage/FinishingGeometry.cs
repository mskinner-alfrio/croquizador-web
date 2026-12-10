using System.Windows;
using System.Windows.Controls;

namespace CroquizadorWpf;

public sealed class EdgeTreatment
{
    public string ElementId { get; set; } = "";
    public string Side { get; set; } = "Izquierda";
    public string Target { get; set; } = "Exterior";
    public string Kind { get; set; } = "Chaflán";
    public double Size { get; set; } = 1;
}
public sealed class RetainingGroove
{
    public string ElementId { get; set; } = "";
    public string Target { get; set; } = "Exterior";
    public double LocalAxial { get; set; } = 5;
    public double Width { get; set; } = 1.5;
    public double Depth { get; set; } = 1;
}

public static class FinishingGeometry
{
    public static double Bore(Part p,AxialElement e)=>p.DocumentType=="shaft"?MachiningGeometry.ShaftBoreDiameter(p,e):p.Bore;
    public static double FaceX(Part p,EdgeTreatment edge){var e=MachiningGeometry.Element(p,edge.ElementId);return e is null?double.NaN:MachiningGeometry.ElementStart(p,e.Id)+(edge.Side=="Derecha"?e.AxialLength:0);}
    public static double FaceBore(Part p,EdgeTreatment edge)=>MachiningGeometry.InnerRadius(p,FaceX(p,edge)+(edge.Side=="Derecha"?-.002:.002));
    public static AxialElement? Neighbor(Part p,EdgeTreatment edge){int i=p.Elements.ToList().FindIndex(e=>e.Id==edge.ElementId)+(edge.Side=="Derecha"?1:-1);return i>=0&&i<p.Elements.Count?p.Elements[i]:null;}
    public static bool Concave(Part p,EdgeTreatment edge){var e=MachiningGeometry.Element(p,edge.ElementId);var n=Neighbor(p,edge);return edge.Target=="Exterior"&&e is not null&&n is not null&&MachiningGeometry.MachinableOuterRadius(n,0)>e.Diameter/2+.001;}
    public static string Label(EdgeTreatment e)=>$"{(e.Target=="Interior"?"Boca interior · ":"")}{(e.Kind=="Radio"?$"R{e.Size:0.#########}":$"{e.Size:0.#########} × 45°")}";
    public static string Label(RetainingGroove g)=>$"Circlip {(g.Target=="Interior"?"int.":"ext.")} · {g.Width:0.#########} × {g.Depth:0.#########} · inicio {g.LocalAxial:0.#########}";
    public static GeometryValidation Validate(Part p,EdgeTreatment edge)
    {
        var e=MachiningGeometry.Element(p,edge.ElementId);if(e is null)return GeometryValidation.Error("Selecciona un elemento existente.");
        if(edge.Side is not ("Izquierda" or "Derecha")||edge.Target is not ("Exterior" or "Interior")||edge.Kind is not ("Chaflán" or "Radio"))return GeometryValidation.Error("Selecciona cara, borde y acabado válidos.");
        if(!double.IsFinite(edge.Size)||edge.Size<=0||edge.Size>=e.AxialLength/2)return GeometryValidation.Error("La medida debe ser positiva y menor que la mitad de la longitud del elemento.");
        if(p.Edges.Count(x=>x.ElementId==e.Id&&x.Side==edge.Side&&x.Target==edge.Target)>1)return GeometryValidation.Error("Ese borde ya tiene un acabado. Edita el existente.");
        var n=Neighbor(p,edge);double inner=FaceBore(p,edge),outer=MachiningGeometry.MachinableOuterRadius(e,0);
        if(e.Section!="round"||e.FlatEnabled)return GeometryValidation.Error("Este acabado necesita una sección circular sin planificado.");
        if(edge.Target=="Exterior")
        {
            if(e.Type!="body"||e.ExternalThread)return GeometryValidation.Error("El acabado exterior se aplica a cuerpos/bujes circulares sin rosca exterior, no al dentado de la corona.");
            if(n is not null&&(n.Section!="round"||n.FlatEnabled))return GeometryValidation.Error("El cambio de diámetro debe unir secciones circulares.");
            double neighbor=n is null?inner:MachiningGeometry.MachinableOuterRadius(n,0);
            if(Math.Abs(neighbor-outer)<.001)return GeometryValidation.Error("No hay un borde: el diámetro continúa en el elemento vecino.");
            if(neighbor>outer&&edge.Kind!="Radio")return GeometryValidation.Error("En el pie del hombro utiliza un radio. Para chaflán selecciona el cuerpo de mayor diámetro.");
            if(edge.Size>=Math.Abs(outer-neighbor)-.001||edge.Size>=outer-inner-.001)return GeometryValidation.Error("El acabado consume el escalón o alcanza el agujero interior. Reduce la medida.");
            if(neighbor>outer&&edge.Size>=n!.AxialLength/2)return GeometryValidation.Error("El radio no cabe en el elemento vecino.");
        }
        else
        {
            if(inner<=0)return GeometryValidation.Error("No existe agujero/cajeado en esa boca.");
            if(n is not null)return GeometryValidation.Error("Los acabados interiores se aplican por ahora a las bocas extremas accesibles de la pieza.");
            if(edge.Size>=outer-inner-.001)return GeometryValidation.Error("El acabado interior alcanza el contorno exterior.");
            if(p.Recesses.Any(r=>r.Side==edge.Side&&Math.Abs(r.EntranceDiameter-r.BottomDiameter)>.001))return GeometryValidation.Error("El acabado de una boca cónica no está soportado todavía; conserva el cajeado con pendiente.");
            if(p.Recesses.Any(r=>r.Side==edge.Side&&edge.Size>=r.Depth))return GeometryValidation.Error("El acabado supera la profundidad del cajeado.");
        }
        if(p.Grooves.Any(g=>g.ElementId==e.Id&&g.Target==edge.Target&&(edge.Side=="Izquierda"?g.LocalAxial<edge.Size:g.LocalAxial+g.Width>e.AxialLength-edge.Size)))return GeometryValidation.Error("El acabado coincide con una ranura. Sepáralos.");
        return GeometryValidation.Ok("Acabado paramétrico · se aplica al sólido 3D y a las vistas.");
    }
    public static GeometryValidation Validate(Part p,RetainingGroove g)
    {
        var combined=MechanicalChecks.GrooveWall(p,g);if(!combined.IsValid)return combined;
        var e=MachiningGeometry.Element(p,g.ElementId);if(e is null)return GeometryValidation.Error("Selecciona un elemento existente.");
        if(g.Target is not ("Exterior" or "Interior")||e.Section!="round"||e.FlatEnabled)return GeometryValidation.Error("Selecciona un alojamiento circular sin planificado.");
        if(!double.IsFinite(g.LocalAxial)||!double.IsFinite(g.Width)||!double.IsFinite(g.Depth)||g.LocalAxial<=0||g.Width<=0||g.Depth<=0||g.LocalAxial+g.Width>=e.AxialLength)return GeometryValidation.Error("La ranura completa debe quedar dentro del elemento, sin salir por una cara.");
        if(g.Target=="Exterior"&&e.Type!="body")return GeometryValidation.Error("La ranura exterior pertenece a un cuerpo/buje, no al dentado.");
        double start=MachiningGeometry.ElementStart(p,e.Id),a=start+g.LocalAxial,b=a+g.Width;
        double inner=Math.Max(MachiningGeometry.InnerRadius(p,a),MachiningGeometry.InnerRadius(p,b)),outer=MachiningGeometry.MachinableOuterRadius(e,0);
        if(g.Target=="Interior"&&(inner<=0||Math.Abs(MachiningGeometry.InnerRadius(p,a)-MachiningGeometry.InnerRadius(p,b))>.001))return GeometryValidation.Error("La ranura interior necesita un agujero cilíndrico uniforme en su longitud.");
        if(g.Depth>=outer-inner-.001)return GeometryValidation.Error("La ranura atraviesa la pared del elemento.");
        if(p.Grooves.Any(n=>!ReferenceEquals(n,g)&&n.ElementId==g.ElementId&&n.Target==g.Target&&g.LocalAxial<n.LocalAxial+n.Width&&g.LocalAxial+g.Width>n.LocalAxial))return GeometryValidation.Error("Dos ranuras del mismo alojamiento se solapan.");
        foreach(var edge in p.Edges.Where(n=>n.ElementId==e.Id&&n.Target==g.Target))if(edge.Side=="Izquierda"?g.LocalAxial<edge.Size:g.LocalAxial+g.Width>e.AxialLength-edge.Size)return GeometryValidation.Error("La ranura invade el acabado del borde.");
        if(g.Target=="Exterior"&&(p.SetScrews.Any(s=>s.ElementId==e.Id&&s.LocalAxial+MachiningGeometry.ToolRadius(s.Thread)>g.LocalAxial&&s.LocalAxial-MachiningGeometry.ToolRadius(s.Thread)<g.LocalAxial+g.Width)||p.ExtraHoles.Any(h=>h.ElementId==e.Id&&MachiningGeometry.IsRadial(h)&&h.LocalAxial+MachiningGeometry.ToolRadius(h.Size)>g.LocalAxial&&h.LocalAxial-MachiningGeometry.ToolRadius(h.Size)<g.LocalAxial+g.Width)||p.ShaftKeyways.Any(k=>k.ElementId==e.Id&&k.LocalAxial+k.Length>g.LocalAxial&&k.LocalAxial<g.LocalAxial+g.Width)))return GeometryValidation.Error("La ranura coincide axialmente con otro mecanizado. Sepáralos para conservar el alojamiento del anillo.");
        return GeometryValidation.Ok("Ranura rectangular · medidas manuales; no prescribe un anillo normalizado.");
    }
    public static double ExteriorAt(Part p,AxialElement e,double local,double radius)
    {
        foreach(var edge in p.Edges.Where(x=>x.ElementId==e.Id&&x.Target=="Exterior"&&Validate(p,x).IsValid))
        {
            double t=edge.Side=="Izquierda"?local:e.AxialLength-local;if(t<0||t>=edge.Size)continue;bool concave=Concave(p,edge);
            double delta=edge.Kind=="Chaflán"?edge.Size-t:edge.Size-Math.Sqrt(Math.Max(0,edge.Size*edge.Size-Math.Pow(edge.Size-t,2)));
            radius+=concave?delta:-delta;
        }
        foreach(var g in p.Grooves.Where(x=>x.ElementId==e.Id&&x.Target=="Exterior"&&Validate(p,x).IsValid))if(local>=g.LocalAxial&&local<=g.LocalAxial+g.Width)radius-=g.Depth;
        return radius;
    }
    public static double InteriorAt(Part p,AxialElement e,double local,double radius)
    {
        foreach(var edge in p.Edges.Where(x=>x.ElementId==e.Id&&x.Target=="Interior"&&Validate(p,x).IsValid)){double t=edge.Side=="Izquierda"?local:e.AxialLength-local;if(t>=0&&t<edge.Size)radius+=edge.Kind=="Chaflán"?edge.Size-t:edge.Size-Math.Sqrt(Math.Max(0,edge.Size*edge.Size-Math.Pow(edge.Size-t,2)));}
        foreach(var g in p.Grooves.Where(x=>x.ElementId==e.Id&&x.Target=="Interior"&&Validate(p,x).IsValid))if(local>=g.LocalAxial&&local<=g.LocalAxial+g.Width)radius+=g.Depth;
        return radius;
    }
    public static double[] Samples(Part p,AxialElement e)
    {
        var xs=new SortedSet<double>{0,e.AxialLength};foreach(var edge in p.Edges.Where(x=>x.ElementId==e.Id&&Validate(p,x).IsValid))for(int i=0;i<=24;i++){double t=edge.Size*i/24;xs.Add(edge.Side=="Izquierda"?t:e.AxialLength-t);}
        foreach(var g in p.Grooves.Where(x=>x.ElementId==e.Id&&Validate(p,x).IsValid)){xs.Add(g.LocalAxial-.00001);xs.Add(g.LocalAxial);xs.Add(g.LocalAxial+g.Width);xs.Add(g.LocalAxial+g.Width+.00001);}
        double start=MachiningGeometry.ElementStart(p,e.Id),total=MachiningGeometry.TotalLength(p);foreach(var r in p.Recesses){double x=(r.Side=="Izquierda"?r.Depth:total-r.Depth)-start;foreach(double delta in new[]{-.002,0,.002})if(x+delta>0&&x+delta<e.AxialLength)xs.Add(x+delta);}return xs.ToArray();
    }
}

public partial class MainWindow
{
    void AddEdge_Click(object sender,RoutedEventArgs args){if(current.Elements.Count==0)return;var e=AxialList.SelectedItem as AxialElement??current.Elements[0];current.Edges.Add(new EdgeTreatment{ElementId=e.Id,Target=e.Type=="crown"?"Interior":"Exterior",Side=frontFace=="left"?"Izquierda":"Derecha"});RenderFinishing();}
    void AddGroove_Click(object sender,RoutedEventArgs args){if(current.Elements.Count==0)return;var e=AxialList.SelectedItem as AxialElement??current.Elements[0];current.Grooves.Add(new RetainingGroove{ElementId=e.Id,Target=e.Type=="crown"?"Interior":"Exterior",LocalAxial=e.AxialLength/2,Width=Math.Min(1.5,e.AxialLength/4),Depth=.5});RenderFinishing();}
    void RenderFinishing()
    {
        if(!IsInitialized)return;var target=current.DocumentType=="shaft"?ShaftFinishingPanel:FinishingPanel;target.Children.Clear();
        foreach(var edge in current.Edges.ToList())
        {
            var card=Card();var panel=new StackPanel();var remove=RemoveButton();remove.Click+=(_,_)=>{current.Edges.Remove(edge);RenderFinishing();RefreshDrawingOnly();};panel.Children.Add(CardHeader("Borde · chaflán / radio",remove));
            var el=new ComboBox{ItemsSource=current.Elements,DisplayMemberPath=nameof(AxialElement.MachiningDisplay),SelectedItem=MachiningGeometry.Element(current,edge.ElementId)};panel.Children.Add(Field("Elemento",el));
            var row=FieldsGrid(3);var side=new ComboBox{ItemsSource=new[]{"Izquierda","Derecha"},SelectedItem=edge.Side};var location=new ComboBox{ItemsSource=new[]{"Exterior","Interior"},SelectedItem=edge.Target};var kind=new ComboBox{ItemsSource=new[]{"Chaflán","Radio"},SelectedItem=edge.Kind};AddGrid(row,Field("Cara / hombro",side),0);AddGrid(row,Field("Borde",location),1);AddGrid(row,Field("Acabado",kind),2);panel.Children.Add(row);
            var size=Box(edge.Size.ToString("0.#########"));size.Width=120;size.HorizontalAlignment=HorizontalAlignment.Left;panel.Children.Add(Field("Tamaño (mm) · chaflán a 45° / radio R",size));var status=ValidationText();panel.Children.Add(status);
            void Validate(){PaintValidation(card,status,FinishingGeometry.Validate(current,edge));RefreshDrawingOnly();}
            el.SelectionChanged+=(_,_)=>{if(el.SelectedItem is AxialElement e)edge.ElementId=e.Id;Validate();};side.SelectionChanged+=(_,_)=>{edge.Side=side.SelectedItem as string??"";Validate();};location.SelectionChanged+=(_,_)=>{edge.Target=location.SelectedItem as string??"";Validate();};kind.SelectionChanged+=(_,_)=>{edge.Kind=kind.SelectedItem as string??"";Validate();};size.TextChanged+=(_,_)=>{edge.Size=NumericInput.TryParse(size.Text,out var n)?n:double.NaN;Validate();};card.Child=panel;target.Children.Add(card);Validate();
        }
        foreach(var groove in current.Grooves.ToList())
        {
            var card=Card();var panel=new StackPanel();var remove=RemoveButton();remove.Click+=(_,_)=>{current.Grooves.Remove(groove);RenderFinishing();RefreshDrawingOnly();};panel.Children.Add(CardHeader("Ranura para anillo de retención",remove));
            var first=FieldsGrid(2);var el=new ComboBox{ItemsSource=current.Elements,DisplayMemberPath=nameof(AxialElement.MachiningDisplay),SelectedItem=MachiningGeometry.Element(current,groove.ElementId)};var location=new ComboBox{ItemsSource=new[]{"Exterior","Interior"},SelectedItem=groove.Target};AddGrid(first,Field("Elemento",el),0);AddGrid(first,Field("Alojamiento",location),1);panel.Children.Add(first);
            var row=FieldsGrid(3);var axial=Box(groove.LocalAxial.ToString("0.#########"));var width=Box(groove.Width.ToString("0.#########"));var depth=Box(groove.Depth.ToString("0.#########"));AddGrid(row,Field("Inicio en el elemento (mm)",axial),0);AddGrid(row,Field("Ancho (mm)",width),1);AddGrid(row,Field("Profundidad radial (mm)",depth),2);panel.Children.Add(row);var status=ValidationText();panel.Children.Add(status);
            void Validate(){PaintValidation(card,status,FinishingGeometry.Validate(current,groove));RefreshDrawingOnly();}
            el.SelectionChanged+=(_,_)=>{if(el.SelectedItem is AxialElement e)groove.ElementId=e.Id;Validate();};location.SelectionChanged+=(_,_)=>{groove.Target=location.SelectedItem as string??"";Validate();};axial.TextChanged+=(_,_)=>{groove.LocalAxial=NumericInput.TryParse(axial.Text,out var n)?n:double.NaN;Validate();};width.TextChanged+=(_,_)=>{groove.Width=NumericInput.TryParse(width.Text,out var n)?n:double.NaN;Validate();};depth.TextChanged+=(_,_)=>{groove.Depth=NumericInput.TryParse(depth.Text,out var n)?n:double.NaN;Validate();};card.Child=panel;target.Children.Add(card);Validate();
        }
        if(current.Edges.Count+current.Grooves.Count==0)target.Children.Add(EmptyText("Sin acabados ni ranuras. Las medidas se expresan en milímetros."));
    }
}
