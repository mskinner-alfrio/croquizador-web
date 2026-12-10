using System.Windows;

namespace CroquizadorWpf;

public sealed record AssemblyMotionRow(AssemblyNode Node,int Mark,string Title,string Detail,string Speed,System.Windows.Media.Brush Ink,string Tip);

// Tracción, sentido de giro y velocidades relativas.
public partial class AssemblyEditor
{
    void Drive_Click(object sender,RoutedEventArgs e)
    {
        if(SketchCanvas.Selected is not { Kind:"part" } n)return;
        doc.Drive=doc.Drive?.NodeId==n.Id?null:new AssemblyDrive{NodeId=n.Id,Clockwise=doc.Drive?.Clockwise??true};
        RefreshMarks();ShowSelection();
    }

    void FlipDrive_Click(object sender,RoutedEventArgs e){if(doc.Drive is null)return;doc.Drive.Clockwise=!doc.Drive.Clockwise;RefreshMarks();}

    void ShowDriveButton(AssemblyNode n,Part? p)
    {
        DriveButton.Visibility=p is null?Visibility.Hidden:Visibility.Visible;bool on=doc.Drive?.NodeId==n.Id;
        DriveButton.Content=on?"Quitar la tracción":"Marcar como tracción (motor)";
        DriveButton.Foreground=on?FrozenBrush(200,82,18):FrozenBrush(22,96,154);
    }

    void RefreshMotion()
    {
        if(doc.Drive is not null&&doc.Nodes.All(n=>n.Id!=doc.Drive.NodeId))doc.Drive=null;
        var motion=AssemblyMotion.Solve(doc,ResolvePart);
        NoMotion.Visibility=motion is null?Visibility.Visible:Visibility.Collapsed;MotionPanel.Visibility=motion is null?Visibility.Collapsed:Visibility.Visible;
        if(motion is null){MotionList.ItemsSource=null;return;}
        FlipDriveText.Text=doc.Drive!.Clockwise?"Tracción en sentido horario":"Tracción en sentido antihorario";
        var bad=FrozenBrush(192,57,43);var navy=FrozenBrush(22,78,122);var orange=FrozenBrush(200,82,18);var gray=FrozenBrush(106,132,152);
        MotionList.ItemsSource=doc.Nodes.OrderBy(n=>n.Mark).Select(n=>
        {
            string title=n.Kind=="idler"?(string.IsNullOrWhiteSpace(n.Label)?"Tensor / rodillo":n.Label):ResolvePart(n)?.Code??n.PartCode;
            if(!motion.Nodes.TryGetValue(n.Id,out var m))return new AssemblyMotionRow(n,n.Mark,title,"No le llega la tracción","parado",gray,"Ninguna cadena ni engrane lo une con la tracción");
            if(motion.Broken.Contains(n.Id))return new AssemblyMotionRow(n,n.Mark,title,"Se bloquearía","no cuadra",bad,motion.Problems.First());
            bool drive=n.Id==motion.DriveId;
            return new AssemblyMotionRow(n,n.Mark,title,m.Clockwise?"Horario":"Antihorario",drive?"Tracción":m.Short,drive?orange:navy,drive?"Todas las velocidades se dan respecto a esta pieza":"Da "+m.Turns);
        }).ToList();
        MotionProblem.Text=string.Join("\n",motion.Problems);MotionProblem.Visibility=motion.Problems.Count==0?Visibility.Collapsed:Visibility.Visible;
    }

    void MotionList_SelectionChanged(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(MotionList.SelectedItem is AssemblyMotionRow r&&SketchCanvas.Selected!=r.Node)SketchCanvas.Select(r.Node);}
}
