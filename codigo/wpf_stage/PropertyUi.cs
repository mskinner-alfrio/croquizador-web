using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CroquizadorWpf;

/// <summary>Iconos de trazo (24×24) y piezas visuales del panel de propiedades técnicas.
/// Solo presentación: no cambia datos ni validaciones.</summary>
public static class PropertyUi
{
    static Geometry G(string data){var g=Geometry.Parse(data);g.Freeze();return g;}
    // Pestañas
    public static readonly Geometry Element=G("M4,7 L12,3 L20,7 L20,17 L12,21 L4,17 Z M4,7 L12,11 L20,7 M12,11 L12,21");
    public static readonly Geometry Bore=G("M12,3 A9,9 0 1 1 11.99,3 Z M12,8 A4,4 0 1 1 11.99,8 Z");
    public static readonly Geometry Machining=G("M9,3 L15,3 L15,8 L9,8 Z M10,8 L10,15 L12,20 L14,15 L14,8 M10,10.5 L14,12.5 M10,13.5 L14,15");
    public static readonly Geometry Finish=G("M12,3 L20,9 L12,21 L4,9 Z M4,9 L20,9 M9,9 L12,21 L15,9 M8,3.5 L9,9 M16,3.5 L15,9");
    // Campos
    public static readonly Geometry Diameter=G("M12,4 A8,8 0 1 1 11.99,4 Z M5,19 L19,5");
    public static readonly Geometry Length=G("M3,12 L21,12 M3,12 L7,8 M3,12 L7,16 M21,12 L17,8 M21,12 L17,16");
    public static readonly Geometry Width=G("M4,4 L4,20 M20,4 L20,20 M7,12 L17,12 M7,12 L10,9 M7,12 L10,15 M17,12 L14,9 M17,12 L14,15");
    public static readonly Geometry Depth=G("M12,3 L12,16 M8,12 L12,16 L16,12 M5,20 L19,20");
    public static readonly Geometry Angle=G("M4,20 L20,20 M4,20 L15,6 M11,20 A7,7 0 0 0 8.5,14.5");
    public static readonly Geometry Thread=G("M7,4 L17,4 L22,12 L17,20 L7,20 L2,12 Z M12,9 A3,3 0 1 1 11.99,9 Z");
    public static readonly Geometry Ruler=G("M3,8 L21,8 L21,16 L3,16 Z M7,8 L7,11 M11,8 L11,12.5 M15,8 L15,11 M18.5,8 L18.5,12.5");
    public static readonly Geometry Face=G("M6,4 L6,20 M10,12 L20,12 M16,8 L20,12 L16,16");
    public static readonly Geometry Tag=G("M3,12 L11,4 L20,4 L20,13 L12,21 Z M16,7.5 A1,1 0 1 1 15.99,7.5 Z");
    public static readonly Geometry List=G("M9,6 L20,6 M9,12 L20,12 M9,18 L20,18 M4,5 L6,5 L6,7 L4,7 Z M4,11 L6,11 L6,13 L4,13 Z M4,17 L6,17 L6,19 L4,19 Z");
    public static readonly Geometry Teeth=G("M12,8 A4,4 0 1 1 11.99,8 Z M12,2 L12,5 M12,19 L12,22 M2,12 L5,12 M19,12 L22,12 M4.9,4.9 L7,7 M17,17 L19.1,19.1 M4.9,19.1 L7,17 M17,7 L19.1,4.9");
    public static readonly Geometry Chain=G("M3,9 L11,9 L11,15 L3,15 Z M13,9 L21,9 L21,15 L13,15 Z M8,12 L16,12");
    public static readonly Geometry Radius=G("M4,20 L4,11 A7,7 0 0 1 11,4 L20,4 M4,20 L11,13");
    public static readonly Geometry Material=G("M12,3 L21,8 L12,13 L3,8 Z M3,12 L12,17 L21,12 M3,16 L12,21 L21,16");
    public static readonly Geometry Screw=G("M8,3 L16,3 L16,7 L8,7 Z M10,7 L10,21 L14,21 L14,7 M10,10 L14,12 M10,14 L14,16 M10,18 L14,20");
    public static readonly Geometry Hole=G("M12,4 A8,8 0 1 1 11.99,4 Z M12,9 L12,15 M9,12 L15,12");
    public static readonly Geometry Keyway=G("M12,4 A8,8 0 1 1 11.99,4 Z M10,4.3 L10,8.5 L14,8.5 L14,4.3");
    public static readonly Geometry Recess=G("M4,4 L4,20 L20,20 M4,8 L13,8 L13,16 L4,16");
    public static readonly Geometry Chamfer=G("M4,20 L4,10 L10,4 L20,4");
    public static readonly Geometry Groove=G("M3,7 L21,7 M3,17 L21,17 M9,7 L9,11 L15,11 L15,7");
    public static readonly Geometry Dot=G("M12,9 A3,3 0 1 1 11.99,9 Z");

    public static readonly Brush Accent=Frozen(Color.FromRgb(22,136,212));
    public static readonly Brush Muted=Frozen(Color.FromRgb(90,116,138));
    public static readonly Brush Soft=Frozen(Color.FromRgb(232,243,252));
    static Brush Frozen(Color c){var b=new SolidColorBrush(c);b.Freeze();return b;}

    public static Path Icon(Geometry data,double size=16,Brush? stroke=null)=>new()
    {
        Data=data,Stroke=stroke??Accent,StrokeThickness=1.7,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
        Width=size,Height=size,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center,SnapsToDevicePixels=true
    };

    /// <summary>Icono según el significado de la etiqueta del campo.</summary>
    public static Geometry IconFor(string label)
    {
        string t=label.ToLowerInvariant();
        bool Has(params string[] words)=>words.Any(t.Contains);
        if(Has("rosca","métrica","paso"))return t.Contains("paso")&&!t.Contains("rosca")?Ruler:Thread;
        if(Has("ángulo","orientación"))return Angle;
        if(Has("profundidad"))return Depth;
        if(Has("radio al eje","radio"))return Radius;
        if(Has("ø","diámetro","agujero","lado (mm)","medida restante"))return Diameter;
        if(Has("longitud","largo"))return Length;
        if(Has("ancho"))return Width;
        if(Has("posición","desde","inicio"))return Ruler;
        if(Has("cara","entrada","alojamiento","borde"))return Face;
        if(Has("dientes","módulo"))return Teeth;
        if(Has("familia","cadena","norma","referencia"))return Chain;
        if(Has("nombre"))return Tag;
        if(Has("material","tratamiento","dureza"))return Material;
        if(Has("tamaño","acabado"))return Chamfer;
        if(Has("cuerpo","tramo","elemento"))return Element;
        if(Has("sección","tipo"))return List;
        return Dot;
    }

    public static Geometry IconForCard(string title)
    {
        string t=title.ToLowerInvariant();
        if(t.Contains("prisionero"))return Screw;
        if(t.Contains("chavetero"))return Keyway;
        if(t.Contains("cajeado"))return Recess;
        if(t.Contains("ranura")||t.Contains("anillo"))return Groove;
        if(t.Contains("chaflán")||t.Contains("borde")||t.Contains("radio"))return Chamfer;
        if(t.Contains("taladro")||t.Contains("rosca"))return Hole;
        return Element;
    }

    /// <summary>Etiqueta con icono encima del control.</summary>
    public static StackPanel Field(string label,FrameworkElement control)
    {
        if(control is ComboBox combo&&!string.IsNullOrEmpty(combo.DisplayMemberPath))
        {
            // La plantilla blanca del desplegable no aplica DisplayMemberPath al elemento elegido.
            var path=combo.DisplayMemberPath;combo.DisplayMemberPath="";
            var text=new FrameworkElementFactory(typeof(TextBlock));text.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(path));text.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
            combo.ItemTemplate=new DataTemplate{VisualTree=text};
        }
        control.Margin=new Thickness(0,2,0,4);
        var head=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(1,0,0,0)};
        head.Children.Add(Icon(IconFor(label),13));
        head.Children.Add(new TextBlock{Text=label,FontSize=11,Foreground=Muted,Margin=new Thickness(5,0,0,0),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
        return new StackPanel{Margin=new Thickness(0,0,8,0),Children={head,control}};
    }

    /// <summary>Círculo con icono para la cabecera de cada tarjeta de mecanizado.</summary>
    public static Border Badge(Geometry icon)=>new(){Width=24,Height=24,CornerRadius=new CornerRadius(12),Background=Soft,Margin=new Thickness(0,0,7,0),Child=Icon(icon,14)};

    /// <summary>Reorganiza pares «etiqueta + control» en una rejilla de dos columnas.
    /// Lo que no es un par (avisos, tarjetas) ocupa la fila completa.</summary>
    public static void Compact(Panel target,int columns=2)
    {
        var items=target.Children.Cast<UIElement>().ToList();
        if(items.Count<2)return;
        target.Children.Clear();
        var grid=new Grid();for(int i=0;i<columns;i++)grid.ColumnDefinitions.Add(new ColumnDefinition());
        int row=-1,col=columns;
        void NewRow(){grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});row++;col=0;}
        for(int i=0;i<items.Count;i++)
        {
            if(items[i] is TextBlock label&&Equals(label.Tag,"label")&&i+1<items.Count&&items[i+1] is FrameworkElement control&&!(control is TextBlock tb&&Equals(tb.Tag,"label")))
            {
                if(col>=columns)NewRow();
                var field=Field(label.Text,control);Grid.SetRow(field,row);Grid.SetColumn(field,col++);grid.Children.Add(field);i++;
            }
            else
            {
                NewRow();Grid.SetRow(items[i],row);Grid.SetColumnSpan(items[i],columns);grid.Children.Add(items[i]);col=columns;
            }
        }
        target.Children.Add(grid);
    }
    /// <summary>Coloca los hijos del panel en una rejilla de N columnas, en orden.</summary>
    public static void Columns(Panel target,int columns=2)
    {
        var items=target.Children.Cast<UIElement>().ToList();if(items.Count<2)return;target.Children.Clear();
        var grid=new Grid();for(int i=0;i<columns;i++)grid.ColumnDefinitions.Add(new ColumnDefinition());
        for(int i=0;i<items.Count;i++){if(i%columns==0)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});Grid.SetRow(items[i],i/columns);Grid.SetColumn(items[i],i%columns);grid.Children.Add(items[i]);}
        target.Children.Add(grid);
    }
}
