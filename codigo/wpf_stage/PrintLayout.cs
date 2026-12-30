namespace CroquizadorWpf;

public sealed record CrownReference(string Code,AxialElement Element,double Start,double Center,string Description);

public static class CrownLegend
{
    public static List<CrownReference> Items(Part part)
    {
        var result=new List<CrownReference>();double start=0;
        if(part.DocumentType=="shaft")return result;
        foreach(var e in part.Elements)
        {
            if(e.Type=="crown")
            {
                string description=e.Family=="gear"?$"Engranaje M{e.Module:0.#########} · Z{e.Teeth}":e.Family=="mesh"?$"Banda metálica {e.Pitch:0.#########} × {e.MeshWire:0.#########} · Z{e.Teeth}":$"Cadena {e.ChainCode} · Z{e.Teeth}{ChainRows.Describe(e)}";
                result.Add(new CrownReference($"C{result.Count+1}",e,start,start+e.AxialLength/2,description));
            }
            start+=e.AxialLength;
        }
        return result;
    }
}

public readonly record struct LabelInterval(double Left,double Right);

/// <summary>Separate text by measured bounds, never by shrinking or truncating it.</summary>
public static class TextLanePlanner
{
    public static int[] Assign(IReadOnlyList<LabelInterval> labels,double gap=8)
    {
        var rows=new List<List<LabelInterval>>();var result=new int[labels.Count];
        for(int i=0;i<labels.Count;i++)
        {
            var label=labels[i];int row=0;
            while(row<rows.Count&&rows[row].Any(other=>label.Left<other.Right+gap&&label.Right>other.Left-gap))row++;
            if(row==rows.Count)rows.Add([]);rows[row].Add(label);result[i]=row;
        }
        return result;
    }
    public static int RowCount(int[] rows)=>rows.Length==0?0:rows.Max()+1;
    public static double[] SpreadCenters(IReadOnlyList<double> preferred,IReadOnlyList<double> widths,double left,double right,double gap=8)
    {
        if(preferred.Count==0)return [];var result=new double[preferred.Count];
        for(int i=0;i<result.Length;i++)result[i]=i==0?preferred[i]:Math.Max(preferred[i],result[i-1]+(widths[i-1]+widths[i])/2+gap);
        double minimum=left+widths[0]/2-result[0],maximum=right-widths[^1]/2-result[^1];
        if(minimum>maximum)throw new InvalidOperationException("Los textos no caben legiblemente en esta banda de cotas.");
        double shift=Math.Clamp(preferred.Average()-result.Average(),minimum,maximum);
        for(int i=0;i<result.Length;i++)result[i]+=shift;return result;
    }
}
