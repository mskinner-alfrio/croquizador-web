namespace CroquizadorWpf;

public static class MetricThreadCatalog
{
    public sealed record Standard(double? Coarse,params double[] Fine);
    // ISO 262 selection: Bossard technical guide 01-2025, pp. 97-98.
    // Additional fine sizes/pitches: VÖLKEL metric-fine hand tap catalog.
    // Fine[0] is the selection default, not a claim of the only possible fine pitch.
    public const string Source="Bossard ISO 262 · VÖLKEL DIN 13";
    public static readonly IReadOnlyDictionary<double,Standard> Table=new Dictionary<double,Standard>
    {
        [1.2]=new(.25),[1.4]=new(.3),[1.6]=new(.35),[1.8]=new(.35),[2]=new(.4),
        [2.5]=new(.45,.35),[3]=new(.5,.35),[3.5]=new(.6,.35),[4]=new(.7,.5,.35),
        [5]=new(.8,.5),[6]=new(1,.75,.5),[7]=new(1,.75,.5),[8]=new(1.25,1,.75,.5),
        [10]=new(1.5,1.25,1,.75,.5),[12]=new(1.75,1.25,1.5,1,.75,.5),
        [14]=new(2,1.5,1.25,1,.75,.5),[16]=new(2,1.5,1.25,1,.75,.5),
        [18]=new(2.5,1.5,2,1.25,1,.75,.5),[20]=new(2.5,1.5,2,1.25,1,.75,.5),
        [22]=new(2.5,1.5,2,1.25,1,.75,.5),[24]=new(3,2,1.5,1.25,1,.75,.5),
        [25]=new(null,1.5,1),[27]=new(3,2,1.5,1),[30]=new(3.5,2,3,2.5,1.5,1),
        [33]=new(3.5,2,3,1.5),[35]=new(null,2,1.5,1),[36]=new(4,3,2,1.5,1),
        [39]=new(4,3,2,1.5),[40]=new(null,3,2,1.5,1),[42]=new(4.5),[45]=new(4.5),[48]=new(5)
    };
    public static Standard? Find(double diameter)=>Table.TryGetValue(diameter,out var row)?row:null;
    public static bool IsStandard(AxialElement e)
    {
        var row=Find(e.Diameter);return e.ThreadKind=="Paso especial"||
            e.ThreadKind=="Paso normal"&&row?.Coarse is double coarse&&Math.Abs(e.ThreadPitch-coarse)<1e-8||
            e.ThreadKind=="Paso fino"&&row is not null&&row.Fine.Any(p=>Math.Abs(e.ThreadPitch-p)<1e-8);
    }
    public static bool Select(AxialElement e,string kind,bool keepFine=false)
    {
        var row=Find(e.Diameter);double? pitch=kind=="Paso normal"?row?.Coarse:
            kind=="Paso fino"&&row is not null&&row.Fine.Length>0?(keepFine&&row.Fine.Contains(e.ThreadPitch)?e.ThreadPitch:row.Fine[0]):null;
        if(pitch is null)return false;e.ThreadKind=kind;e.ThreadPitch=pitch.Value;return true;
    }
}
