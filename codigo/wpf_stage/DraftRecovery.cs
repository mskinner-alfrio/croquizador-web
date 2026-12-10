using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Threading;

namespace CroquizadorWpf;

public sealed class DraftRecovery
{
    public string FilePath { get; }
    public string? Error { get; private set; }
    public DraftRecovery(string folder){FilePath=Path.Combine(folder,"recuperacion","borrador.json");}
    // Drafts can hold incomplete/invalid numeric input. Never normalize it into a valid part.
    static readonly JsonSerializerOptions Options=new(){NumberHandling=JsonNumberHandling.AllowNamedFloatingPointLiterals};
    public void Write(Part part)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);string temporary=FilePath+".tmp";
        File.WriteAllText(temporary,JsonSerializer.Serialize(part,Options));File.Move(temporary,FilePath,true);Error=null;
    }
    public Part? Read()
    {
        Error=null;if(!File.Exists(FilePath))return null;
        try{var p=JsonSerializer.Deserialize<Part>(File.ReadAllText(FilePath),Options)??throw new InvalidDataException("Borrador vacío.");if(p.DocumentType is not ("shaft" or "sprocket")||p.Elements is null||p.Elements.Count==0||p.Elements.Any(e=>string.IsNullOrWhiteSpace(e.Id)))throw new InvalidDataException("Estructura del borrador no compatible.");return p;}
        catch(Exception ex)when(ex is JsonException or IOException or InvalidDataException){Error=ex.Message;return null;}
    }
    public bool Clear()
    {
        try{if(File.Exists(FilePath))File.Delete(FilePath);Error=null;return true;}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){Error=ex.Message;return false;}
    }
}

public partial class MainWindow
{
    DraftRecovery? drafts;
    DispatcherTimer? draftTimer;
    bool draftWarning;
    void StartRecovery()
    {
        drafts=new DraftRecovery(DataFolderPath);var draft=drafts.Read();
        if(draft is not null)
        {
            var choice=pendingChoice?.Invoke(draft)??AppNoticeWindow.Ask(this,"Recuperar trabajo",$"Se encontró una copia de trabajo sin guardar:\n{draft.Code} · {draft.NameOrFallback()}\n\nRecuperar abre el modelo completo para revisarlo, sin sobrescribir el catálogo. Ahora no conserva la copia para el próximo inicio.","Recuperar","Descartar","Ahora no");
            if(choice==EditDecision.Save){current=draft;EditorTitle.Text=current.DocumentType=="shaft"?$"Editor de eje de máquina · V{AppVersion.Current}":$"Editor de piñón · V{AppVersion.Current}";AddCrownButton.Visibility=current.DocumentType=="shaft"?Visibility.Collapsed:Visibility.Visible;ShowEditor();BindForm();editing.MarkUnsaved();}
            else if(choice==EditDecision.Discard){if(!ClearDraft()){drafts=null;return;}}
            else{drafts=null;return;}
        }
        else if(drafts.Error is not null){AppNoticeWindow.Show(this,"Copia de recuperación no legible","El borrador no se pudo leer. Se conserva para revisión; el catálogo no se ha modificado.\n"+drafts.Error,true);drafts=null;return;}
        draftTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};draftTimer.Tick+=(_,_)=>CaptureDraft();draftTimer.Start();
        Closed+=(_,_)=>draftTimer.Stop();
    }
    void CaptureDraft()
    {
        if(drafts is null||binding||!IsEnabled||EditorView.Visibility!=Visibility.Visible)return;
        try{PullForm();if(editing.HasChanges(current))drafts.Write(current);else if(!drafts.Clear())throw new IOException(drafts.Error);}
        catch(Exception ex){if(!draftWarning){draftWarning=true;AppNoticeWindow.Show(this,"Recuperación no disponible","No se pudo escribir la copia de recuperación. Guarda explícitamente tus cambios.\n"+ex.Message,true);}}
    }
    bool ClearDraft()
    {
        if(drafts is null||drafts.Clear())return true;
        AppNoticeWindow.Show(this,"Copia de recuperación conservada","No se pudo eliminar el borrador. Se conserva; no se ha eliminado ninguna pieza del catálogo. Si acabas de guardar, ese guardado sigue siendo válido.\n"+drafts.Error,true);return false;
    }
}
