using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CroquizadorWpf;

/// <summary>Opciones del PDF del conjunto: con o sin foto y qué planos de piezas van detrás.</summary>
public sealed class AssemblyPdfWindow : StyledDialog
{
    // Se recuerda lo último elegido mientras la aplicación está abierta.
    static bool lastPhoto=true,lastAttach,lastMotion=true;
    readonly RadioButton photoOption,plainOption;
    readonly CheckBox attach;
    readonly CheckBox? turns;
    readonly List<(CheckBox Box,AssemblyPdfPart Item)> boxes=[];
    readonly StackPanel partPanel=new(){Margin=new Thickness(12,4,12,4)};
    readonly Border partFrame;
    readonly TextBlock summary;
    readonly Func<AssemblyPdfRequest,Action<string>,Task<bool>> run;

    public AssemblyPdfWindow(string heading,bool hasPhoto,List<AssemblyPdfPart> parts,Func<AssemblyPdfRequest,Action<string>,Task<bool>> run,bool hasMotion=false):base("Generar PDF del conjunto",580)
    {
        this.run=run;MaxHeight=SystemParameters.WorkArea.Height-30;
        Body.Children.Add(Note(heading));
        Body.Children.Add(Heading("Plano del conjunto"));
        plainOption=Choice("Solo los piñones","Piñones, cadenas y marcas sobre fondo blanco");photoOption=Choice("Con la foto de fondo",hasPhoto?"Con el mismo recorte y la misma opacidad que en el croquis":"Este conjunto no tiene foto de fondo");
        photoOption.IsEnabled=hasPhoto;(hasPhoto&&lastPhoto?photoOption:plainOption).IsChecked=true;
        Body.Children.Add(plainOption);Body.Children.Add(photoOption);
        if(hasMotion){turns=new CheckBox{Content="Indicar el sentido de giro y las velocidades",FontSize=14,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,8,0,0),IsChecked=lastMotion};Body.Children.Add(turns);}
        var title=Heading("Planos de los piñones");title.Margin=new Thickness(0,16,0,5);Body.Children.Add(title);
        attach=new CheckBox{Content=parts.Count==0?"No hay piñones del catálogo en este conjunto":parts.Count==1?"Adjuntar detrás el plano de su piñón":$"Adjuntar detrás el plano de cada piñón ({parts.Count} distintos)",FontSize=14,VerticalContentAlignment=VerticalAlignment.Center,IsEnabled=parts.Count>0,IsChecked=lastAttach&&parts.Count>0};
        Body.Children.Add(attach);
        foreach(var item in parts)
        {
            var box=new CheckBox{Content=$"{item.Part.Code} · {item.Part.CatalogName}   ({item.MarksText.ToLowerInvariant()})",IsChecked=true,Margin=new Thickness(0,5,0,5),VerticalContentAlignment=VerticalAlignment.Center};
            box.Click+=(_,_)=>Summarize();boxes.Add((box,item));partPanel.Children.Add(box);
        }
        partFrame=new Border{Background=new SolidColorBrush(Color.FromRgb(246,250,253)),BorderBrush=new SolidColorBrush(Color.FromRgb(211,226,236)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Margin=new Thickness(24,4,0,0),
            Child=new ScrollViewer{MaxHeight=230,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=partPanel}};
        Body.Children.Add(partFrame);
        summary=new TextBlock{Foreground=new SolidColorBrush(Color.FromRgb(73,105,129)),FontSize=14,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        var generate=Action("Generar PDF",true);var cancel=Action("Cancelar");cancel.Margin=new Thickness(12,0,8,0);
        var bar=new DockPanel{Margin=new Thickness(0,20,0,0)};DockPanel.SetDock(generate,Dock.Right);DockPanel.SetDock(cancel,Dock.Right);bar.Children.Add(generate);bar.Children.Add(cancel);bar.Children.Add(summary);Body.Children.Add(bar);
        cancel.Click+=(_,_)=>Close();generate.Click+=async(_,_)=>await Generate();attach.Click+=(_,_)=>Summarize();Summarize();
        // Mientras se genera no se puede cerrar: la ventana avisa del progreso y se cierra sola al terminar.
        Closing+=(_,e)=>e.Cancel=working;
    }
    bool working;

    RadioButton Choice(string text,string detail)
    {
        var panel=new StackPanel{Margin=new Thickness(6,0,0,0)};panel.Children.Add(new TextBlock{Text=text,FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Navy});panel.Children.Add(new TextBlock{Text=detail,FontSize=12.5,Foreground=new SolidColorBrush(Color.FromRgb(96,120,140)),TextWrapping=TextWrapping.Wrap});
        return new RadioButton{Content=panel,GroupName="fondo",Margin=new Thickness(0,5,0,5),VerticalContentAlignment=VerticalAlignment.Center};
    }

    List<AssemblyPdfPart> Chosen()=>attach.IsChecked==true?boxes.Where(b=>b.Box.IsChecked==true).Select(b=>b.Item).ToList():[];

    void Summarize()
    {
        partFrame.Visibility=attach.IsChecked==true&&boxes.Count>0?Visibility.Visible:Visibility.Collapsed;int n=Chosen().Count;
        summary.Text=n==0?"Un PDF con el plano del conjunto":$"Un solo PDF: el conjunto y {n} plano{(n==1?"":"s")} detrás";
    }

    async Task Generate()
    {
        var request=new AssemblyPdfRequest(photoOption.IsChecked==true,Chosen(),turns?.IsChecked==true);if(turns is not null)lastMotion=request.WithMotion;if(photoOption.IsEnabled)lastPhoto=request.WithPhoto;if(attach.IsEnabled)lastAttach=attach.IsChecked==true;
        working=true;Body.IsEnabled=false;summary.Text="Preparando el plano…";bool done=await run(request,text=>summary.Text=text);
        working=false;if(done)Close();else{Body.IsEnabled=true;Summarize();}
    }
}
