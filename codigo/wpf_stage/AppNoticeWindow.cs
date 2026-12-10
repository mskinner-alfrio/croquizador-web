using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CroquizadorWpf;

/// <summary>Application-owned feedback. Enter accepts, Escape closes, no document mutation.</summary>
public sealed class AppNoticeWindow : Window
{
    public EditDecision Decision { get; private set; }=EditDecision.Cancel;
    public AppNoticeWindow(string title,string message,bool error=false,string? pdfPath=null,bool question=false,string primaryText="Guardar",string? secondaryText=null,string? cancelText=null)
    {
        Title=title;Width=540;SizeToContent=SizeToContent.Height;MaxHeight=650;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
        Background=Brushes.Transparent;ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var navy=new SolidColorBrush(Color.FromRgb(22,78,122));
        var outer=new Border{Background=Brushes.White,BorderBrush=new SolidColorBrush(Color.FromRgb(156,190,212)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),ClipToBounds=true};
        var layout=new StackPanel();outer.Child=layout;Content=outer;
        var header=new Grid{Background=navy,Margin=new Thickness(0)};
        header.ColumnDefinitions.Add(new ColumnDefinition());header.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        header.Children.Add(new TextBlock{Text="Croquizador de Ejes y Piñones",Foreground=Brushes.White,FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(20,17,12,17)});
        var close=new Button{Content="×",ToolTip="Cerrar",Width=32,Padding=new Thickness(0),FontSize=20,Foreground=navy,Margin=new Thickness(0,9,12,9),IsCancel=true};close.Click+=(_,_)=>Close();Grid.SetColumn(close,1);header.Children.Add(close);
        header.MouseLeftButtonDown+=(_,e)=>{if(e.Source is not Button && e.LeftButton==MouseButtonState.Pressed)DragMove();};layout.Children.Add(header);
        var body=new StackPanel{Margin=new Thickness(24,22,24,20)};layout.Children.Add(body);
        var heading=new StackPanel{Orientation=Orientation.Horizontal};
        heading.Children.Add(new Border{Width=40,Height=40,CornerRadius=new CornerRadius(20),Background=new SolidColorBrush(error?Color.FromRgb(255,235,235):question?Color.FromRgb(255,245,218):Color.FromRgb(229,245,235)),Child=new TextBlock{Text=error||question?"!":"✓",FontSize=25,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(error?Color.FromRgb(164,47,47):question?Color.FromRgb(150,105,20):Color.FromRgb(38,118,72)),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}});
        heading.Children.Add(new TextBlock{Text=title,Foreground=navy,FontSize=22,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)});body.Children.Add(heading);
        body.Children.Add(new ScrollViewer{MaxHeight=350,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.FromRgb(65,91,112)),FontSize=14,LineHeight=22,Margin=new Thickness(0,16,0,20)}});
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};body.Children.Add(actions);
        if(pdfPath is not null)
        {
            var open=new Button{Content="Abrir PDF",Padding=new Thickness(18,8,18,8),Margin=new Thickness(0,0,8,0)};
            open.Click+=(_,_)=>{try{Process.Start(new ProcessStartInfo(pdfPath){UseShellExecute=true});Close();}catch(Exception ex){Show(this,"No se pudo abrir el PDF",ex.Message,true);}};actions.Children.Add(open);
        }
        if(question)
        {
            var cancel=new Button{Content=cancelText??(secondaryText is null?"Cancelar":"Seguir editando"),IsCancel=true,Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,8,0)};cancel.Click+=(_,_)=>Close();actions.Children.Add(cancel);
            if(secondaryText is not null){var discard=new Button{Content=secondaryText,Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,0,8,0)};discard.Click+=(_,_)=>{Decision=EditDecision.Discard;Close();};actions.Children.Add(discard);}
        }
        var accept=new Button{Content=question?primaryText:"Entendido",IsDefault=true,Padding=new Thickness(20,8,20,8),Margin=new Thickness(0),Background=navy,BorderBrush=navy,Foreground=Brushes.White};accept.Click+=(_,_)=>{Decision=EditDecision.Save;Close();};actions.Children.Add(accept);
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){Close();e.Handled=true;}};
    }
    public static void Show(Window owner,string title,string message,bool error=false,string? pdfPath=null)
    {
        new AppNoticeWindow(title,message,error,pdfPath){Owner=owner}.ShowDialog();
    }
    public static EditDecision Ask(Window owner,string title,string message,string primaryText="Guardar",string? secondaryText="Descartar",string? cancelText=null)
    {
        var dialog=new AppNoticeWindow(title,message,question:true,primaryText:primaryText,secondaryText:secondaryText,cancelText:cancelText){Owner=owner};dialog.ShowDialog();return dialog.Decision;
    }
}
