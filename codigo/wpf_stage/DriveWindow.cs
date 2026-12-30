using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CroquizadorWpf;

/// <summary>Ventana de Google Drive: conectar, sincronizar ahora o desconectar. Solo se abre si el usuario la pide.</summary>
public sealed class DriveWindow : StyledDialog
{
    readonly DriveSyncService drive;readonly Func<Task> syncNow;
    readonly TextBlock status;readonly StackPanel buttons=new(){Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
    CancellationTokenSource? signIn;

    public DriveWindow(DriveSyncService drive,Func<Task> syncNow):base("Google Drive · copia del catálogo",620)
    {
        this.drive=drive;this.syncNow=syncNow;
        Body.Children.Add(Note("Opcional. Al conectar, el catálogo (piezas y fotos) se duplica en la carpeta «"+GoogleDriveAccount.FolderName+"» de tu Google Drive y se sincroniza al abrir la app y al guardar. Así el móvil y otros PC con tu cuenta tienen las mismas piezas. Los PDF no se suben.\n\nSin conectar, la app funciona igual en local."));
        Body.Children.Add(Note("Cada persona entra con su propia cuenta de Google y sus piezas van a su propio Drive. La app solo puede ver los archivos que ella misma crea; el resto de tu Drive no."));
        status=new TextBlock{FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Navy,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,16)};Body.Children.Add(status);Body.Children.Add(buttons);
        drive.StatusChanged+=OnStatus;Closed+=(_,_)=>{drive.StatusChanged-=OnStatus;signIn?.Cancel();};
        Render();
    }
    void OnStatus()=>Dispatcher.BeginInvoke(Render);

    void Render()
    {
        buttons.Children.Clear();
        Button Add(string text,bool primary,Action click){var b=Action(text,primary);b.Margin=new Thickness(10,0,0,0);b.Click+=(_,_)=>click();buttons.Children.Add(b);return b;}
        if(!drive.Available){status.Text="Esta versión no tiene configurado el acceso a Google Drive.";Add("Cerrar",true,Close);return;}
        if(signIn is not null){status.Text="Se ha abierto el navegador. Inicia sesión con la cuenta de Google que quieras usar y acepta el permiso. Esta ventana se actualizará sola.";Add("Cancelar",false,()=>signIn?.Cancel());return;}
        if(!drive.Connected){status.Text=drive.Status.Contains("caducada")?"La sesión anterior ha caducado. Puedes volver a conectar cuando quieras.":"Sin conectar.";Add("Cerrar",false,Close);Add("Conectar con Google…",true,Connect);return;}
        status.Text=$"Conectado como {drive.Account!.Email}\n{drive.Status.Replace("Google Drive · ","Estado: ")}"+(drive.Unreadable.Count==0?"":$"\nSin poder leer: {string.Join(", ",drive.Unreadable)}. Siguen intactos en Drive.");
        Add("Desconectar",false,Disconnect);Add("Cerrar",false,Close);Add("Sincronizar ahora",true,()=>_=syncNow());
    }

    async void Connect()
    {
        signIn=new CancellationTokenSource(TimeSpan.FromMinutes(5));Render();
        try
        {
            var account=await GoogleDriveAccount.SignInAsync(signIn.Token);
            signIn=null;drive.Attach(account);Render();
            AppNoticeWindow.Show(this,"Google Drive conectado",$"Cuenta: {account.Email}\n\nAhora se sincroniza el catálogo. Antes de la primera sincronización se guarda una copia de seguridad local (Configuración → Restaurar).");
            await syncNow();
        }
        catch(OperationCanceledException){signIn=null;Render();}
        catch(Exception ex){signIn=null;Render();AppNoticeWindow.Show(this,"No se ha conectado",ex.Message+"\n\nLa app sigue funcionando en local.",true);}
    }
    void Disconnect()
    {
        if(AppNoticeWindow.Ask(this,"Desconectar Google Drive",$"¿Desconectar {drive.Account?.Email}?\n\nTu catálogo local no se toca y lo que ya está en Drive se queda allí. Este PC deja de sincronizar; tus otros dispositivos siguen conectados.","Desconectar",null)!=EditDecision.Save)return;
        drive.Disconnect();Render();
    }
}
