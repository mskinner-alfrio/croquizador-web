using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace CroquizadorWpf;

/// <summary>Windows user/session-wide mutex plus a registered window message.
/// No files, ports, elevated permissions, or process termination are required.</summary>
public sealed class SingleInstance : IDisposable
{
    readonly Mutex gate;
    readonly string marker;
    readonly bool owned;
    readonly uint message;
    IntPtr handle;
    HwndSource? source;
    HwndSourceHook? hook;
    public bool IsPrimary => owned;
    public string? LastError { get; private set; }
    public SingleInstance(string scope = "application")
    {
        string identity = WindowsIdentity.GetCurrent().User!.Value + ":" + scope;
        string suffix = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..24];
        marker = "Croquizador-" + suffix;
        message = RegisterWindowMessage(marker + "-activate");
        gate = new Mutex(false, "Local\\" + marker);
        try { owned = gate.WaitOne(0); } catch (AbandonedMutexException) { owned = true; }
    }
    public async Task ActivateExistingAsync()
    {
        for(int attempt=0;attempt<80;attempt++)
        {
            IntPtr target=IntPtr.Zero;
            EnumWindows((window,_)=>{if(GetProp(window,marker)!=IntPtr.Zero){target=window;return false;}return true;},IntPtr.Zero);
            if(target!=IntPtr.Zero)
            {
                GetWindowThreadProcessId(target,out uint pid);AllowSetForegroundWindow(pid);
                PostMessage(target,message,IntPtr.Zero,IntPtr.Zero);
                return;
            }
            await Task.Delay(100);
        }
        LastError="La ventana existente todavía no está disponible.";
    }
    public void Listen(Action activate)
    {
        var window=Application.Current.MainWindow??Application.Current.Windows.Cast<Window>().First();
        handle=new WindowInteropHelper(window).EnsureHandle();
        source=HwndSource.FromHwnd(handle);
        hook=(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled)=>
        {if((uint)msg==message){activate();handled=true;}return IntPtr.Zero;};
        source.AddHook(hook);
        if(!SetProp(handle,marker,new IntPtr(1)))throw new InvalidOperationException("No se pudo registrar la ventana de Croquizador.");
    }
    public static void BringForward(Window window)
    {
        // SW_RESTORE devuelve la ventana a su estado previo (maximizada si lo estaba).
        if(window.WindowState==WindowState.Minimized)ShowWindow(new WindowInteropHelper(window).Handle,9);
        window.Show();window.Activate();
        var target=Application.Current.Windows.Cast<Window>().LastOrDefault(w=>w.IsVisible&&w.Owner==window)??window;
        target.Activate();SetForegroundWindow(new WindowInteropHelper(target).Handle);
    }
    public void Dispose()
    {
        if(handle!=IntPtr.Zero)RemoveProp(handle,marker);
        if(source is not null&&hook is not null)source.RemoveHook(hook);
        if(owned)gate.ReleaseMutex();gate.Dispose();
    }
    delegate bool WindowVisitor(IntPtr window,IntPtr parameter);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetProp(IntPtr window,string name,IntPtr value);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr window,string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr window,string name);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor callback,IntPtr parameter);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
}
