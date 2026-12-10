using System.Globalization;
using System.Windows;
using System.Windows.Media;
using BigInteger=System.Numerics.BigInteger;

namespace CroquizadorWpf;

/// <summary>Tracción del conjunto: la pieza que mueve el motor y hacia dónde gira, vista de frente.</summary>
public sealed class AssemblyDrive
{
    public string NodeId { get; set; } = "";
    public bool Clockwise { get; set; } = true;
}

/// <summary>Giro de un elemento respecto a la tracción: Num/Den vueltas por cada vuelta suya.
/// Los tensores lisos no tienen dientes: su velocidad sale del diámetro y es aproximada.</summary>
public sealed record NodeMotion(BigInteger Num,BigInteger Den,bool Clockwise,double Approx=0)
{
    public bool Exact=>Approx==0;
    public double Value=>Exact?Math.Exp(BigInteger.Log(Num)-BigInteger.Log(Den)):Approx;
    static readonly CultureInfo Es=CultureInfo.GetCultureInfo("es-ES");
    public string Decimal=>(Exact?"×":"≈×")+Value.ToString(Value<0.1?"0.####":"0.###",Es);
    public string Fraction=>Den.IsOne?Num.ToString(Es):$"{Num}/{Den}";
    /// <summary>Rótulo corto para el croquis y las listas: fracción y decimal.</summary>
    public string Short=>!Exact?Decimal:Den.IsOne?"×"+Fraction:Den<10000?$"{Fraction} · {Decimal}":Decimal;
    /// <summary>El de la rueda: la fracción si es sencilla; si no, el decimal. La lista lleva siempre las dos cosas.</summary>
    public string Label=>Exact&&!Den.IsOne&&Den<100?Fraction:Decimal;
    public string Turns=>!Exact?$"unas {Value.ToString("0.##",Es)} vueltas por cada vuelta de la tracción"
        :Num==Den?"la misma velocidad que la tracción"
        :Den>=10000?$"{Value.ToString("0.###",Es)} vueltas por cada vuelta de la tracción"
        :$"{Num} vuelta{(Num.IsOne?"":"s")} por cada {(Den.IsOne?"vuelta":Den.ToString(Es))} de la tracción";
}

public sealed record AssemblyMotionResult(string DriveId,IReadOnlyDictionary<string,NodeMotion> Nodes,IReadOnlyDictionary<string,bool> ChainForward,IReadOnlySet<string> Broken,IReadOnlyList<string> Problems);

/// <summary>Reparte el giro desde la tracción: una cadena mueve todas sus ruedas a los mismos dientes por minuto;
/// dos engranajes que engranan giran al revés. Las coronas de una misma pieza giran solidarias.</summary>
public static class AssemblyMotion
{
    const double MeshTolerance=0.05; // mm: las posiciones se guardan con dos decimales

    public static AssemblyMotionResult? Solve(SprocketAssembly doc,Func<AssemblyNode,Part?> resolve)
    {
        if(doc.Drive is not { } drive||doc.Nodes.FirstOrDefault(n=>n.Id==drive.NodeId) is not { Kind:"part" } start||resolve(start) is null)return null;
        AssemblyNode? Node(string id)=>doc.Nodes.FirstOrDefault(n=>n.Id==id);
        var known=new Dictionary<string,NodeMotion>{[start.Id]=new(1,1,drive.Clockwise)};
        var via=new Dictionary<string,string>();var forward=new Dictionary<string,bool>();var broken=new HashSet<string>();var problems=new List<string>();
        var chains=doc.Chains.Select(c=>(Chain:c,Layout:AssemblyChainGeometry.Layout(c,Node,resolve),Stops:c.Stops.Select(s=>(Stop:s,Node:Node(s.NodeId))).Where(x=>x.Node is not null).ToList())).Where(x=>x.Layout is not null).ToList();
        var queue=new Queue<AssemblyNode>();queue.Enqueue(start);

        void Reach(AssemblyNode n,NodeMotion m,string link)
        {
            if(!known.TryGetValue(n.Id,out var old)){known[n.Id]=m;via[n.Id]=link;if(m.Exact)queue.Enqueue(n);return;}
            if(!old.Exact||!m.Exact||old.Num==m.Num&&old.Den==m.Den&&old.Clockwise==m.Clockwise)return;
            if(!broken.Add(n.Id)||problems.Count>0)return; // el resto son consecuencia del mismo bucle
            string by=via.GetValueOrDefault(n.Id,"ser la tracción");
            problems.Add(old.Num==m.Num&&old.Den==m.Den
                ?$"La marca {n.Mark} tendría que girar hacia los dos lados a la vez: en un sentido por {by} y en el contrario por {link}. Así se bloquea."
                :$"La marca {n.Mark} no puede ir a dos velocidades: {old.Short} por {by} y {m.Short} por {link}. Así se bloquea.");
        }

        while(queue.Count>0)
        {
            var n=queue.Dequeue();var m=known[n.Id];var part=resolve(n)!;
            foreach(var (chain,layout,stops) in chains)
            {
                int at=stops.FindIndex(s=>s.Node==n);if(at<0)continue;
                var mine=Crown(part,stops[at].Stop.CrownId);if(mine is null||mine.Teeth<=0)continue;
                forward.TryAdd(chain.Id,layout!.Arcs[at].Clockwise==m.Clockwise);
                for(int i=0;i<stops.Count;i++)
                {
                    var o=stops[i].Node!;if(o==n)continue;bool cw=layout.Arcs[i].Clockwise==layout.Arcs[at].Clockwise?m.Clockwise:!m.Clockwise;
                    if(o.Kind!="part")
                    {
                        double pitch=layout.Pitch>0?layout.Pitch:mine.Pitch;if(o.Diameter>0&&pitch>0)Reach(o,new(1,1,cw,m.Value*mine.Teeth*pitch/(Math.PI*o.Diameter)),chain.Name);
                        continue;
                    }
                    if(resolve(o) is { } op&&Crown(op,stops[i].Stop.CrownId) is { Teeth:>0 } theirs)Reach(o,Ratio(m,mine.Teeth,theirs.Teeth,cw),chain.Name);
                }
            }
            foreach(var o in doc.Nodes)
            {
                if(o==n||o.Kind!="part"||resolve(o) is not { } op)continue;
                if(Meshing(n,part,o,op) is { } g)Reach(o,Ratio(m,g.Mine,g.Theirs,!m.Clockwise),$"el engrane con la marca {n.Mark}");
            }
        }
        return new(start.Id,known,forward,broken,problems);
    }

    static AxialElement? Crown(Part p,string id)=>p.Elements.FirstOrDefault(e=>e.Id==id&&e.Type=="crown")??p.Elements.FirstOrDefault(e=>e.Type=="crown");
    static NodeMotion Ratio(NodeMotion m,int mine,int theirs,bool cw){var a=m.Num*mine;var b=m.Den*theirs;var g=BigInteger.GreatestCommonDivisor(a,b);return new(a/g,b/g,cw);}

    /// <summary>Dientes de las dos ruedas si están a su distancia exacta de engrane.</summary>
    static (int Mine,int Theirs)? Meshing(AssemblyNode a,Part pa,AssemblyNode b,Part pb)
    {
        double d=Math.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y));
        foreach(var x in pa.Elements.Where(e=>e.Type=="crown"&&e.Family=="gear"))foreach(var y in pb.Elements.Where(e=>e.Type=="crown"&&e.Family=="gear"))
            if(Math.Abs(x.Module-y.Module)<1e-6&&Math.Abs(d-x.Module*(x.Teeth+y.Teeth)/2)<=MeshTolerance)return(x.Teeth,y.Teeth);
        return null;
    }
}

// Flechas de giro, velocidad de cada rueda y avance de las cadenas sobre el croquis.
public sealed partial class AssemblyCanvas
{
    /// <summary>Muestra el giro y las velocidades cuando hay una tracción marcada.</summary>
    public bool ShowMotion { get; set; }=true;
    static readonly Brush TurnInk=Frozen(new SolidColorBrush(Color.FromRgb(22,78,122))),DriveInk=Frozen(new SolidColorBrush(Color.FromRgb(200,82,18))),BadInk=Frozen(new SolidColorBrush(Color.FromRgb(192,57,43)));
    AssemblyMotionResult? motion;

    void SolveMotion()=>motion=ShowMotion&&Document is not null&&!ChainMode?AssemblyMotion.Solve(Document,Resolve):null;
    Brush MotionInk(AssemblyNode n)=>motion!.Broken.Contains(n.Id)?BadInk:n.Id==motion.DriveId?DriveInk:TurnInk;
    string MotionText(AssemblyNode n)=>motion!.Broken.Contains(n.Id)?"No cuadra":n.Id==motion.DriveId?"Tracción":motion.Nodes[n.Id].Label;

    /// <summary>Dentro de la rueda si cabe; si es pequeña, justo debajo.</summary>
    Rect MotionLabel(AssemblyNode n)
    {
        var c=ToScreen(n.X,n.Y);double r=Radius(n)*zoom;var ft=Format(MotionText(n),11.5,Ink);double w=ft.Width+10,h=ft.Height+2,dy=r*0.62;
        if(Math.Sqrt(Math.Max(0,r*r*0.8-dy*dy))*2<w)dy=r+h/2+5*ui;
        return new(c.X-w/2,c.Y+dy-h/2,w,h);
    }

    void DrawTurn(DrawingContext dc,AssemblyNode n)
    {
        if(motion is null||!motion.Nodes.TryGetValue(n.Id,out var m))return;
        var c=ToScreen(n.X,n.Y);double r=Math.Max(Radius(n)*zoom*0.66,9*ui),half=0.95;var ink=MotionInk(n);double w=(n.Id==motion.DriveId?3.4:2.4)*ui;
        Point P(double a,double rad)=>new(c.X+rad*Math.Sin(a),c.Y-rad*Math.Cos(a)); // ángulo desde arriba, en sentido horario
        double s=m.Clockwise?1:-1,head=Math.Clamp(r*0.3,6*ui,12*ui),end=half-head/r*0.8;
        var arc=new StreamGeometry();using(var ctx=arc.Open()){ctx.BeginFigure(P(-half*s,r),true,false);ctx.ArcTo(P(end*s,r),new Size(r,r),0,false,s>0?SweepDirection.Clockwise:SweepDirection.Counterclockwise,true,false);}arc.Freeze();
        var pen=new Pen(ink,w){StartLineCap=PenLineCap.Round};pen.Freeze();dc.DrawGeometry(null,pen,arc);
        var tip=P((half+head/r*0.35)*s,r);var tail=P(end*s,r);var v=tip-tail;v.Normalize();var side=new Vector(-v.Y,v.X)*head*0.55;Arrow(dc,ink,tip,tail+side,tail-side);
    }

    void DrawTurnLabel(DrawingContext dc,AssemblyNode n)
    {
        if(motion is null||!motion.Nodes.ContainsKey(n.Id))return;
        var box=MotionLabel(n);Text(dc,MotionText(n),new Point(box.X+box.Width/2,box.Y+box.Height/2),11.5,MotionInk(n),true);
    }

    static void Arrow(DrawingContext dc,Brush ink,Point a,Point b,Point c){var g=new StreamGeometry();using(var ctx=g.Open()){ctx.BeginFigure(a,true,true);ctx.LineTo(b,true,false);ctx.LineTo(c,true,false);}g.Freeze();dc.DrawGeometry(ink,null,g);}

    /// <summary>Punta de flecha sobre los tramos rectos: hacia dónde corre la cadena.</summary>
    void DrawChainFlow(DrawingContext dc,AssemblyChain chain,ChainLayout layout,Color color)
    {
        if(motion is null||!motion.ChainForward.TryGetValue(chain.Id,out bool forward))return;
        var ink=new SolidColorBrush(Color.FromRgb(color.R,color.G,color.B));ink.Freeze();double size=11*ui;
        foreach(var l in layout.Lines)
        {
            var a=ToScreen(l.A.X,l.A.Y);var b=ToScreen(l.B.X,l.B.Y);var v=b-a;if(v.Length<70*ui)continue;var at=a+v*(forward?0.3:0.7);v.Normalize();if(!forward)v=-v;
            var side=new Vector(-v.Y,v.X)*size*0.72;Arrow(dc,ink,at+v*size,at-v*size*0.5+side,at-v*size*0.5-side);
        }
    }
}
