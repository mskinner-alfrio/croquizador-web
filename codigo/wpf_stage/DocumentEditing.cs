namespace CroquizadorWpf;

public enum EditDecision { Cancel, Save, Discard }

public sealed class DocumentEditing
{
    string? baseline;
    public void Accept(Part part)=>baseline=CatalogStore.SerializeDocument(part);
    public void MarkUnsaved()=>baseline="";
    public bool HasChanges(Part part){if(baseline is null)return false;try{return baseline!=CatalogStore.SerializeDocument(part);}catch(ArgumentException){return true;}}
    public static void Mirror(Part part)
    {
        double total=MachiningGeometry.TotalLength(part);
        foreach(var s in part.SetScrews){var e=MachiningGeometry.Element(part,s.ElementId);if(e is not null)s.LocalAxial=e.AxialLength-s.LocalAxial;s.Axial=total-s.Axial;}
        foreach(var k in part.ShaftKeyways){var e=MachiningGeometry.Element(part,k.ElementId);if(e is not null)k.LocalAxial=e.AxialLength-k.LocalAxial-k.Length;}
        foreach(var h in part.ExtraHoles){if(MachiningGeometry.IsRadial(h)){var e=MachiningGeometry.Element(part,h.ElementId);if(e is not null)h.LocalAxial=e.AxialLength-h.LocalAxial;}else h.Direction=h.Direction=="Cara derecha"?"Cara izquierda":"Cara derecha";h.Side=h.Side.StartsWith("Izq")?"Derecha":h.Side.StartsWith("Der")?"Izquierda":h.Side;}
        foreach(var r in part.Recesses)r.Side=r.Side.StartsWith("Izq")?"Derecha":"Izquierda";
        foreach(var edge in part.Edges)edge.Side=edge.Side=="Izquierda"?"Derecha":"Izquierda";
        foreach(var groove in part.Grooves){var e=MachiningGeometry.Element(part,groove.ElementId);if(e is not null)groove.LocalAxial=e.AxialLength-groove.LocalAxial-groove.Width;}
        var reversed=part.Elements.Reverse().ToList();part.Elements.Clear();foreach(var e in reversed)part.Elements.Add(e);
    }
}
