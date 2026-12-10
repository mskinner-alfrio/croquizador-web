using System.Windows;
using System.Windows.Threading;

namespace CroquizadorWpf;

// Sincronización opcional con Google Drive: al abrir, unos segundos después de cada cambio del
// catálogo y al cerrar si quedó algo pendiente. Sin sesión no hace nada ni avisa.
public partial class MainWindow
{
    DriveSyncService? drive;
    DispatcherTimer? driveTimer;
    volatile bool drivePending,driveSyncing;

    void StartDrive()
    {
        drive=new DriveSyncService();drive.StatusChanged+=()=>Dispatcher.BeginInvoke(ShowDriveStatus);ShowDriveStatus();
        CatalogStore.Changed+=OnCatalogChanged;AssemblyStore.Changed+=OnCatalogChanged;Closing+=FinalDriveSync;
        _=SyncDriveNow();
    }

    void ShowDriveStatus()
    {
        if(drive is null)return;
        // La versión pública va sin credencial de Google: Drive no aparece hasta que alguien pone la suya (google-oauth.json).
        HomeDrive.Visibility=CatalogDrive.Visibility=drive.Available?Visibility.Visible:Visibility.Collapsed;
        string full=!drive.Available?"Google Drive":drive.Status;int cut=full.IndexOf(" (",StringComparison.Ordinal);
        HomeDriveText.Text=cut>0?full[..cut]:full;CatalogDriveText.Text=full;
    }

    void OnCatalogChanged(string file)
    {
        // Lo que escribe la propia sincronización llega desde otro hilo y no hay que volver a enviarlo.
        if(drive?.Connected!=true||driveSyncing&&!Dispatcher.CheckAccess()||!file.Equals(catalogStore.FilePath,StringComparison.OrdinalIgnoreCase)&&!file.Equals(AssembliesFile(),StringComparison.OrdinalIgnoreCase))return;
        drivePending=true;
        Dispatcher.BeginInvoke(()=>{driveTimer??=CreateDriveTimer();driveTimer.Stop();driveTimer.Start();});
    }
    DispatcherTimer CreateDriveTimer(){var t=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};t.Tick+=(_,_)=>{if(driveSyncing)return;t.Stop();_=SyncDriveNow();};return t;}

    async Task SyncDriveNow()
    {
        if(drive is null||storage is null||!drive.Connected)return;
        if(driveSyncing)return;driveTimer?.Stop();drivePending=false;driveSyncing=true;SyncReport? report;
        try{report=await drive.SyncAsync(catalogStore,storage.Photos,Assemblies());}finally{driveSyncing=false;}
        if(report is null)return;
        if(report.LocalChanged){catalogAll=[];if(CatalogView.Visibility==Visibility.Visible){RefreshCatalog((CatalogList.SelectedItem as Part)?.Code);RefreshAssemblies();}}
        if(report.Notices.Count>0)AppNoticeWindow.Show(this,"Google Drive",string.Join("\n\n",report.Notices));
    }

    void FinalDriveSync(object? sender,System.ComponentModel.CancelEventArgs e)
    {
        if(e.Cancel||!drivePending||drive?.Connected!=true||storage is null)return;
        var store=catalogStore;var photos=storage.Photos;var service=drive;var sets=Assemblies();
        try{Task.Run(()=>service.SyncAsync(store,photos,sets)).Wait(TimeSpan.FromSeconds(20));}catch(AggregateException){}
    }

    void Drive_Click(object sender,RoutedEventArgs e)
    {
        drive??=new DriveSyncService();
        new DriveWindow(drive,SyncDriveNow){Owner=this}.ShowDialog();ShowDriveStatus();
    }
}
