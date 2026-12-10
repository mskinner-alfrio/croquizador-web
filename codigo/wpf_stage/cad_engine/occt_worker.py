"""Local OCCT solid builder. Coordinates: X axial, Y right at angle 90, Z up.
JSON in/out is the process boundary; no document or catalog is modified.
"""
import json
import math
import sys
from pathlib import Path

from OCP.gp import gp_Pnt, gp_Dir, gp_Ax2, gp_Vec, gp_Trsf, gp_Ax1, gp_Lin
from OCP.BRepPrimAPI import BRepPrimAPI_MakeCylinder, BRepPrimAPI_MakeBox, BRepPrimAPI_MakeCone, BRepPrimAPI_MakePrism
from OCP.BRepBuilderAPI import BRepBuilderAPI_MakePolygon, BRepBuilderAPI_MakeFace, BRepBuilderAPI_Transform, BRepBuilderAPI_MakeWire, BRepBuilderAPI_MakeEdge
from OCP.GeomAPI import GeomAPI_Interpolate
from OCP.TColgp import TColgp_HArray1OfPnt
from OCP.BRepAlgoAPI import BRepAlgoAPI_Fuse, BRepAlgoAPI_Cut
from OCP.BRepCheck import BRepCheck_Analyzer
from OCP.BRepGProp import BRepGProp
from OCP.GProp import GProp_GProps
from OCP.ShapeUpgrade import ShapeUpgrade_UnifySameDomain
from OCP.HLRAlgo import HLRAlgo_Projector
from OCP.HLRBRep import HLRBRep_Algo, HLRBRep_HLRToShape
from OCP.BRepLib import BRepLib
from OCP.TopExp import TopExp_Explorer
from OCP.TopAbs import TopAbs_EDGE, TopAbs_FACE, TopAbs_SOLID, TopAbs_REVERSED, TopAbs_IN
from OCP.BRepClass3d import BRepClass3d_SolidClassifier
from OCP.IntCurvesFace import IntCurvesFace_ShapeIntersector
from OCP.TopoDS import TopoDS
from OCP.BRepAdaptor import BRepAdaptor_Curve
from OCP.BRepFilletAPI import BRepFilletAPI_MakeFillet, BRepFilletAPI_MakeChamfer
from OCP.GeomAbs import GeomAbs_Circle
from OCP.GCPnts import GCPnts_QuasiUniformDeflection
from OCP.BRepMesh import BRepMesh_IncrementalMesh
from OCP.BRep import BRep_Tool
from OCP.TopLoc import TopLoc_Location

EPS = 0.01

def positive(value, label):
    value = float(value)
    if not math.isfinite(value) or value <= 0:
        raise ValueError(f"{label}: debe ser positivo")
    return value

def cylinder(x, radius, length, y=0, z=0, direction=(1, 0, 0)):
    return BRepPrimAPI_MakeCylinder(gp_Ax2(gp_Pnt(x, y, z), gp_Dir(*direction)), radius, length).Shape()

def volume(shape):
    props = GProp_GProps()
    BRepGProp.VolumeProperties_s(shape, props)
    return props.Mass()

def boolean(shape, tool, subtract, label):
    op = (BRepAlgoAPI_Cut if subtract else BRepAlgoAPI_Fuse)(shape, tool)
    op.SetFuzzyValue(1e-7)
    op.Build()
    if not op.IsDone() or op.Shape().IsNull():
        raise ValueError(f"Falló operación CAD: {label}")
    result = op.Shape()
    if not BRepCheck_Analyzer(result).IsValid():
        raise ValueError(f"Sólido inválido tras {label}")
    if subtract and volume(shape) - volume(result) < 1e-6:
        raise ValueError(f"{label}: el mecanizado no corta material")
    return result

def outer(e):
    if e.get('Type') != 'crown':
        return e['Diameter']
    if e.get('OuterDiameter', 0) > 0:
        return e['OuterDiameter']
    z = max(6, e.get('Teeth', 20))
    if e.get('Family') == 'gear':
        return e['Module'] * (z + 2)
    if e.get('Family') == 'mesh':
        return e.get('MeshPitchDiameter', 0) + 2 * max(e.get('MeshWire', 1), 1) if e.get('MeshPitchDiameter', 0) > 0 else 70
    p = e['Pitch']; roller = e['RollerDiameter']; dp = p / math.sin(math.pi / z)
    return (dp + p * (1 - 1.6 / z) - roller + dp + 1.25 * p - roller) / 2

def crown(x, e, length):
    # Same radial law as the validated editor, extruded as an actual closed solid.
    z = int(e.get('Teeth', 20)); family = e.get('Family', 'chain'); ro = outer(e) / 2
    if not 6 <= z <= 120:
        raise ValueError('Dientes fuera del intervalo 6-120')
    if family == 'gear': root = max(.5, e['Module'] * (z - 2.5) / 2)
    elif family == 'mesh': root = max(1, e.get('MeshPitchDiameter', 2 * ro * .9) / 2 - e.get('MeshWire', 1) * .7)
    else: root = max(1, e['Pitch'] / math.sin(math.pi / z) / 2 - e['RollerDiameter'] / 2)
    wire = BRepBuilderAPI_MakeWire()
    def smooth(t):
        t = max(0, min(1, t)); return t*t*(3-2*t)
    samples = 24
    points=[]
    for i in range(z * samples + 1):
        u = (i % samples) / samples; q = min(u, 1-u)
        if family == 'chain':
            f = .035*smooth(q/.16) if q < .16 else .035+.90*smooth((q-.16)/.23) if q < .39 else .935+.065*smooth((q-.39)/.11)
            radius = root + (ro-root)*f - .012*(ro-root)*((q-.5)/.11)**2
        elif family == 'gear':
            f = .02*smooth(q/.20) if q < .20 else .02+.96*smooth((q-.20)/.17) if q < .37 else .98+.02*smooth((q-.37)/.13)
            radius = root + (ro-root)*f
        else:
            f = 0 if q < .28 else smooth((q-.28)/.12) if q < .40 else 1
            radius = root+(ro-root)*f
        a = 2*math.pi*i/(z*samples)
        points.append(gp_Pnt(x, math.sin(a)*radius, math.cos(a)*radius))
    # Each tooth is a continuous spline surface, so HLR doesn't draw mesh facets.
    for tooth in range(z):
        curve_points=TColgp_HArray1OfPnt(1,samples+1)
        for i,p in enumerate(points[tooth*samples:tooth*samples+samples+1],1):curve_points.SetValue(i,p)
        interpolate=GeomAPI_Interpolate(curve_points,False,1e-7);interpolate.Perform()
        if not interpolate.IsDone():raise ValueError('No se pudo construir el perfil de diente')
        wire.Add(BRepBuilderAPI_MakeEdge(interpolate.Curve()).Edge())
    face = BRepBuilderAPI_MakeFace(wire.Wire()).Face()
    solid=BRepPrimAPI_MakePrism(face, gp_Vec(length, 0, 0)).Shape()
    rows=int(e.get('Rows',1)) if family=='chain' else 1
    if rows>1:
        widths={'05B':2.8,'06B':5.3,'08B':7.2,'10B':9.2,'12B':11.1,'16B':16.2,'20B':18.5}
        code=e.get('ChainCode','').split('-')[0]
        if code not in widths:raise ValueError('Cadena múltiple sin anchura de hilera conocida')
        row_width=widths[code]
        if length<=rows*row_width:raise ValueError('Anchura insuficiente para separar las hileras')
        gap=(length-rows*row_width)/(rows-1)
        # Relieve the tooth ring between rows down to the inscribed root profile.
        core=min(math.hypot(p.Y(),p.Z()) for p in points)-.02
        for i in range(rows-1):
            at=x+row_width+i*(row_width+gap)
            sleeve=boolean(cylinder(at,ro+1,gap),cylinder(at-EPS,core,gap+2*EPS),True,'Herramienta entre hileras')
            solid=boolean(solid,sleeve,True,'Separación de hileras')
    return solid

def bore(part, e):
    return max(0, part.get('Bore', 0) if part.get('DocumentType') != 'shaft' or part.get('ShaftSingleBore', True) else e.get('AxialBoreDiameter', 0))

def build(part, tooth_axial_edges=None):
    elements = part.get('Elements', [])
    if not elements: raise ValueError('Documento sin tramos')
    starts = {}; x = 0; shape = None; operations = []
    for e in elements:
        length = positive(e.get('Width', 15) if e.get('Type') == 'crown' else e.get('Length', 20), 'Longitud')
        diameter = positive(outer(e), 'Sección exterior')
        starts[e['Id']] = (x, length, e)
        if e.get('Type') == 'crown':
            solid = crown(x, e, length)
            if tooth_axial_edges is not None:
                # Provenance for the PDF's simplified lateral view. Project the
                # actual unmachined tooth solid, not an approximate radial band:
                # rear teeth also project through the centre of the crown.
                v,h=projection(solid,(0,-1,0),(1,0,0),1)
                rows=int(e.get('Rows',1)) if e.get('Family','chain')=='chain' else 1
                row_width=length if rows==1 else {'05B':2.8,'06B':5.3,'08B':7.2,'10B':9.2,'12B':11.1,'16B':16.2,'20B':18.5}[e['ChainCode'].split('-')[0]]
                gap=0 if rows==1 else (length-rows*row_width)/(rows-1)
                intervals=[(x+i*(row_width+gap),x+i*(row_width+gap)+row_width) for i in range(rows)]
                for line in v+h:
                    xs=[p[0] for p in line];ys=[p[1] for p in line]
                    if max(xs)-min(xs)>1e-5 and max(ys)-min(ys)<1e-5 and any(min(xs)>=a-1e-5 and max(xs)<=b+1e-5 for a,b in intervals):
                        tooth_axial_edges.append([[min(xs),ys[0]],[max(xs),ys[0]]])
        elif e.get('Section') == 'square': solid = BRepPrimAPI_MakeBox(gp_Pnt(x, -diameter/2, -diameter/2), length, diameter, diameter).Shape()
        else: solid = cylinder(x, diameter/2, length)
        if e.get('FlatEnabled', False):
            if part.get('DocumentType')!='shaft' or e.get('Type','body')!='body' or e.get('Section','round')!='round':raise ValueError('Planificado solo en tramo circular de eje')
            remaining=positive(e.get('FlatRemaining',0),'Medida restante')
            if not diameter/2 < remaining < diameter:raise ValueError('Medida restante fuera del tramo')
            # Cut on the isolated segment: the plane never removes neighboring bodies.
            offset=remaining-diameter/2
            tool=BRepPrimAPI_MakeBox(gp_Pnt(x-EPS,-diameter,offset),length+2*EPS,2*diameter,diameter).Shape()
            tr=gp_Trsf();tr.SetRotation(gp_Ax1(gp_Pnt(0,0,0),gp_Dir(1,0,0)),-math.radians(e.get('FlatAngle',0)))
            solid=boolean(solid,BRepBuilderAPI_Transform(tool,tr,True).Shape(),True,'Planificado longitudinal')
            operations.append('Planificado longitudinal')
        if e.get('ExternalThread',False):operations.append('Rosca exterior indicada (sin hélice)')
        shape = solid if shape is None else boolean(shape, solid, False, e.get('Label', 'Tramo'))
        x += length
    total = x; gross = volume(shape)
    for start, length, e in starts.values():
        d = bore(part, e)
        if d:
            if d >= outer(e): raise ValueError('Agujero axial mayor que el tramo')
            lead=EPS if start==0 else 0;trail=EPS if abs(start+length-total)<EPS else 0
            shape = boolean(shape, cylinder(start-lead, d/2, length+lead+trail), True, 'Agujero axial')
    for r in part.get('Recesses', []):
        depth = positive(r['Depth'], 'Profundidad cajeado')
        if depth > total: raise ValueError('Cajeado fuera de la pieza')
        left = r.get('Side', '').startswith('Izq'); pos = -EPS if left else total+EPS
        direction = (1,0,0) if left else (-1,0,0)
        r1 = positive(r['EntranceDiameter'], 'Entrada cajeado')/2; r2 = positive(r['BottomDiameter'], 'Fondo cajeado')/2
        for start,length,e in starts.values():
            near=start if left else total-start-length
            far=start+length if left else total-start
            if near>=depth:continue
            for distance in (max(0,near),min(depth,far)):
                radius=r1+(r2-r1)*distance/depth
                if radius>= (e['Diameter']/2 if e.get('Type')!='crown' else outer(e)/2):
                    raise ValueError('El cajeado alcanza el contorno exterior de un tramo')
        axis = gp_Ax2(gp_Pnt(pos,0,0),gp_Dir(*direction))
        tool = cylinder(pos,r1,depth+EPS,direction=direction) if abs(r1-r2)<1e-7 else BRepPrimAPI_MakeCone(axis,r1,r2,depth+EPS).Shape()
        shape = boolean(shape, tool, True, 'Cajeado')
        operations.append('Cajeado')
    # Real topological edge treatments, before keyways interrupt the circular edge.
    simplify=ShapeUpgrade_UnifySameDomain(shape,True,True,False);simplify.Build();shape=simplify.Shape()
    for finish in part.get('Edges',[]):
        start,length,e=starts[finish['ElementId']];right=finish['Side']=='Derecha';at=start+length if right else start
        radius=e['Diameter']/2 if finish['Target']=='Exterior' else bore(part,e)/2
        if finish['Target']=='Interior':
            for recess in part.get('Recesses',[]):
                distance=at if recess['Side'].startswith('Izq') else total-at
                if -EPS<=distance<=recess['Depth']+EPS:radius=max(radius,(recess['EntranceDiameter']+(recess['BottomDiameter']-recess['EntranceDiameter'])*distance/recess['Depth'])/2)
        found=[];edges=TopExp_Explorer(shape,TopAbs_EDGE)
        while edges.More():
            edge=TopoDS.Edge_s(edges.Current());curve=BRepAdaptor_Curve(edge)
            if curve.GetType()==GeomAbs_Circle:
                circle=curve.Circle();center=circle.Location()
                if abs(center.X()-at)<1e-5 and abs(center.Y())<1e-5 and abs(center.Z())<1e-5 and abs(circle.Radius()-radius)<1e-5:found.append(edge)
            edges.Next()
        if not found:raise ValueError('No existe el borde circular seleccionado para el acabado')
        builder=BRepFilletAPI_MakeFillet(shape) if finish['Kind']=='Radio' else BRepFilletAPI_MakeChamfer(shape)
        # Explorer can revisit the same seam edge from adjacent faces.
        chosen=[]
        for edge in found:
            if any(edge.IsSame(previous) for previous in chosen):continue
            chosen.append(edge);builder.Add(positive(finish['Size'],'Acabado de borde'),edge)
        builder.Build()
        if not builder.IsDone() or not BRepCheck_Analyzer(builder.Shape()).IsValid():raise ValueError('No se pudo construir el chaflán/radio. Reduce la medida o separa mecanizados.')
        shape=builder.Shape();operations.append(finish['Kind']+' '+finish['Target'].lower())
    for groove in part.get('Grooves',[]):
        start,length,e=starts[groove['ElementId']];pos=start+groove['LocalAxial'];width=positive(groove['Width'],'Ancho ranura');depth=positive(groove['Depth'],'Profundidad ranura')
        if groove['LocalAxial']<=0 or groove['LocalAxial']+width>=length:raise ValueError('Ranura fuera del elemento')
        if groove['Target']=='Exterior':
            radius=e['Diameter']/2
            ring=boolean(cylinder(pos,radius+1,width),cylinder(pos-EPS,radius-depth,width+2*EPS),True,'Herramienta ranura exterior')
        else:
            radius=bore(part,e)/2
            for recess in part.get('Recesses',[]):
                distance=pos if recess['Side'].startswith('Izq') else total-pos
                if -EPS<=distance<=recess['Depth']+EPS:radius=max(radius,(recess['EntranceDiameter']+(recess['BottomDiameter']-recess['EntranceDiameter'])*distance/recess['Depth'])/2)
            ring=cylinder(pos,radius+depth,width)
        shape=boolean(shape,ring,True,'Ranura circlip');operations.append('Ranura circlip '+groove['Target'].lower())
    if part.get('DocumentType') != 'shaft' and part.get('Keyway') and part.get('Bore',0)>0:
        width=positive(part['KeyWidth'],'Ancho chavetero'); depth=positive(part['KeyDepth'],'Profundidad chavetero'); radius=part['Bore']/2
        # Width intersects the circular bore; top is measured from the bore radius.
        bottom=max(0, math.sqrt(max(0,radius*radius-width*width/4))-.01)
        tool=BRepPrimAPI_MakeBox(gp_Pnt(-EPS,-width/2,bottom),total+2*EPS,width,radius+depth-bottom).Shape()
        shape=boolean(shape,tool,True,'Chavetero interior');operations.append('Chavetero interior')
    if part.get('DocumentType')=='shaft' and part.get('ShaftInternalKeyway'):
        width=positive(part['KeyWidth'],'Ancho interior');depth=positive(part['KeyDepth'],'Profundidad interior')
        bored=False
        for start,length,e in starts.values():
            radius=bore(part,e)/2
            if radius<=0:continue
            bored=True
            if width>=2*radius or radius+depth>=e['Diameter']/2:raise ValueError('Chavetero interior sin espesor suficiente')
            bottom=max(0,math.sqrt(max(0,radius*radius-width*width/4))-.01)
            tool=BRepPrimAPI_MakeBox(gp_Pnt(start,-width/2,bottom),length,width,radius+depth-bottom).Shape()
            shape=boolean(shape,tool,True,'Chavetero interior de eje')
        if not bored:raise ValueError('Chavetero interior sin agujero axial')
        operations.append('Chavetero interior de eje')
    profile_before_keyways=shape
    for key_index,k in enumerate(part.get('ShaftKeyways',[])):
        start,length,e=starts[k['ElementId']]; local=k['LocalAxial']; cut=k['Length']; r=e['Diameter']/2
        if e.get('Section','round')!='round' or local<0 or local+cut>length+EPS: raise ValueError('Chavetero de eje fuera del tramo')
        width=positive(k['Width'],'Ancho chavetero'); depth=positive(k['Depth'],'Profundidad chavetero')
        # Segment joins are not necessarily open faces. Query actual adjacent material.
        def closed_end(x):
            a=math.radians(k.get('Angle',0))
            for lateral in (0,-width*.49,width*.49):
                for normal in (r-depth+.0001,r-depth/2,r-.0001):
                    y=lateral*math.cos(a)+normal*math.sin(a);z=normal*math.cos(a)-lateral*math.sin(a)
                    if BRepClass3d_SolidClassifier(profile_before_keyways,gp_Pnt(x,y,z),1e-7).State()==TopAbs_IN:return True
            return False
        caps=part.get('KeywayEndCaps')
        rounded_left,rounded_right=caps[key_index] if caps is not None else (closed_end(start+local-.0001),closed_end(start+local+cut+.0001))
        cap=width/2; left=start+local+(cap if rounded_left else 0);right=start+local+cut-(cap if rounded_right else 0)
        if right<left-EPS:raise ValueError('Chavetero demasiado corto para sus extremos redondeados')
        tool=None
        if right-left>EPS:tool=BRepPrimAPI_MakeBox(gp_Pnt(left,-cap,r-depth),right-left,width,depth+EPS).Shape()
        for rounded,at in ((rounded_left,left),(rounded_right,right)):
            if rounded:
                end=BRepPrimAPI_MakeCylinder(gp_Ax2(gp_Pnt(at,0,r-depth),gp_Dir(0,0,1)),cap,depth+EPS).Shape()
                tool=end if tool is None else boolean(tool,end,False,'Extremo redondeado chavetero')
        if tool is None:raise ValueError('Chavetero sin longitud útil')
        tr=gp_Trsf();tr.SetRotation(gp_Ax1(gp_Pnt(0,0,0),gp_Dir(1,0,0)),-math.radians(k.get('Angle',0)))
        shape=boolean(shape,BRepBuilderAPI_Transform(tool,tr,True).Shape(),True,'Chavetero de eje');operations.append('Chavetero de eje')
    for s in part.get('SetScrews',[]):
        start,length,e=starts[s['ElementId']];local=s['LocalAxial'];angle=math.radians(s['Angle']); r=e['Diameter']/2
        if e.get('Type','body')!='body' or not 0<=local<=length:raise ValueError('Prisionero fuera del cuerpo')
        if e.get('Section')=='square':r/=max(abs(math.sin(angle)),abs(math.cos(angle)))
        elif e.get('FlatEnabled',False):
            dot=math.cos(angle-math.radians(e.get('FlatAngle',0)))
            if dot>0:r=min(r,(e['FlatRemaining']-r)/dot)
        toolr=tool_radius(s['Thread'])
        if local-toolr < -EPS or local+toolr>length+EPS:raise ValueError('Alojamiento prisionero fuera del tramo')
        inward=(0,-math.sin(angle),-math.cos(angle))
        tool=cylinder(start+local,toolr,r+2*EPS,math.sin(angle)*(r+EPS),math.cos(angle)*(r+EPS),inward)
        shape=boolean(shape,tool,True,'Alojamiento prisionero');operations.append('Alojamiento prisionero')
    blind_bottoms=[]
    for h in part.get('ExtraHoles',[]):
        if h.get('ThroughWholePart',False) and (h['Kind']!='Pasante' or h.get('Direction')=='Lateral (radial)'):raise ValueError('Pasante por toda la pieza incompatible con el tipo o entrada')
        start,length,e=starts[h['ElementId']];a=math.radians(h['Angle']); y=math.sin(a)*h['Radius'];z=math.cos(a)*h['Radius']; tr=tool_radius(h['Size'])
        if h.get('Direction')=='Lateral (radial)':
            if e.get('Type','body')!='body':raise ValueError('Entrada lateral incompatible')
            clearance=tr*1.8 if h['Kind']=='Avellanado' else tr
            local=h['LocalAxial']
            if local-clearance < -EPS or local+clearance>length+EPS:raise ValueError('Taladro lateral fuera del tramo')
            def radius(angle):
                r=e['Diameter']/2
                if e.get('Section')=='square':return r/max(abs(math.sin(angle)),abs(math.cos(angle)))
                dot=math.cos(angle-math.radians(e.get('FlatAngle',0)))
                return min(r,(e['FlatRemaining']-r)/dot) if e.get('FlatEnabled',False) and dot>0 else r
            r=radius(a);travel=r+radius(a+math.pi)
            depth=travel if h['Kind']=='Pasante' else positive(h['Depth'],'Profundidad radial')
            if depth>travel+EPS:raise ValueError('Profundidad radial fuera del tramo')
            # Start outside the nominal circumscribed envelope so the whole cutter
            # reaches curved/square/flat surfaces; depth is from the centre-line entry.
            lead=max(e['Diameter']/2*math.sqrt(2),r)+clearance-r+EPS
            pos=start+local;y=math.sin(a)*(r+lead);z=math.cos(a)*(r+lead)
            direction=(0,-math.sin(a),-math.cos(a));depth+=lead
        else:
            if h.get('Direction') not in ('Cara izquierda','Cara derecha'):raise ValueError('Entrada no compatible')
            right=h.get('Direction')=='Cara derecha';whole=h['Kind']=='Pasante' and h.get('ThroughWholePart',False)
            depth=total if whole else length if h['Kind']=='Pasante' else positive(h['Depth'],'Profundidad taladro')
            if whole:start=0;length=total
            if depth>length+EPS:raise ValueError('Taladro fuera del elemento')
            pos=start+length+EPS if right else start-EPS; direction=(-1,0,0) if right else (1,0,0)
        # Only a through cut overruns its end. Blind depth ends at the stated tip.
        cut_depth=depth+2*EPS if h['Kind']=='Pasante' else depth+(EPS if h.get('Direction')!='Lateral (radial)' else 0)
        if h['Kind']=='Ciego':
            tip=(pos+direction[0]*(cut_depth+.0001),y+direction[1]*(cut_depth+.0001),z+direction[2]*(cut_depth+.0001))
            blind_bottoms.append((tip,direction,tr))
        shape=boolean(shape,cylinder(pos,tr,cut_depth,y,z,direction),True,'Taladro/rosca');operations.append('Taladro/rosca')
        if h['Kind']=='Avellanado':
            if h.get('Direction')=='Lateral (radial)':y=math.sin(a)*(r+EPS);z=math.cos(a)*(r+EPS)
            tool=BRepPrimAPI_MakeCone(gp_Ax2(gp_Pnt(pos,y,z),gp_Dir(*direction)),tr*1.8,tr,min(depth,tr*.8)).Shape()
            shape=boolean(shape,tool,True,'Avellanado')
    # Test final solid too: a later operation must not open the floor of a blind hole.
    for tip,direction,radius in blind_bottoms:
        tangent=(0,0,1) if abs(direction[0])>.5 else (1,0,0)
        cross=(direction[1]*tangent[2]-direction[2]*tangent[1],direction[2]*tangent[0]-direction[0]*tangent[2],direction[0]*tangent[1]-direction[1]*tangent[0])
        for ring in (0,.5,.999):
            for i in range(1 if ring==0 else 32):
                a=i*math.pi/16
                point=gp_Pnt(*(tip[j]+radius*ring*(math.cos(a)*tangent[j]+math.sin(a)*cross[j]) for j in range(3)))
                if BRepClass3d_SolidClassifier(shape,point,1e-7).State()!=TopAbs_IN:raise ValueError('Taladro ciego sin fondo material: reduce profundidad o selecciona Pasante')
    unify=ShapeUpgrade_UnifySameDomain(shape,True,True,False);unify.Build();shape=unify.Shape()
    if not BRepCheck_Analyzer(shape).IsValid():raise ValueError('Sólido final inválido')
    count=0;it=TopExp_Explorer(shape,TopAbs_SOLID)
    while it.More():count+=1;it.Next()
    if count!=1:raise ValueError(f'El perfil genera {count} sólidos desconectados')
    return shape,{'valid':True,'solidCount':count,'grossVolume':gross,'volume':volume(shape),'operations':operations}

def tool_radius(text):
    value=''.join(c for c in str(text) if c.isdigit() or c in '.,').replace(',','.')
    return positive(value,'Diámetro herramienta')/2

def projection(shape, direction=(1,-1,1), xdir=(1,1,0), mirror=1):
    algo=HLRBRep_Algo();algo.Add(shape)
    # Orthographic isometric: axis runs from back-left/up to front-right/down.
    algo.Projector(HLRAlgo_Projector(gp_Ax2(gp_Pnt(0,0,0),gp_Dir(*direction),gp_Dir(*xdir))))
    algo.Update();algo.Hide();result=HLRBRep_HLRToShape(algo)
    def curves(compounds):
        lines=[]
        for compound in compounds:
            if compound.IsNull():continue
            BRepLib.BuildCurves3d_s(compound,1e-7)
            it=TopExp_Explorer(compound,TopAbs_EDGE)
            while it.More():
                edge=TopoDS.Edge_s(it.Current());curve=BRepAdaptor_Curve(edge)
                points=GCPnts_QuasiUniformDeflection(curve,.006)
                if points.IsDone():
                    line=[[mirror*points.Value(i).X(),-points.Value(i).Y()] for i in range(1,points.NbPoints()+1)]
                    if len(line)>1:lines.append(line)
                it.Next()
        return lines
    # G1 transition edges delimit filleted mouths. Omitting them opens the bore
    # contour even though the solid is valid. G-N seam edges are intentionally
    # excluded: a periodic cylinder seam is not a physical machining edge.
    return curves([result.VCompound(),result.OutLineVCompound(),result.Rg1LineVCompound()]), curves([result.HCompound(),result.OutLineHCompound(),result.Rg1LineHCompound()])

def mesh(shape):
    BRepMesh_IncrementalMesh(shape,.16,False,.25,True)
    vertices=[];triangles=[];it=TopExp_Explorer(shape,TopAbs_FACE)
    while it.More():
        face=TopoDS.Face_s(it.Current());location=TopLoc_Location();tri=BRep_Tool.Triangulation_s(face,location)
        if tri is not None:
            offset=len(vertices);transform=location.Transformation()
            for i in range(1,tri.NbNodes()+1):
                p=tri.Node(i).Transformed(transform);vertices.append([p.X(),p.Y(),p.Z()])
            for i in range(1,tri.NbTriangles()+1):
                a,b,c=tri.Triangle(i).Get()
                if face.Orientation()==TopAbs_REVERSED:b,c=c,b
                triangles.extend([offset+a-1,offset+b-1,offset+c-1])
        it.Next()
    return vertices,triangles

def thread_symbols(part, shape):
    """Symbolic transverse rings on the actual threaded surface, not solid grooves.

    Keep model volume and bore dimensions unchanged. Test material and ray
    occlusion against the finished OCCT solid, including flats and all cuts.
    The ring spacing is an integer multiple of the pitch when simplified for
    legibility. These curves must never be interpreted as exact helical edges.
    """
    if not any(e.get('ExternalThread',False) for e in part.get('Elements',[])):
        return [], [], 0
    classifier=BRepClass3d_SolidClassifier(shape)
    ray=IntCurvesFace_ShapeIntersector();ray.Load(shape,1e-7)
    eye=gp_Dir(1,-1,1);v=(eye.X(),eye.Y(),eye.Z())
    far=sum(e.get('Width',15) if e.get('Type')=='crown' else e.get('Length',20) for e in part['Elements'])+max(outer(e) for e in part['Elements'])+1
    projected=[];spatial=[];count=0;start=0
    def split(points, output):
        line=[]
        for point in points+[None]:
            if point is None:
                if len(line)>1:output.append(line)
                line=[]
            else:line.append(point)
    for e in part.get('Elements',[]):
        length=e.get('Width',15) if e.get('Type')=='crown' else e.get('Length',20)
        if e.get('ExternalThread',False):
            if part.get('DocumentType')!='shaft' or e.get('Type','body')!='body' or e.get('Section','round')!='round':
                raise ValueError('Rosca exterior solo en tramo circular de eje')
            pitch=positive(e.get('ThreadPitch',0),'Paso de rosca');radius=e['Diameter']/2
            if pitch>=radius:raise ValueError('Paso incompatible con diámetro de rosca')
            stride=max(1,math.ceil(length/pitch/18));step=pitch*stride
            if step>=length:step=length/2
            at=step/2
            while at<length-EPS:
                world=[];screen=[];any_surface=False
                for i in range(145):
                    angle=2*math.pi*i/144;sy=math.sin(angle);sz=math.cos(angle)
                    point=(start+at,radius*sy,radius*sz)
                    classifier.Perform(gp_Pnt(point[0],(radius-.002)*sy,(radius-.002)*sz),1e-7)
                    if classifier.State()!=TopAbs_IN:
                        world.append(None);screen.append(None);continue
                    # Retain only the original cylindrical surface (no flat face or hole).
                    classifier.Perform(gp_Pnt(point[0],(radius+.002)*sy,(radius+.002)*sz),1e-7)
                    if classifier.State()==TopAbs_IN:
                        world.append(None);screen.append(None);continue
                    any_surface=True
                    world.append([point[0],(radius+.004)*sy,(radius+.004)*sz])
                    if sy*v[1]+sz*v[2]<=.002:
                        screen.append(None);continue
                    origin=gp_Pnt(*(point[j]+v[j]*.003 for j in range(3)))
                    ray.Perform(gp_Lin(origin,eye),0,far)
                    if not ray.IsDone():raise ValueError('No se pudo comprobar visibilidad del rayado de rosca')
                    if any(ray.WParameter(j)>.002 for j in range(1,ray.NbPnt()+1)):
                        screen.append(None);continue
                    # Same orthographic basis as projection(): x=(1,1,0), y=(-1,1,2).
                    screen.append([(point[0]+point[1])/math.sqrt(2),(point[0]-point[1]-2*point[2])/math.sqrt(6)])
                split(world,spatial);split(screen,projected)
                if any_surface:count+=1
                at+=step
        start+=length
    return projected,spatial,count

def run(part):
    tooth_axial_edges=[]
    shape,stats=build(part,tooth_axial_edges);visible,hidden=projection(shape);vertices,indices=mesh(shape)
    if not visible or not vertices:raise ValueError('Proyección o malla CAD vacía')
    thread_visible,thread_curves,symbols=thread_symbols(part,shape)
    stats['threadSymbolCount']=symbols
    views={}
    for name,direction,xdir,mirror in [('left',(-1,0,0),(0,-1,0),-1),('right',(1,0,0),(0,1,0),-1),('side',(0,-1,0),(1,0,0),1)]:
        v,h=projection(shape,direction,xdir,mirror);views[name]={'visible':v,'hidden':h}
        if name=='side':views[name]['toothAxialEdges']=tooth_axial_edges
    return {'engine':'Open CASCADE 7.9.3','stats':stats,'visible':visible,'hidden':hidden,'vertices':vertices,'indices':indices,'views':views,
            'threadVisible':thread_visible,'threadCurves':thread_curves}

if __name__=='__main__':
    try:
        part=json.loads(Path(sys.argv[1]).read_text(encoding='utf-8-sig'))
        result=run(part)
        Path(sys.argv[2]).write_text(json.dumps(result,separators=(',',':')),encoding='utf-8')
    except Exception as error:
        print(str(error),file=sys.stderr);sys.exit(1)
