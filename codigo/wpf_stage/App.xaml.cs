using System.Windows;
namespace CroquizadorWpf;
public partial class App : Application
{
    SingleInstance? instance;
    // Explicit test-host mode prevents deferred WPF Startup from opening a
    // normal window or touching the user's settings while rendering controls.
    public bool DiagnosticMode { get; set; }
    protected override void OnStartup(StartupEventArgs e)
    {
        if(DiagnosticMode){ShutdownMode=ShutdownMode.OnExplicitShutdown;base.OnStartup(e);return;}
        if(e.Args.Length==2&&e.Args[0]=="--verify-package")
        {
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            base.OnStartup(e);
            Dispatcher.BeginInvoke(new Action(()=>Shutdown(PackageVerification.Run(e.Args[1]))));
            return;
        }
        string? verification=e.Args.Length==2&&e.Args[0]=="--verify-instance"&&System.IO.Path.IsPathFullyQualified(e.Args[1])?System.IO.Path.GetFullPath(e.Args[1]):null;
        instance=new SingleInstance(verification is null?(TestMode.Active?"prueba:"+TestMode.Root!.ToUpperInvariant():"application"):"verification:"+verification.ToUpperInvariant());
        if(!instance.IsPrimary)
        {
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            base.OnStartup(e);
            Dispatcher.BeginInvoke(new Action(async()=>{await instance.ActivateExistingAsync();Shutdown();}));
            return;
        }
        base.OnStartup(e);
        MainWindow=verification is null?new MainWindow():new MainWindow(new CatalogStore(System.IO.Path.Combine(verification,"documents.json")));
        if(verification is not null){System.IO.Directory.CreateDirectory(verification);MainWindow.WindowState=WindowState.Minimized;}
        instance.Listen(()=>{SingleInstance.BringForward(MainWindow);if(verification is not null)System.IO.File.AppendAllText(System.IO.Path.Combine(verification,"activation.txt"),Environment.ProcessId+"\n");});
        // Register before Loaded can display a modal storage/recovery notice.
        MainWindow.Show();
    }
    // Último paso: ventanas cerradas y datos ya en disco. Se termina aquí porque el cierre normal pasa por la limpieza de las
    // bibliotecas de Windows (gráficos, vista previa PDF), donde el proceso se quedaba a veces girando sin fin y con el EXE bloqueado.
    protected override void OnExit(ExitEventArgs e){instance?.Dispose();base.OnExit(e);if(!DiagnosticMode)TerminateProcess(GetCurrentProcess(),(uint)e.ApplicationExitCode);}
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process,uint exitCode);
}
