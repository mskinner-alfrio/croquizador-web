using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CroquizadorWpf;

/// <summary>Botón con icono de Windows (Segoe Fluent Icons) y texto. El aspecto vive en App.xaml:
/// estilos de cabecera (HeaderButton, HeaderPrimaryButton) y de cuerpo (IconButton, Primary, Danger).</summary>
public class IconButton : Button
{
    public static readonly DependencyProperty GlyphProperty=DependencyProperty.Register(nameof(Glyph),typeof(string),typeof(IconButton),new FrameworkPropertyMetadata(""));
    /// <summary>Carácter del icono en la fuente Segoe Fluent Icons (p. ej. "" para Inicio).</summary>
    public string Glyph { get=>(string)GetValue(GlyphProperty); set=>SetValue(GlyphProperty,value); }

    public static readonly DependencyProperty AccentProperty=DependencyProperty.Register(nameof(Accent),typeof(Brush),typeof(IconButton),new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0x16,0x88,0xD4))));
    /// <summary>Color del icono.</summary>
    public Brush Accent { get=>(Brush)GetValue(AccentProperty); set=>SetValue(AccentProperty,value); }

    public static readonly DependencyProperty TintProperty=DependencyProperty.Register(nameof(Tint),typeof(Brush),typeof(IconButton),new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xE4,0xF1,0xFB))));
    /// <summary>Fondo de la plaquita del icono (solo en los botones del cuerpo).</summary>
    public Brush Tint { get=>(Brush)GetValue(TintProperty); set=>SetValue(TintProperty,value); }
}
