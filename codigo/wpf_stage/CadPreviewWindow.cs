using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CroquizadorWpf;

public sealed class CadPreviewWindow : Window
{
    readonly Viewport3D viewport=new();
    readonly PerspectiveCamera camera=new();
    readonly double radius;
    readonly Point3D center;
    double yaw=-45,pitch=30,distance;
    Point previous;

    public CadPreviewWindow(Part part,CadModel model)
    {
        Title=$"{part.Code} - Modelo 3D · V{AppVersion.Current}";Width=1050;Height=760;MinWidth=640;MinHeight=450;Background=Brushes.White;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var dock=new DockPanel();Content=dock;
        var header=new Border{Background=new SolidColorBrush(Color.FromRgb(22,78,122)),Padding=new Thickness(18,12,18,12)};
        header.Child=new TextBlock{Text=$"{part.Code} · {part.NameOrFallback()} — sólido 3D",FontSize=20,Foreground=Brushes.White};DockPanel.SetDock(header,Dock.Top);dock.Children.Add(header);
        var footer=new TextBlock{Text="Arrastra para girar · rueda para acercar/alejar · doble clic para vista inicial",Margin=new Thickness(16),Foreground=Brushes.DimGray};DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
        var surface=new Grid{Background=Brushes.White};surface.Children.Add(viewport);dock.Children.Add(surface);
        var positions=new Point3DCollection(model.Vertices.Select(v=>new Point3D(v[0],v[1],v[2])));
        var geometry=new MeshGeometry3D{Positions=positions,TriangleIndices=new Int32Collection(model.Indices)};
        var material=new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(207,214,219)));
        var group=new Model3DGroup();group.Children.Add(new AmbientLight(Color.FromRgb(115,115,115)));group.Children.Add(new DirectionalLight(Colors.White,new Vector3D(-1,1,-2)));group.Children.Add(new GeometryModel3D(geometry,material){BackMaterial=material});
        var threadGeometry=ThreadSurfaceMesh(model.ThreadCurves);
        if(threadGeometry.Positions.Count>0){var threadMaterial=new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(35,40,44)));group.Children.Add(new GeometryModel3D(threadGeometry,threadMaterial){BackMaterial=threadMaterial});}
        viewport.Children.Add(new ModelVisual3D{Content=group});viewport.Camera=camera;
        double minX=positions.Min(p=>p.X),maxX=positions.Max(p=>p.X),minY=positions.Min(p=>p.Y),maxY=positions.Max(p=>p.Y),minZ=positions.Min(p=>p.Z),maxZ=positions.Max(p=>p.Z);
        center=new Point3D((minX+maxX)/2,(minY+maxY)/2,(minZ+maxZ)/2);radius=Math.Max(1,new Vector3D(maxX-minX,maxY-minY,maxZ-minZ).Length/2);distance=radius*3.5;
        camera.FieldOfView=40;camera.NearPlaneDistance=.05;camera.FarPlaneDistance=radius*100;UpdateCamera();
        surface.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2){yaw=-45;pitch=30;distance=radius*3.5;UpdateCamera();return;}previous=e.GetPosition(surface);surface.CaptureMouse();};
        surface.MouseLeftButtonUp+=(_,_)=>surface.ReleaseMouseCapture();
        surface.MouseMove+=(_,e)=>{if(!surface.IsMouseCaptured)return;Point now=e.GetPosition(surface);yaw+=(now.X-previous.X)*.5;pitch=Math.Clamp(pitch+(now.Y-previous.Y)*.5,-85,85);previous=now;UpdateCamera();};
        surface.MouseWheel+=(_,e)=>{distance=Math.Clamp(distance*Math.Exp(-e.Delta/1200.0),radius*1.2,radius*20);UpdateCamera();};
    }
    static MeshGeometry3D ThreadSurfaceMesh(double[][][] curves)
    {
        // Thin dark surface tubes are graphic thread symbols, not a helical cut.
        // Depth testing in Viewport3D hides the back side behind the real solid.
        var mesh=new MeshGeometry3D();const int sides=6;
        foreach(var line in curves)
        {
            if(line.Length<2)continue;int offset=mesh.Positions.Count;
            for(int i=0;i<line.Length;i++)
            {
                var p=new Point3D(line[i][0],line[i][1],line[i][2]);int before=Math.Max(0,i-1),after=Math.Min(line.Length-1,i+1);
                var t=new Vector3D(line[after][0]-line[before][0],line[after][1]-line[before][1],line[after][2]-line[before][2]);t.Normalize();
                var u=new Vector3D(1,0,0);var v=Vector3D.CrossProduct(t,u);v.Normalize();double radius=Math.Clamp(Math.Sqrt(p.Y*p.Y+p.Z*p.Z)*.008,.06,.16);
                for(int side=0;side<sides;side++){double a=2*Math.PI*side/sides;mesh.Positions.Add(p+(u*Math.Cos(a)+v*Math.Sin(a))*radius);}
            }
            for(int i=0;i<line.Length-1;i++)for(int side=0;side<sides;side++){int a=offset+i*sides+side,b=offset+i*sides+(side+1)%sides,c=a+sides,d=b+sides;foreach(int index in new[]{a,b,c,b,d,c})mesh.TriangleIndices.Add(index);}
        }
        return mesh;
    }
    void UpdateCamera()
    {
        double y=yaw*Math.PI/180,p=pitch*Math.PI/180;var offset=new Vector3D(Math.Cos(y)*Math.Cos(p),Math.Sin(y)*Math.Cos(p),Math.Sin(p))*distance;
        camera.Position=center+offset;camera.LookDirection=-offset;camera.UpDirection=new Vector3D(0,0,1);
    }
}
