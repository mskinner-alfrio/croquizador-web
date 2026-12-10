using System.Windows;
using System.Windows.Controls;

namespace CroquizadorWpf;

public static class InternalThreads
{
    public static void NormalizeInactive(ExtraHole h)
    {
        static double Clean(double v,double fallback=0)=>double.IsFinite(v)&&v>=0?v:fallback;
        if(h.Kind!="Rosca"){h.ThreadPitch=Clean(h.ThreadPitch);h.ThreadLength=Clean(h.ThreadLength);}
        if(h.Kind=="Pasante")h.Depth=Clean(h.Depth,5);
        if(MachiningGeometry.IsRadial(h))h.Radius=Clean(h.Radius);else h.LocalAxial=Clean(h.LocalAxial);
    }
    public static void OptionsChanged(ExtraHole h)
    {
        if(h.Kind!="Pasante"||MachiningGeometry.IsRadial(h))h.ThroughWholePart=false;
        NormalizeInactive(h);
    }
    public static double Pitch(ExtraHole h)=>h.ThreadPitch!=0?h.ThreadPitch:MetricThreadCatalog.Find(MachiningGeometry.ToolRadius(h.Size)*2)?.Coarse??0;
    public static double Length(ExtraHole h)=>h.ThreadLength!=0?h.ThreadLength:h.Depth;
    public static string Label(ExtraHole h)=>$"M{h.Size.TrimStart('M','m','Ø')} × {Pitch(h):0.#########}{(h.ThreadLeftHand?" LH":"")} · rosca L{Length(h):0.#########}";
    public static GeometryValidation Validate(ExtraHole h)
    {
        if(h.Kind!="Rosca")return GeometryValidation.Ok();double diameter=MachiningGeometry.ToolRadius(h.Size)*2,pitch=Pitch(h),length=Length(h);var row=MetricThreadCatalog.Find(diameter);
        if(!double.IsFinite(h.ThreadPitch)||!double.IsFinite(h.ThreadLength)||h.ThreadPitch<0||h.ThreadLength<0||!double.IsFinite(pitch)||pitch<=0||pitch>=diameter/2)return GeometryValidation.Error("Indica un paso de rosca interior positivo compatible con la métrica.");
        if(h.ThreadKind is not ("Paso normal" or "Paso fino" or "Paso especial"))return GeometryValidation.Error("Selecciona el tipo de paso.");
        bool standard=h.ThreadKind=="Paso especial"||h.ThreadKind=="Paso normal"&&row?.Coarse is double coarse&&Math.Abs(coarse-pitch)<1e-8||h.ThreadKind=="Paso fino"&&row is not null&&row.Fine.Any(p=>Math.Abs(p-pitch)<1e-8);
        if(!standard)return GeometryValidation.Error("Ese paso no coincide con la tabla. Selecciona uno disponible o marca paso especial.");
        if(!double.IsFinite(length)||length<=0||length>h.Depth+.001)return GeometryValidation.Error("La longitud roscada debe ser positiva y no superar la profundidad del taladro.");
        return GeometryValidation.Ok("Rosca interior · longitud roscada independiente del taladro.");
    }
}

public partial class MainWindow
{
    Action RenderInternalThreadEditor(StackPanel panel,ExtraHole h,Action validate)
    {
        var through=new CheckBox{Content="Pasante por toda la pieza (no solo este elemento)",IsChecked=h.ThroughWholePart,Margin=new Thickness(0,5,0,8)};panel.Children.Add(through);
        var section=new StackPanel();var card=Card();card.Child=section;panel.Children.Add(card);
        var row=FieldsGrid(2);var kind=new ComboBox{ItemsSource=new[]{"Paso normal","Paso fino","Paso especial"},SelectedItem=h.ThreadKind};var pitch=Box(InternalThreads.Pitch(h).ToString("0.#########"));AddGrid(row,Field("Tipo de paso",kind),0);AddGrid(row,Field("Paso (mm)",pitch),1);section.Children.Add(row);
        var fine=new ComboBox();var fineField=Field("Pasos finos disponibles (mm)",fine);section.Children.Add(fineField);
        var bottom=FieldsGrid(2);var length=Box(InternalThreads.Length(h).ToString("0.#########"));var inverse=new CheckBox{Content="Rosca invertida (izquierda)",IsChecked=h.ThreadLeftHand,Margin=new Thickness(4,22,0,0)};AddGrid(bottom,Field("Longitud roscada (mm)",length),0);AddGrid(bottom,inverse,1);section.Children.Add(bottom);section.Children.Add(InfoTag("El Ø es la métrica nominal. El 3D representa el alojamiento de forma simplificada, sin hélice ni diámetro de broca calculado. La profundidad de taladro incluye el espacio sin roscar."));
        string previousKind=h.Kind;bool changing=false;double previous=MachiningGeometry.ToolRadius(h.Size)*2;
        void Sync(){changing=true;var standard=MetricThreadCatalog.Find(MachiningGeometry.ToolRadius(h.Size)*2);kind.SelectedItem=h.ThreadKind;pitch.Text=InternalThreads.Pitch(h).ToString("0.#########");fine.ItemsSource=standard?.Fine.Select(p=>p.ToString("0.#########")).ToArray();fine.SelectedItem=pitch.Text;fineField.Visibility=h.ThreadKind=="Paso fino"&&standard?.Fine.Length>1?Visibility.Visible:Visibility.Collapsed;changing=false;}
        bool Select(string choice){var standard=MetricThreadCatalog.Find(MachiningGeometry.ToolRadius(h.Size)*2);double? value=choice=="Paso normal"?standard?.Coarse:choice=="Paso fino"&&standard?.Fine.Length>0?standard.Fine[0]:null;if(value is null)return false;h.ThreadKind=choice;h.ThreadPitch=value.Value;return true;}
        void UpdateVisibility(){if(previousKind!=h.Kind){previousKind=h.Kind;Sync();changing=true;length.Text=InternalThreads.Length(h).ToString("0.#########");changing=false;}if(through.IsChecked!=h.ThroughWholePart)through.IsChecked=h.ThroughWholePart;through.Visibility=h.Kind=="Pasante"&&!MachiningGeometry.IsRadial(h)?Visibility.Visible:Visibility.Collapsed;section.Visibility=h.Kind=="Rosca"?Visibility.Visible:Visibility.Collapsed;card.Visibility=section.Visibility;if(h.Kind=="Rosca"&&h.ThreadLength==0){h.ThreadLength=h.Depth;changing=true;length.Text=h.ThreadLength.ToString("0.#########");changing=false;}double nominal=MachiningGeometry.ToolRadius(h.Size)*2;if(nominal!=previous){previous=nominal;if(h.ThreadKind!="Paso especial"&&!Select(h.ThreadKind))h.ThreadKind="Paso especial";Sync();}}
        through.Checked+=(_,_)=>{h.ThroughWholePart=true;validate();};through.Unchecked+=(_,_)=>{h.ThroughWholePart=false;validate();};kind.SelectionChanged+=(_,_)=>{if(changing)return;string choice=kind.SelectedItem as string??"Paso especial";if(choice=="Paso especial")h.ThreadKind=choice;else if(!Select(choice))h.ThreadKind="Paso especial";Sync();validate();};pitch.TextChanged+=(_,_)=>{if(changing)return;h.ThreadPitch=NumericInput.TryParse(pitch.Text,out var n)&&n>0?n:double.NaN;h.ThreadKind="Paso especial";changing=true;kind.SelectedItem=h.ThreadKind;fineField.Visibility=Visibility.Collapsed;changing=false;validate();};fine.SelectionChanged+=(_,_)=>{if(changing||fine.SelectedItem is not string s)return;if(NumericInput.TryParse(s,out var n)){h.ThreadPitch=n;h.ThreadKind="Paso fino";Sync();validate();}};length.TextChanged+=(_,_)=>{if(changing)return;h.ThreadLength=NumericInput.TryParse(length.Text,out var n)&&n>0?n:double.NaN;validate();};inverse.Checked+=(_,_)=>{h.ThreadLeftHand=true;validate();};inverse.Unchecked+=(_,_)=>{h.ThreadLeftHand=false;validate();};Sync();UpdateVisibility();return UpdateVisibility;
    }
}
