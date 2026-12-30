/* Real BRep model and orthographic HLR. X=axial, Y=right, Z=up. */
(function(root){
 'use strict';
 const EPS=.01, TAU=2*Math.PI;
 function createCAD(r,oc){
  const num=(o,k,d=0)=>o[k]===undefined?d:Number(o[k]);
  const length=e=>num(e,e.Type==='crown'?'Width':'Length');
  const bore=(p,e)=>p.DocumentType==='shaft'&&!p.ShaftSingleBore?num(e,'AxialBoreDiameter'):num(p,'Bore');
  function outer(e){if(e.Type!=='crown')return num(e,'Diameter');if(num(e,'OuterDiameter')>0)return num(e,'OuterDiameter');const z=num(e,'Teeth',20),p=num(e,'Pitch');return e.Family==='gear'?num(e,'Module')*(z+2):e.Family==='mesh'?(num(e,'MeshPitchDiameter',70)+2*Math.max(1,num(e,'MeshWire'))):p/Math.sin(Math.PI/z)+p*(2.25-1.6/z)/2-num(e,'RollerDiameter');}
  const cyl=(x,radius,h,y=0,z=0,dir=[1,0,0])=>r.makeCylinder(radius,h,[x,y,z],dir);
  const check=(s,label)=>{const c=new oc.BRepCheck_Analyzer(s.wrapped,true,false,false);const ok=c.IsValid();c.delete();if(!ok||s.isNull)throw Error('Sólido inválido: '+label);return s;};
  function op(s,t,cut,label){const before=cut?r.measureVolume(s):0;let out;try{out=cut?s.cut(t):s.fuse(t);}catch(e){throw Error('No se pudo construir '+label+'. Revisa medidas y separación.');}check(out,label);if(cut&&before-r.measureVolume(out)<1e-7)throw Error(label+': no corta material real');s.delete();t.delete();return out;}
  function frustum(x,a,b,h,dir=[1,0,0]){if(Math.abs(a-b)<1e-8)return cyl(x,a,h,0,0,dir);let s=r.draw([0,0]).lineTo([0,a]).lineTo([h,b]).lineTo([h,0]).close().sketchOnPlane('XZ').revolve([1,0,0]);if(dir[0]<0)s=s.rotate(180,[0,0,0],[0,1,0]);return s.translateX(x);}
  // Curva que pasa por todos los puntos, como en Windows. Una aproximación oscila y forma lazos en el fondo del diente.
  function through(points){const cells=new oc.NCollection_Array1_gp_Pnt(1,points.length);points.forEach((p,i)=>{const q=new oc.gp_Pnt(...p);cells.SetValue(i+1,q);q.delete();});const list=new oc.NCollection_HArray1_gp_Pnt(cells);
   const maker=new oc.GeomAPI_Interpolate(list,false,1e-7);maker.Perform();if(!maker.IsDone())throw Error('No se pudo construir el perfil de diente');
   const curve=maker.Curve(),edge=new oc.BRepBuilderAPI_MakeEdge(curve),out=r.cast(edge.Edge());edge.delete();curve.delete();maker.delete();list.delete();cells.delete();return out;}
  function crown(x,e,h){const z=num(e,'Teeth'),ro=outer(e)/2;if(z<6||z>120||z%1)throw Error('Dientes: de 6 a 120');let root=e.Family==='gear'?Math.max(.5,num(e,'Module')*(z-2.5)/2):e.Family==='mesh'?Math.max(1,num(e,'MeshPitchDiameter',ro*1.8)/2-num(e,'MeshWire')*.7):Math.max(1,num(e,'Pitch')/Math.sin(Math.PI/z)/2-num(e,'RollerDiameter')/2);
   const smooth=t=>{t=Math.max(0,Math.min(1,t));return t*t*(3-2*t);},edges=[];
   for(let tooth=0;tooth<z;tooth++){const pts=[];for(let i=0;i<=24;i++){const u=i/24,q=Math.min(u,1-u);let f,rr;
     if(e.Family==='gear'){f=q<.2?.02*smooth(q/.2):q<.37?.02+.96*smooth((q-.2)/.17):.98+.02*smooth((q-.37)/.13);rr=root+(ro-root)*f;}
     else if(e.Family==='mesh'){f=q<.28?0:q<.4?smooth((q-.28)/.12):1;rr=root+(ro-root)*f;}
     else{f=q<.16?.035*smooth(q/.16):q<.39?.035+.90*smooth((q-.16)/.23):.935+.065*smooth((q-.39)/.11);rr=root+(ro-root)*f-.012*(ro-root)*((q-.5)/.11)**2;}
     const a=TAU*(tooth+u)/z;pts.push([x,Math.sin(a)*rr,Math.cos(a)*rr]);}
    edges.push(through(pts));}
   const wire=r.assembleWire(edges);let s=new r.Sketch(wire,{defaultDirection:[1,0,0]}).extrude(h);edges.forEach(e=>e.delete());
   const rows=e.Family==='chain'?num(e,'Rows',1):1;if(rows>1){const strands={'05B':[5.64,2.8],'06B':[10.24,5.3],'08B':[13.92,7.2],'10B':[16.59,9.2],'12B':[19.46,11.1],'16B':[31.88,16.2],'20B':[36.45,18.5]}[(e.ChainCode||'').split('-')[0]];let w=strands?h-(rows-1)*strands[0]:0;if(strands&&!(w>0&&w<strands[0]))w=strands[1];if(!w||h<=w*rows)throw Error('Anchura insuficiente para las hileras de cadena');const gap=(h-w*rows)/(rows-1),floor=root-.012*(.5/.11)**2*(ro-root)-.02;for(let i=0;i<rows-1;i++){let tool=op(cyl(x+w+i*(w+gap),ro+1,gap),cyl(x+w+i*(w+gap)-EPS,floor,gap+2*EPS),true,'Herramienta entre hileras');s=op(s,tool,true,'Separación de hileras');}}
   return s;
  }
  function build(p){const starts={},es=p.Elements;let s=null,x=0;const operations=[];
   if(!es?.length||es.length>128)throw Error('Perfil axial no válido');
   for(const e of es){const h=length(e),d=outer(e);if(!(h>0&&d>0))throw Error('Longitud o diámetro no positivo');starts[e.Id]={x,h,e};let a=e.Type==='crown'?crown(x,e,h):e.Section==='square'?r.makeBox([x,-d/2,-d/2],[x+h,d/2,d/2]):cyl(x,d/2,h);
    if(e.FlatEnabled){const remaining=num(e,'FlatRemaining');if(!(remaining>d/2&&remaining<d))throw Error('Planificado fuera de la sección');const tool=r.makeBox([x-EPS,-d,remaining-d/2],[x+h+EPS,d,d*1.5]).rotate(-num(e,'FlatAngle'),[0,0,0],[1,0,0]);a=op(a,tool,true,'Planificado');operations.push('Planificado');}
    s=s?op(s,a,false,e.Label||'Tramo'):a;x+=h;
   }const total=x,gross=r.measureVolume(s);
   for(const {x,h,e} of Object.values(starts)){const d=bore(p,e);if(d>0)s=op(s,cyl(x-(x===0?EPS:0),d/2,h+(x===0?EPS:0)+(Math.abs(x+h-total)<EPS?EPS:0)),true,'Agujero axial');}
   for(const c of p.Recesses||[]){const left=c.Side==='Izquierda',h=num(c,'Depth');s=op(s,frustum(left?-EPS:total+EPS,num(c,'EntranceDiameter')/2,num(c,'BottomDiameter')/2,h+EPS,left?[1,0,0]:[-1,0,0]),true,'Cajeado');operations.push('Cajeado');}
   for(const edge of p.Edges||[]){const sp=starts[edge.ElementId];if(!sp)throw Error('Borde sin elemento');const at=sp.x+(edge.Side==='Derecha'?sp.h:0);let radius=outer(sp.e)/2;if(edge.Target==='Interior'){radius=bore(p,sp.e)/2;for(const c of p.Recesses||[]){const dist=c.Side==='Izquierda'?at:total-at;if(dist>=-EPS&&dist<=c.Depth+EPS)radius=Math.max(radius,(c.EntranceDiameter+(c.BottomDiameter-c.EntranceDiameter)*dist/c.Depth)/2);}}
    let found=0;const filter=e=>{if(e.geomType!=='CIRCLE')return 0;const b=e.boundingBox,center=b.center;const rr=e.length/TAU;b.delete();if(Math.abs(center[0]-at)<1e-4&&Math.abs(rr-radius)<1e-4){found++;return edge.Size;}return 0;};
    let next;try{next=edge.Kind==='Radio'?s.fillet(filter):s.chamfer(filter);}catch(e){throw Error('No se pudo construir el '+edge.Kind+'. Reduce su tamaño.');}if(!found)throw Error('No existe el borde circular seleccionado');check(next,edge.Kind);s.delete();s=next;operations.push(edge.Kind);
   }
   for(const g of p.Grooves||[]){const sp=starts[g.ElementId],pos=sp.x+g.LocalAxial;let rad=g.Target==='Exterior'?outer(sp.e)/2:bore(p,sp.e)/2;for(const c of p.Recesses||[]){const dist=c.Side==='Izquierda'?pos:total-pos;if(g.Target==='Interior'&&dist>=0&&dist<=c.Depth)rad=Math.max(rad,(c.EntranceDiameter+(c.BottomDiameter-c.EntranceDiameter)*dist/c.Depth)/2);}
    const tool=g.Target==='Exterior'?op(cyl(pos,rad+1,g.Width),cyl(pos-EPS,rad-g.Depth,g.Width+2*EPS),true,'Herramienta ranura'):cyl(pos,rad+g.Depth,g.Width);s=op(s,tool,true,'Ranura de retención');operations.push('Ranura');}
   if(p.Keyway||p.ShaftInternalKeyway){for(const sp of Object.values(starts)){const rad=bore(p,sp.e)/2;if(!rad)continue;const w=num(p,'KeyWidth'),depth=num(p,'KeyDepth'),bottom=Math.sqrt(Math.max(0,rad*rad-w*w/4))-.01;s=op(s,r.makeBox([sp.x-(sp.x===0?EPS:0),-w/2,bottom],[sp.x+sp.h+(Math.abs(sp.x+sp.h-total)<EPS?EPS:0),w/2,rad+depth]),true,'Chavetero interior');}operations.push('Chavetero interior');}
   function inside(point){const v=r.makeVertex(point),solid=s.solids[0],c=new oc.BRepExtrema_DistShapeShape(solid.wrapped,v.wrapped);const state=c.IsDone()&&c.InnerSolution();c.delete();solid.delete();v.delete();return state;}
   for(const k of p.ShaftKeyways||[]){const sp=starts[k.ElementId],rad=outer(sp.e)/2,w=k.Width,dep=k.Depth,a=k.Angle*Math.PI/180;const closed=xx=>inside([xx,Math.sin(a)*(rad-dep/2),Math.cos(a)*(rad-dep/2)]);const cl=closed(sp.x+k.LocalAxial-.0001),cr=closed(sp.x+k.LocalAxial+k.Length+.0001);const l=sp.x+k.LocalAxial+(cl?w/2:0),rr=sp.x+k.LocalAxial+k.Length-(cr?w/2:0);if(rr<l-1e-5)throw Error('Chavetero demasiado corto');let tool=rr-l>1e-6?r.makeBox([l,-w/2,rad-dep],[rr,w/2,rad+EPS]):null;
    for(const [cap,at] of [[cl,l],[cr,rr]])if(cap){const end=r.makeCylinder(w/2,dep+EPS,[at,0,rad-dep],[0,0,1]);tool=tool?op(tool,end,false,'Extremo redondeado'):end;}if(!tool)throw Error('Chavetero sin longitud');tool=tool.rotate(-k.Angle,[0,0,0],[1,0,0]);s=op(s,tool,true,'Chavetero exterior');operations.push('Chavetero exterior');}
   function radius(e,a){let rad=outer(e)/2;if(e.Section==='square')return rad/Math.max(Math.abs(Math.sin(a)),Math.abs(Math.cos(a)));const dot=Math.cos(a-num(e,'FlatAngle')*Math.PI/180);return e.FlatEnabled&&dot>0?Math.min(rad,(e.FlatRemaining-rad)/dot):rad;}
   for(const sc of p.SetScrews||[]){const sp=starts[sc.ElementId],a=sc.Angle*Math.PI/180,rad=radius(sp.e,a),tr=parseFloat(sc.Thread.replace(/[MØ]/gi,''))/2;const dir=[0,-Math.sin(a),-Math.cos(a)];s=op(s,cyl(sp.x+sc.LocalAxial,tr,rad+2*EPS,Math.sin(a)*(rad+EPS),Math.cos(a)*(rad+EPS),dir),true,'Alojamiento prisionero');operations.push('Prisionero');}
   const blind=[];
   for(const hole of p.ExtraHoles||[]){const sp=starts[hole.ElementId],a=hole.Angle*Math.PI/180,tr=parseFloat(String(hole.Size).replace(/[MØ]/gi,'').replace(',','.'))/2,radial=hole.Direction==='Lateral (radial)',whole=hole.Kind==='Pasante'&&hole.ThroughWholePart;let pos,y,z,dir,depth;
    if(radial){const rad=radius(sp.e,a),travel=rad+radius(sp.e,a+Math.PI),lead=Math.max(outer(sp.e)/2*Math.SQRT2,rad)+tr-rad+EPS;pos=sp.x+hole.LocalAxial;y=Math.sin(a)*(rad+lead);z=Math.cos(a)*(rad+lead);dir=[0,-Math.sin(a),-Math.cos(a)];depth=(hole.Kind==='Pasante'?travel:hole.Depth)+lead;}
    else{const right=hole.Direction==='Cara derecha';pos=right?(whole?total:sp.x+sp.h)+EPS:(whole?0:sp.x)-EPS;y=Math.sin(a)*hole.Radius;z=Math.cos(a)*hole.Radius;dir=right?[-1,0,0]:[1,0,0];depth=(hole.Kind==='Pasante'?(whole?total:sp.h):hole.Depth)+EPS;}
    if(hole.Kind==='Ciego')blind.push({tip:[pos+dir[0]*(depth+.001),y+dir[1]*(depth+.001),z+dir[2]*(depth+.001)],dir,tr});
    s=op(s,cyl(pos,tr,depth+(hole.Kind==='Pasante'?EPS:0),y,z,dir),true,'Taladro/rosca');
    if(hole.Kind==='Avellanado'){const cone=frustum(0,tr*1.8,tr,Math.min(hole.Depth,tr*.8));const rotation=radial?(90-hole.Angle):0;let tool;if(radial){tool=cone.rotate(rotation,[0,0,0],[0,0,1]);throw Error('Avellanado lateral no soportado: selecciona una cara');}else{tool=cone;if(dir[0]<0)tool=tool.rotate(180,[0,0,0],[0,1,0]);tool=tool.translate(pos,y,z);}s=op(s,tool,true,'Avellanado');}
    operations.push(hole.Kind==='Rosca'?'Rosca interior (sin hélice)':'Taladro '+hole.Kind.toLowerCase());
   }
   for(const {tip,dir,tr} of blind){const tangent=Math.abs(dir[0])>.5?[0,0,1]:[1,0,0],cross=[dir[1]*tangent[2]-dir[2]*tangent[1],dir[2]*tangent[0]-dir[0]*tangent[2],dir[0]*tangent[1]-dir[1]*tangent[0]];for(const ring of [0,.5,.999])for(let i=0;i<(ring?24:1);i++){const a=TAU*i/24;if(!inside(tip.map((v,j)=>v+tr*ring*(Math.cos(a)*tangent[j]+Math.sin(a)*cross[j]))))throw Error('Taladro ciego sin fondo material: reduce profundidad o selecciona Pasante');}}
   check(s,'pieza final');const solids=s.solids;if(solids.length!==1)throw Error('El perfil genera sólidos desconectados');solids.forEach(a=>a.delete());return {shape:s,info:{valid:true,solidCount:1,grossVolume:gross,volume:r.measureVolume(s),operations,total,threads:Object.values(starts).filter(sp=>sp.e.ExternalThread).map(sp=>({start:sp.x,end:sp.x+sp.h,pitch:sp.e.ThreadPitch,radius:outer(sp.e)/2,left:!!sp.e.ThreadLeftHand}))}};
  }
  const cameras={left:[[-1,0,0],[0,-1,0]],right:[[1,0,0],[0,1,0]],side:[[0,-1,0],[1,0,0]],iso:[[1,-1,1],[1,1,0]]};
  function project(shape,name){const c=cameras[name],camera=new r.ProjectionCamera([0,0,0],c[0],c[1]),d=r.drawProjection(shape,camera);if(name==='left'||name==='right'){d.visible=d.visible.mirror([0,1],[0,0],'plane');d.hidden=d.hidden.mirror([0,1],[0,0],'plane');}const flat=x=>x.flat(Infinity).filter(v=>typeof v==='string');const out={visible:flat(d.visible.toSVGPaths()),hidden:flat(d.hidden.toSVGPaths()),box:d.visible.toSVGViewBox(0).split(/\s+/).map(Number)};camera.delete();return out;}
  function binary(array,Type){const bytes=new Uint8Array(new Type(array).buffer),chunks=[];for(let i=0;i<bytes.length;i+=16384)chunks.push(String.fromCharCode(...bytes.subarray(i,i+16384)));return btoa(chunks.join(''));}
  // Typed binary strings avoid millions of boxed JSON numbers in Android's small heap.
  function compactMesh(mesh){return {encoding:'base64-f32-u32-le',verticesB64:binary(mesh.vertices,Float32Array),normalsB64:binary(mesh.normals,Float32Array),trianglesB64:binary(mesh.triangles,Uint32Array)};}
  function run(p,mode='all',progress=()=>{}){progress('Construyendo sólido…');const {shape,info}=build(p),result={info};try{if(mode!=='mesh'){result.views={};for(const name of ['left','right','side','iso']){progress('Proyectando '+name+'…');if(name==='iso'&&info.threads.length){const rings=[];for(const t of info.threads){const count=Math.min(36,Math.floor((t.end-t.start)/t.pitch));for(let i=1;i<count;i++)rings.push(r.makeCircle(t.radius,[t.start+(t.end-t.start)*i/count,0,0],[1,0,0]));}const compound=r.makeCompound([shape.clone(),...rings]);result.views[name]=project(compound,name);compound.delete();}else result.views[name]=project(shape,name);}}if(mode!=='views'){progress('Preparando malla del sólido…');result.mesh=compactMesh(shape.mesh({tolerance:.10,angularTolerance:.22}));}return result;}finally{shape.delete();}}
  return {build,run,project,outer,bore};
 }
 root.CroquizadorCAD={create:createCAD};if(typeof module!=='undefined')module.exports=root.CroquizadorCAD;
})(typeof globalThis!=='undefined'?globalThis:this);
