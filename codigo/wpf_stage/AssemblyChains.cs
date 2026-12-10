using System.Windows;

namespace CroquizadorWpf;

/// <summary>Un tramo de cadena: recta tangente entre dos ruedas o arco abrazando una rueda (mm del croquis).</summary>
public readonly record struct ChainLine(Point A,Point B);
public readonly record struct ChainArc(Point Center,double Radius,Point From,Point To,bool Clockwise,double Sweep);
public sealed record ChainLayout(List<ChainLine> Lines,List<ChainArc> Arcs,double Length,double Pitch,string Standard)
{
    /// <summary>Eslabones aproximados: longitud/paso redondeado hacia arriba a número par.</summary>
    public int Links=>Pitch>0?(int)(Math.Ceiling(Length/Pitch/2)*2):0;
}

public static class AssemblyChainGeometry
{
    /// <summary>Radio por el que pasa la cadena: diámetro primitivo de la corona, o exterior del tensor.</summary>
    public static double WrapRadius(AssemblyNode n,Part? part,string crownId)
    {
        if(n.Kind=="idler"||part is null)return n.Diameter/2;
        var crown=part.Elements.FirstOrDefault(e=>e.Id==crownId&&e.Type=="crown")??part.Elements.FirstOrDefault(e=>e.Type=="crown");
        return crown is null?AssemblyGeometry.Shape(part).Outer/2:DrawingMetrics.Pitch(crown)/2;
    }

    /// <summary>Trazado de una cadena cerrada. Cada rueda se abraza por fuera o por dentro según el giro del
    /// recorrido en ese punto: así un tensor que empuja desde fuera queda abrazado por su otro lado.</summary>
    public static ChainLayout? Layout(AssemblyChain chain,Func<string,AssemblyNode?> node,Func<AssemblyNode,Part?> resolve)
    {
        var stops=chain.Stops.Select(s=>(stop:s,n:node(s.NodeId))).Where(x=>x.n is not null).ToList();
        if(stops.Count<2)return null;
        int k=stops.Count;
        var c=stops.Select(x=>new Point(x.n!.X,x.n.Y)).ToArray();
        var parts=stops.Select(x=>x.n!.Kind=="part"?resolve(x.n):null).ToArray();
        var r=stops.Select((x,i)=>WrapRadius(x.n!,parts[i],x.stop.CrownId)).ToArray();
        double area=0;for(int i=0;i<k;i++){var a=c[i];var b=c[(i+1)%k];area+=a.X*b.Y-b.X*a.Y;}
        bool cw=area>=0;  // eje Y hacia abajo: área positiva = sentido horario en pantalla
        var side=new int[k];
        for(int i=0;i<k;i++)
        {
            if(k<3){side[i]=1;continue;}
            var p=c[(i+k-1)%k];var q=c[i];var s=c[(i+1)%k];
            double cross=(q.X-p.X)*(s.Y-q.Y)-(q.Y-p.Y)*(s.X-q.X);
            side[i]=Math.Abs(cross)<1e-9||(cross>0)==cw?1:-1;
        }
        for(int i=0;i<k;i++)if(stops[i].stop.Side=="out")side[i]=1;else if(stops[i].stop.Side=="in")side[i]=-1;
        var lines=new List<ChainLine>();var exitPt=new Point[k];var entryPt=new Point[k];double length=0;
        for(int i=0;i<k;i++)
        {
            int j=(i+1)%k;double dx=c[j].X-c[i].X,dy=c[j].Y-c[i].Y,L=Math.Sqrt(dx*dx+dy*dy);
            if(L<1e-6)return null;
            double a=side[i]*r[i],b=side[j]*r[j],th=Math.Atan2(dy,dx),ph=Math.Acos(Math.Clamp((a-b)/L,-1,1)),al=cw?th-ph:th+ph;
            var u=new Vector(Math.Cos(al),Math.Sin(al));
            exitPt[i]=c[i]+u*a;entryPt[j]=c[j]+u*b;lines.Add(new(exitPt[i],entryPt[j]));length+=(entryPt[j]-exitPt[i]).Length;
        }
        var arcs=new List<ChainArc>();
        for(int i=0;i<k;i++)
        {
            bool clockwise=cw==(side[i]>0);
            double ae=Math.Atan2(entryPt[i].Y-c[i].Y,entryPt[i].X-c[i].X),ax=Math.Atan2(exitPt[i].Y-c[i].Y,exitPt[i].X-c[i].X);
            double sweep=clockwise?ax-ae:ae-ax;sweep%=2*Math.PI;if(sweep<0)sweep+=2*Math.PI;
            arcs.Add(new(c[i],r[i],entryPt[i],exitPt[i],clockwise,sweep));length+=r[i]*sweep;
        }
        var crown=stops.Select((x,i)=>parts[i]?.Elements.FirstOrDefault(e=>e.Id==x.stop.CrownId&&e.Type=="crown")??parts[i]?.Elements.FirstOrDefault(e=>e.Type=="crown")).FirstOrDefault(e=>e is not null&&e.Family=="chain");
        return new(lines,arcs,length,crown?.Pitch??0,crown?.ChainCode??"");
    }

    public static IReadOnlyList<AxialElement> Crowns(Part? p)=>p?.Elements.Where(e=>e.Type=="crown").ToList()??[];

    public static string CrownLabel(AxialElement crown,int index,int count)
    {
        string kind=crown.Family=="chain"?$"{crown.ChainCode} Z{crown.Teeth}":crown.Family=="gear"?$"Módulo {crown.Module:0.##} Z{crown.Teeth}":"Banda";
        string pos=count==1?"Corona":count==2?(index==0?"Corona izquierda":"Corona derecha"):$"Corona {index+1}";
        return $"{pos} · {kind}";
    }
}

/// <summary>Reglas al mover: los engranajes del mismo módulo encajan a su distancia de engrane y el resto
/// no puede montarse sobre otra pieza. Con Alt pulsado se mueve libre.</summary>
public static class AssemblyPlacement
{
    public const double SnapMargin=8; // mm: a esta distancia de la posición de engrane, se ajusta sola

    /// <summary>Distancia entre centros de engrane si ambas piezas tienen ruedas dentadas del mismo módulo.</summary>
    public static double? MeshDistance(Part? a,Part? b)
    {
        if(a is null||b is null)return null;
        foreach(var ga in a.Elements.Where(e=>e.Type=="crown"&&e.Family=="gear").OrderByDescending(e=>e.Teeth))
            foreach(var gb in b.Elements.Where(e=>e.Type=="crown"&&e.Family=="gear").OrderByDescending(e=>e.Teeth))
                if(Math.Abs(ga.Module-gb.Module)<1e-6)return ga.Module*(ga.Teeth+gb.Teeth)/2;
        return null;
    }

    public static Point Constrain(AssemblyNode moving,Point wanted,IEnumerable<AssemblyNode> others,Func<AssemblyNode,double> radius,Func<AssemblyNode,Part?> resolve,out AssemblyNode? meshedWith)
    {
        meshedWith=null;var p=wanted;var list=others.Where(o=>o!=moving).ToList();var mp=moving.Kind=="part"?resolve(moving):null;
        for(int pass=0;pass<4;pass++)
        {
            bool changed=false;
            foreach(var o in list)
            {
                var oc=new Point(o.X,o.Y);var v=p-oc;double d=v.Length;
                if(d<1e-6){v=new Vector(1,0);d=0;}else v/=d;
                double? mesh=MeshDistance(mp,o.Kind=="part"?resolve(o):null);
                if(mesh is { } m)
                {
                    if(d<m+SnapMargin&&Math.Abs(d-m)>1e-6){p=oc+v*m;changed=true;}
                    if(Math.Abs((p-oc).Length-m)<1e-3)meshedWith=o;
                }
                else
                {
                    double min=radius(moving)+radius(o)+1;
                    if(d<min-1e-6){p=oc+v*min;changed=true;}
                }
            }
            if(!changed)break;
        }
        return p;
    }
}
