using System.Windows;
using System.Windows.Threading;

namespace CroquizadorWpf;

/// <summary>Prepara el sólido CAD en segundo plano cuando se deja de editar, para que
/// 3D y PDF salgan al momento si la pieza no ha cambiado. Usa la misma caché por huella
/// de CadModelService; si falla (pieza incompleta o no válida) no muestra nada.</summary>
public partial class MainWindow
{
    DispatcherTimer? cadPrefetchTimer;
    bool cadPrefetchRunning, cadPrefetchPending;

    void ScheduleCadPrefetch()
    {
        if(!IsInitialized)return;
        cadPrefetchTimer??=CreatePrefetchTimer();
        cadPrefetchTimer.Stop();cadPrefetchTimer.Start();
    }

    DispatcherTimer CreatePrefetchTimer()
    {
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1200)};
        timer.Tick+=async(_,_)=>
        {
            timer.Stop();
            if(EditorView.Visibility!=Visibility.Visible||current.Elements.Count==0)return;
            if(cadPrefetchRunning){cadPrefetchPending=true;return;}
            Part snapshot;
            try{GeometryCode.Validate(current);snapshot=CatalogStore.Clone(current);}catch{return;}
            cadPrefetchRunning=true;
            try{await Task.Run(()=>{try{CadModelService.Build(snapshot);}catch{}});}
            finally{cadPrefetchRunning=false;if(cadPrefetchPending){cadPrefetchPending=false;ScheduleCadPrefetch();}}
        };
        return timer;
    }
}
