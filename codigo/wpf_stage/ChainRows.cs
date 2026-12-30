using System.Text.Json.Nodes;

namespace CroquizadorWpf;

/// <summary>Filas de una corona doble o triple. El ancho de cada fila sale del ancho total y del paso transversal de ISO 606,
/// así las cotas siempre suman. Las mismas cuentas están en PartModel.kt, model.js y solid-engine.js.</summary>
public static class ChainRows
{
    static readonly Dictionary<string,(double Step,double Width)> Table=new()
    {
        ["05B"]=(5.64,2.8),["06B"]=(10.24,5.3),["08B"]=(13.92,7.2),["10B"]=(16.59,9.2),["12B"]=(19.46,11.1),["16B"]=(31.88,16.2),["20B"]=(36.45,18.5)
    };
    public static int Count(AxialElement e)=>e.Type=="crown"&&e.Family=="chain"&&e.Rows>1&&Table.ContainsKey(Series(e))?e.Rows:1;
    static string Series(AxialElement e)=>(e.ChainCode??"").Split('-')[0];
    /// <summary>Ancho de cada fila. Con un ancho total que no cuadra con la norma se usa el de la corona simple.</summary>
    public static double Width(AxialElement e)
    {
        int n=Count(e);if(n<2)return e.Width;var (step,simple)=Table[Series(e)];double w=e.Width-(n-1)*step;return w>0&&w<step?w:simple;
    }
    /// <summary>Distancia entre centros de filas.</summary>
    public static double Step(AxialElement e){int n=Count(e);return n<2?0:(e.Width-Width(e))/(n-1);}
    /// <summary>Radio del fondo entre filas: el punto más bajo del perfil del diente, como en el motor 3D.</summary>
    public static double Floor(AxialElement e){double root=SectionProfile.Root(e)/2,outer=DrawingMetrics.Outer(e)/2;return root-.012*Math.Pow(.5/.11,2)*(outer-root)-.02;}
    public static string Describe(AxialElement e)=>Count(e)<2?"":$" · {Count(e)} filas de {Width(e):0.##} cada {Step(e):0.##}";

    /// <summary>El motor lleva el ancho de fila de la corona simple. Se le pasa cada fila como corona propia y cada hueco como cuerpo,
    /// salvo que un mecanizado de la corona no pueda asignarse a un trozo. Solo para el cálculo: el documento no cambia.</summary>
    public static void Split(Part part,JsonNode request)
    {
        var elements=request["Elements"]!.AsArray();
        foreach(var e in part.Elements.Where(e=>Count(e)>1))
        {
            int n=Count(e);double w=Width(e),step=Step(e),gap=step-w,floor=Floor(e);
            double bore=part.DocumentType=="shaft"?MachiningGeometry.ShaftBoreDiameter(part,e):part.Bore;
            if(gap<=0||floor<=bore/2)continue;
            if(part.ExtraHoles.Any(h=>h.ElementId==e.Id&&!h.ThroughWholePart))continue;
            // Trozos en orden: fila, hueco, fila… con su inicio dentro de la corona.
            var pieces=Enumerable.Range(0,2*n-1).Select(i=>(Id:i==0?e.Id:$"{e.Id}-{i}",At:i/2*step+(i%2==1?w:0),Size:i%2==0?w:gap)).ToList();
            var grooves=new List<(JsonNode Node,int Piece)>();bool fits=true;
            for(int i=0;i<part.Grooves.Count;i++)
            {
                var g=part.Grooves[i];if(g.ElementId!=e.Id)continue;
                int k=pieces.FindIndex(p=>g.LocalAxial>p.At&&g.LocalAxial+g.Width<p.At+p.Size);if(k<0){fits=false;break;}grooves.Add((request["Grooves"]![i]!,k));
            }
            if(!fits)continue;
            foreach(var (node,k) in grooves){node["ElementId"]=pieces[k].Id;node["LocalAxial"]=node["LocalAxial"]!.GetValue<double>()-pieces[k].At;}
            for(int i=0;i<part.Edges.Count;i++)if(part.Edges[i].ElementId==e.Id&&part.Edges[i].Side=="Derecha")request["Edges"]![i]!["ElementId"]=pieces[^1].Id;
            var source=elements.First(x=>x!["Id"]!.GetValue<string>()==e.Id)!;int at=elements.IndexOf(source);elements.RemoveAt(at);
            for(int i=0;i<pieces.Count;i++)
            {
                var piece=source.DeepClone();piece["Id"]=pieces[i].Id;
                if(i%2==0){piece["Width"]=w;piece["Rows"]=1;}else{piece["Type"]="body";piece["Section"]="round";piece["Diameter"]=2*floor;piece["Length"]=gap;}
                elements.Insert(at+i,piece);
            }
        }
    }
}
