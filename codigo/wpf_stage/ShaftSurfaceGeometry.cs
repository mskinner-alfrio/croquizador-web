using System.Windows;
using System.Windows.Media;

namespace CroquizadorWpf;

public static class ShaftSurfaceGeometry
{
    public static string ThreadLabel(AxialElement e)=>$"Rosca M{e.Diameter:0.#########} × {e.ThreadPitch:0.#########}{(e.ThreadLeftHand?" LH":"")} · {e.ThreadKind.ToLowerInvariant()}";
    public static GeometryValidation Validate(Part part,AxialElement e)
    {
        if(!e.FlatEnabled&&!e.ExternalThread)return GeometryValidation.Ok();
        if(part.DocumentType!="shaft"||e.Type!="body"||e.Section!="round")return GeometryValidation.Error("El planificado y la rosca exterior necesitan un tramo circular de eje.");
        if(e.FlatEnabled)
        {
            if(!double.IsFinite(e.FlatRemaining)||e.FlatRemaining<=e.Diameter/2+.001||e.FlatRemaining>=e.Diameter-.001)return GeometryValidation.Error($"La medida restante debe ser mayor que {e.Diameter/2:0.#########} y menor que Ø{e.Diameter:0.#########}, conservando el eje del tramo.");
            if(!double.IsFinite(e.FlatAngle)||Math.Abs(e.FlatAngle)>36000)return GeometryValidation.Error("Orientación del planificado no válida.");
            var bore=MachiningGeometry.ValidateShaftBore(part,e,MachiningGeometry.ShaftBoreDiameter(part,e));if(!bore.IsValid)return bore;
            double start=MachiningGeometry.ElementStart(part,e.Id),end=start+e.AxialLength,offset=e.FlatRemaining-e.Diameter/2;
            foreach(var r in part.Recesses)
            {
                double a=r.Side.StartsWith("Izq")?start:MachiningGeometry.TotalLength(part)-end;
                double b=r.Side.StartsWith("Izq")?end:MachiningGeometry.TotalLength(part)-start;
                if(a>=r.Depth)continue;double Radius(double x)=>(r.EntranceDiameter+(r.BottomDiameter-r.EntranceDiameter)*x/r.Depth)/2;
                if(Math.Max(Radius(Math.Max(0,a)),Radius(Math.Min(r.Depth,b)))>=offset-.001)return GeometryValidation.Error("El planificado alcanza un cajeado interior del tramo.");
            }
            foreach(var k in part.ShaftKeyways.Where(k=>k.ElementId==e.Id))
            {
                double a=(k.Angle-e.FlatAngle)*Math.PI/180;
                if(Math.Cos(a)*e.Diameter/2+Math.Abs(Math.Sin(a))*k.Width/2>offset+.001)return GeometryValidation.Error("El chavetero coincide con la zona eliminada por el planificado. Cambia su orientación o utiliza otro tramo.");
            }
            if(part.ShaftInternalKeyway)
            {
                double radius=MachiningGeometry.ShaftBoreDiameter(part,e)/2,a=e.FlatAngle*Math.PI/180;
                if(radius>0&&Math.Cos(a)*(radius+part.KeyDepth)+Math.Abs(Math.Sin(a))*part.KeyWidth/2>=offset-.001)return GeometryValidation.Error("El chavetero interior alcanza el plano exterior.");
            }
        }
        if(e.ExternalThread&&(!double.IsFinite(e.ThreadPitch)||e.ThreadPitch<=0||e.ThreadPitch>=e.Diameter/2||e.ThreadKind is not ("Paso normal" or "Paso fino" or "Paso especial")))return GeometryValidation.Error("Introduce un paso positivo compatible con el diámetro y un tipo de paso válido.");
        if(e.ExternalThread&&!MetricThreadCatalog.IsStandard(e))return GeometryValidation.Error("El paso no coincide con la tabla de esta métrica. Selecciona un paso normal/fino disponible o indícalo como paso especial.");
        if(e.ExternalThread)
        {
            var bore=MachiningGeometry.ValidateShaftBore(part,e,MachiningGeometry.ShaftBoreDiameter(part,e));if(!bore.IsValid)return bore;
            double start=MachiningGeometry.ElementStart(part,e.Id),end=start+e.AxialLength,total=MachiningGeometry.TotalLength(part),root=MachiningGeometry.ThreadRootDiameter(e);
            foreach(var r in part.Recesses){double a=r.Side.StartsWith("Izq")?start:total-end,b=r.Side.StartsWith("Izq")?end:total-start;if(a>=r.Depth)continue;double Diameter(double x)=>r.EntranceDiameter+(r.BottomDiameter-r.EntranceDiameter)*x/r.Depth;if(Math.Max(Diameter(Math.Max(0,a)),Diameter(Math.Min(r.Depth,b)))>=root-.001)return GeometryValidation.Error($"El cajeado alcanza el fondo teórico de la rosca (Ø{root:0.#########}).");}
        }
        return GeometryValidation.Ok(e.FlatEnabled?$"Bruto Ø{e.Diameter:0.#########} · restante {e.FlatRemaining:0.#########} · rebaje {e.Diameter-e.FlatRemaining:0.#########} mm":"Rosca exterior con marcas transversales en vistas, 3D y plano.");
    }
    // Y horizontal, Z upward. Include exact chord ends and circular extrema.
    public static List<Point> Contour(AxialElement e)
    {
        double r=e.Diameter/2;var angles=Enumerable.Range(0,360).Select(i=>i*Math.PI/180).ToList();
        double c=e.FlatRemaining-r,a=e.FlatAngle*Math.PI/180;
        if(e.FlatEnabled&&c>0&&c<r){double b=Math.Acos(c/r);angles.Add((a-b+4*Math.PI)%(2*Math.PI));angles.Add((a+b+4*Math.PI)%(2*Math.PI));}
        return angles.Order().Select(t=>new Point(Math.Sin(t)*r,Math.Cos(t)*r)).Where(p=>!e.FlatEnabled||p.X*Math.Sin(a)+p.Y*Math.Cos(a)<=c+1e-8).ToList();
    }
    public static Geometry Front(AxialElement e,double cx,double cy,double scale,double mirror=1)
    {
        var points=Contour(e);var geometry=new StreamGeometry();using(var path=geometry.Open())for(int i=0;i<points.Count;i++){var p=new Point(cx+mirror*points[i].X*scale,cy-points[i].Y*scale);if(i==0)path.BeginFigure(p,true,true);else path.LineTo(p,true,false);}geometry.Freeze();return geometry;
    }
    public static (double Top,double Bottom) Extents(AxialElement e)
    {
        if(!e.FlatEnabled)return(e.Diameter/2,-e.Diameter/2);var points=Contour(e);return points.Count>0?(points.Max(p=>p.Y),points.Min(p=>p.Y)):(e.Diameter/2,-e.Diameter/2);
    }
    public static bool ContainsDisk(AxialElement e,double angle,double radius,double tool)
    {
        double r=e.Diameter/2;if(radius+tool>r+.001)return false;
        return !e.FlatEnabled||radius*Math.Cos((angle-e.FlatAngle)*Math.PI/180)+tool<=e.FlatRemaining-r+.001;
    }
}

public partial class MainWindow
{
    Action? shaftSurfaceRefresh;
    void RenderShaftSurfaceEditor(System.Windows.Controls.StackPanel target,AxialElement item)
    {
        var flatCard=Card();var flatPanel=new System.Windows.Controls.StackPanel();
        var flat=new System.Windows.Controls.CheckBox{Content="Planificado / medialuna",IsChecked=item.FlatEnabled,IsEnabled=item.Section=="round"||item.FlatEnabled,FontWeight=FontWeights.SemiBold};flatPanel.Children.Add(flat);
        var remaining=Box(item.FlatRemaining.ToString("0.#########"));remaining.Width=125;remaining.HorizontalAlignment=HorizontalAlignment.Left;
        var angle=Box(item.FlatAngle.ToString("0.#########"));angle.Width=125;angle.HorizontalAlignment=HorizontalAlignment.Left;
        var fields=new System.Windows.Controls.StackPanel();fields.Children.Add(Field("Medida restante (mm)",remaining));fields.Children.Add(Field("Orientación (°) · 0 arriba / 90 derecha",angle));fields.Children.Add(InfoTag("Medida desde la cara plana hasta el lado opuesto. Se aplica a toda la longitud del tramo."));flatPanel.Children.Add(fields);
        var status=ValidationText();flatPanel.Children.Add(status);flatCard.Child=flatPanel;target.Children.Add(flatCard);
        var threadCard=Card();var threadPanel=new System.Windows.Controls.StackPanel();
        var thread=new System.Windows.Controls.CheckBox{Content="Rosca exterior en todo el tramo",IsChecked=item.ExternalThread,IsEnabled=item.Section=="round"||item.ExternalThread,FontWeight=FontWeights.SemiBold};threadPanel.Children.Add(thread);
        var pitch=Box(item.ThreadPitch.ToString("0.#########"));pitch.Width=125;pitch.HorizontalAlignment=HorizontalAlignment.Left;
        if(item.ExternalThread&&!MetricThreadCatalog.IsStandard(item))item.ThreadKind="Paso especial";
        var kind=new System.Windows.Controls.ComboBox{ItemsSource=new[]{"Paso normal","Paso fino","Paso especial"},SelectedItem=item.ThreadKind,Width=180,HorizontalAlignment=HorizontalAlignment.Left};
        var inverse=new System.Windows.Controls.CheckBox{Content="Rosca invertida (izquierda)",IsChecked=item.ThreadLeftHand,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(16,8,0,0)};
        var pitchRow=new System.Windows.Controls.StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal};pitchRow.Children.Add(pitch);pitchRow.Children.Add(inverse);
        var fine=new System.Windows.Controls.ComboBox{Width=125,HorizontalAlignment=HorizontalAlignment.Left};var fineField=Field("Pasos finos disponibles (mm)",fine);
        var tableInfo=InfoTag("");bool changing=false;double previousDiameter=item.Diameter;
        var metric=InfoTag($"Métrica M{item.Diameter:0.#########} · nominal = diámetro del tramo");
        var threadFields=new System.Windows.Controls.StackPanel();threadFields.Children.Add(metric);threadFields.Children.Add(Field("Tipo de paso",kind));threadFields.Children.Add(Field("Paso (mm)",new System.Windows.Controls.ContentControl{Content=pitchRow}));threadFields.Children.Add(fineField);threadFields.Children.Add(tableInfo);threadFields.Children.Add(InfoTag("Rayado transversal en vistas, 3D y plano. Rosca invertida = izquierda (LH). Representación simplificada, no hélice exacta."));threadPanel.Children.Add(threadFields);threadCard.Child=threadPanel;target.Children.Add(threadCard);
        void Sync(){changing=true;var row=MetricThreadCatalog.Find(item.Diameter);kind.SelectedItem=item.ThreadKind;pitch.Text=item.ThreadPitch.ToString("0.#########");fine.ItemsSource=row?.Fine.Select(p=>p.ToString("0.#########")).ToArray();fine.SelectedItem=item.ThreadPitch.ToString("0.#########");fineField.Visibility=item.ThreadKind=="Paso fino"&&row?.Fine.Length>1?Visibility.Visible:Visibility.Collapsed;((System.Windows.Controls.TextBlock)tableInfo.Child).Text=row is null?"Métrica no incluida en la tabla: introduce un paso especial, sin aproximar a otra métrica.":$"{MetricThreadCatalog.Source} · Normal: {(row.Coarse is double p?p.ToString("0.#########"):"no disponible")} mm · Finos: {(row.Fine.Length>0?string.Join(" / ",row.Fine.Select(p=>p.ToString("0.#########"))):"no incluidos")}";changing=false;}
        void Validate(){if(previousDiameter!=item.Diameter){previousDiameter=item.Diameter;if(item.ExternalThread&&item.ThreadKind!="Paso especial"&&!MetricThreadCatalog.Select(item,item.ThreadKind,true))item.ThreadKind="Paso especial";Sync();}fields.Visibility=item.FlatEnabled?Visibility.Visible:Visibility.Collapsed;threadFields.Visibility=item.ExternalThread?Visibility.Visible:Visibility.Collapsed;((System.Windows.Controls.TextBlock)metric.Child).Text=$"Métrica M{item.Diameter:0.#########} · nominal = diámetro del tramo";PaintValidation(flatCard,status,ShaftSurfaceGeometry.Validate(current,item));AxialList.Items.Refresh();RefreshDrawingOnly();}
        shaftSurfaceRefresh=Validate;
        flat.Checked+=(_,_)=>{item.FlatEnabled=true;if(item.FlatRemaining<=item.Diameter/2||item.FlatRemaining>=item.Diameter){item.FlatRemaining=item.Diameter*.8;remaining.Text=item.FlatRemaining.ToString("0.#########");}Validate();};flat.Unchecked+=(_,_)=>{item.FlatEnabled=false;Validate();};thread.Checked+=(_,_)=>{item.ExternalThread=true;if(item.ThreadKind!="Paso especial"&&!MetricThreadCatalog.Select(item,item.ThreadKind,true)){if(!MetricThreadCatalog.Select(item,"Paso fino"))item.ThreadKind="Paso especial";}Sync();Validate();};thread.Unchecked+=(_,_)=>{item.ExternalThread=false;Validate();};
        remaining.TextChanged+=(_,_)=>{item.FlatRemaining=NumericInput.TryParse(remaining.Text,out var v)&&double.IsFinite(v)?v:-1;Validate();};angle.TextChanged+=(_,_)=>{item.FlatAngle=NumericInput.TryParse(angle.Text,out var v)&&double.IsFinite(v)?v:-100001;Validate();};
        pitch.TextChanged+=(_,_)=>{if(changing)return;double value=NumericInput.TryParse(pitch.Text,out var v)&&double.IsFinite(v)?v:-1;if(value!=item.ThreadPitch){item.ThreadPitch=value;item.ThreadKind="Paso especial";changing=true;kind.SelectedItem=item.ThreadKind;fineField.Visibility=Visibility.Collapsed;changing=false;}Validate();};
        kind.SelectionChanged+=(_,_)=>{if(changing)return;string choice=kind.SelectedItem as string??"Paso especial";if(choice=="Paso especial")item.ThreadKind=choice;else if(!MetricThreadCatalog.Select(item,choice))item.ThreadKind="Paso especial";Sync();Validate();};
        fine.SelectionChanged+=(_,_)=>{if(changing||fine.SelectedItem is not string text)return;if(NumericInput.TryParse(text,out var p)){item.ThreadPitch=p;item.ThreadKind="Paso fino";Sync();Validate();}};
        inverse.Checked+=(_,_)=>{item.ThreadLeftHand=true;Validate();};inverse.Unchecked+=(_,_)=>{item.ThreadLeftHand=false;Validate();};Sync();Validate();
    }
}
