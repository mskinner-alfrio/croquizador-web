using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CroquizadorWpf;

public static class NumericInput
{
    // Millimetres use decimal separators, never grouping separators, regardless of Windows culture.
    public static bool TryParse(string text,out double value)
    {
        value=double.NaN;string s=text.Trim();
        return Regex.IsMatch(s,@"^[+-]?(?:\d+(?:[.,]\d*)?|[.,]\d+)$")&&
            double.TryParse(s.Replace(',','.'),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
    }
    public static TextBox Teeth(int initial,Action<int> changed)
    {
        var box=new TextBox{Text=initial.ToString(CultureInfo.InvariantCulture),MaxLength=3,ToolTip="Número entero entre 6 y 120",Width=120,HorizontalAlignment=HorizontalAlignment.Left};
        bool Allowed(string s)=>s.Length==0||Regex.IsMatch(s,@"^[1-9]\d{0,2}$")&&(int.Parse(s)<=120)&&(int.Parse(s)>=6||s.Length==1);
        string Replacement(string s)=>box.Text.Remove(box.SelectionStart,box.SelectionLength).Insert(box.SelectionStart,s);
        box.PreviewTextInput+=(_,e)=>e.Handled=!Allowed(Replacement(e.Text));
        DataObject.AddPastingHandler(box,(_,e)=>{var s=e.DataObject.GetData(DataFormats.UnicodeText) as string;if(s is null||!int.TryParse(s,out int n)||n<6||n>120||!Allowed(Replacement(s)))e.CancelCommand();});
        box.TextChanged+=(_,_)=>{bool valid=int.TryParse(box.Text,out int n)&&n>=6&&n<=120;box.BorderBrush=valid?new SolidColorBrush(Color.FromRgb(159,195,223)):Brushes.Firebrick;box.ToolTip=valid?"Número entero entre 6 y 120":"Completa un número entero entre 6 y 120. No se puede guardar, exportar ni generar un plano con este valor.";changed(valid?n:0);};
        box.LostKeyboardFocus+=(_,_)=>{if(!int.TryParse(box.Text,out int n)||n<6||n>120)box.ToolTip="Dientes inválidos: introduce de 6 a 120.";};
        return box;
    }
}
