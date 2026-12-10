package com.kolopenco.croquizador.core

import com.google.gson.JsonArray
import com.google.gson.JsonNull
import com.google.gson.JsonObject
import java.io.File
import java.math.BigInteger
import java.time.Instant
import java.util.Locale
import kotlin.math.*

// Conjunto de piñones: el mismo formato y las mismas cuentas que Windows (AssemblyModel, AssemblyChains y AssemblyMotion).
// Coordenadas en mm del croquis, con la Y hacia abajo. Las piezas son referencias al catálogo, nunca copias.

data class ChainStop(val nodeId:String,val crownId:String="",val side:String="")
data class AsmChain(val id:String=PartModel.id(),val name:String="C1",val color:Int=0,val stops:List<ChainStop> =emptyList())
data class AsmNode(val id:String=PartModel.id(),val kind:String="part",val partId:String="",val partCode:String="",val label:String="",val diameter:Double=60.0,val material:String="",
    val x:Double=0.0,val y:Double=0.0,val markDx:Double=-40.0,val markDy:Double=-40.0,val mark:Int=0,val flipped:Boolean=false) { val isPart get()=kind=="part" }
data class AsmPhoto(val path:String="",val x:Double=0.0,val y:Double=0.0,val width:Double=400.0,val baseWidth:Double=0.0,val opacity:Double=.5,val visible:Boolean=true,
    val cropX:Double=0.0,val cropY:Double=0.0,val cropW:Double=1.0,val cropH:Double=1.0) {
    /** Cambia el tamaño dejando quieto el punto (ax, ay). */
    fun scaled(ax:Double,ay:Double,factor:Double):AsmPhoto{val w=(width*factor).coerceIn(5.0,50000.0);val f=w/width;return copy(x=ax+(x-ax)*f,y=ay+(y-ay)*f,width=w)}
}
data class AsmDrive(val nodeId:String,val clockwise:Boolean=true)

data class Assembly(val documentId:String=PartModel.id(),val code:String="C-0001",val name:String="",val machine:String="",val notes:String="",val updatedUtc:String="",
    val nodes:List<AsmNode> =emptyList(),val chains:List<AsmChain> =emptyList(),val photo:AsmPhoto?=null,val drive:AsmDrive?=null) {
    val title get()=name.ifBlank{"Sin nombre"}
    fun node(id:String)=nodes.firstOrNull{it.id==id}
    fun with(node:AsmNode)=copy(nodes=nodes.map{if(it.id==node.id)node else it})
    fun renumbered():Assembly {val order=nodes.sortedBy{if(it.mark<=0)Int.MAX_VALUE else it.mark}.mapIndexed{i,n->n.id to i+1}.toMap();return copy(nodes=nodes.map{it.copy(mark=order.getValue(it.id))})}
    fun without(id:String):Assembly=copy(nodes=nodes.filter{it.id!=id},drive=drive?.takeIf{it.nodeId!=id},chains=chains.map{c->c.copy(stops=c.stops.filter{it.nodeId!=id})}.filter{it.stops.size>=2}).renumbered()

    fun toJson():JsonObject=PartModel.obj("SchemaVersion" to 1,"DocumentId" to documentId,"DocumentType" to "assembly","Code" to code,"Name" to name,"Machine" to machine,"Notes" to notes,"UpdatedUtc" to updatedUtc.ifBlank{"0001-01-01T00:00:00"}).also{o->
        o.add("Nodes",JsonArray().also{a->nodes.forEach{n->a.add(PartModel.obj("Id" to n.id,"Kind" to n.kind,"PartId" to n.partId,"PartCode" to n.partCode,"Label" to n.label,"Diameter" to n.diameter,"Material" to n.material,"X" to n.x,"Y" to n.y,"MarkDx" to n.markDx,"MarkDy" to n.markDy,"Mark" to n.mark).also{if(n.flipped)it.addProperty("Flipped",true)})}})
        o.add("Chains",JsonArray().also{a->chains.forEach{c->a.add(PartModel.obj("Id" to c.id,"Name" to c.name,"ColorIndex" to c.color).also{j->j.add("Stops",JsonArray().also{s->c.stops.forEach{s.add(PartModel.obj("NodeId" to it.nodeId,"CrownId" to it.crownId,"Side" to it.side))}})})}})
        o.add("Photo",photo?.let{p->PartModel.obj("Path" to p.path,"X" to p.x,"Y" to p.y,"Width" to p.width,"BaseWidth" to p.baseWidth,"Opacity" to p.opacity,"Visible" to p.visible,"CropX" to p.cropX,"CropY" to p.cropY,"CropW" to p.cropW,"CropH" to p.cropH)}?:JsonNull.INSTANCE)
        o.add("Drive",drive?.let{PartModel.obj("NodeId" to it.nodeId,"Clockwise" to it.clockwise)}?:JsonNull.INSTANCE)
    }
    /** Para saber si dos conjuntos son el mismo aunque se guardaran en momentos distintos. */
    fun content()=copy(updatedUtc="")

    companion object {
        private fun JsonObject.str(k:String)=get(k)?.takeIf{!it.isJsonNull}?.let{text(k)}?:""
        private fun JsonObject.arr(k:String)=get(k)?.takeIf{!it.isJsonNull}?.let{list(k).map{it.asJsonObject}}?:emptyList()
        private fun JsonObject.child(k:String)=get(k)?.takeIf{it.isJsonObject}?.asJsonObject
        fun fromJson(o:JsonObject):Assembly {
            require(o.number("SchemaVersion",1.0)<=1.0){"El conjunto pertenece a una versión posterior. Actualiza la aplicación."}
            val code=o.str("Code");require(code.matches(Regex("[Cc]-\\d{4,9}"))){"Código de conjunto no válido"}
            val nodes=o.arr("Nodes").map{n->AsmNode(n.str("Id"),n.str("Kind").ifBlank{"part"},n.str("PartId"),n.str("PartCode"),n.str("Label"),n.number("Diameter",60.0),n.str("Material"),n.number("X"),n.number("Y"),n.number("MarkDx",-40.0),n.number("MarkDy",-40.0),n.number("Mark").toInt(),n.flag("Flipped"))}
            require(nodes.size<=2000&&nodes.all{it.id.isNotBlank()&&it.kind in setOf("part","idler")&&abs(it.x)<=1e6&&abs(it.y)<=1e6&&it.diameter in 0.0..1e5}&&nodes.map{it.id}.distinct().size==nodes.size){"Conjunto $code no válido"}
            val photo=o.child("Photo")?.takeIf{it.str("Path").isNotBlank()}?.let{p->
                val cx=p.number("CropX").coerceIn(0.0,.97);val cy=p.number("CropY").coerceIn(0.0,.97)
                AsmPhoto(p.str("Path"),p.number("X"),p.number("Y"),p.number("Width",400.0).coerceIn(5.0,50000.0),p.number("BaseWidth"),p.number("Opacity",.5).coerceIn(.05,1.0),p.flag("Visible",true),cx,cy,p.number("CropW",1.0).coerceIn(.03,1-cx),p.number("CropH",1.0).coerceIn(.03,1-cy))}
            return Assembly(identity(o.text("DocumentId")),code,o.str("Name"),o.str("Machine"),o.str("Notes"),o.str("UpdatedUtc"),nodes,
                o.arr("Chains").map{c->AsmChain(c.str("Id"),c.str("Name"),c.number("ColorIndex").toInt().coerceAtLeast(0),c.arr("Stops").map{ChainStop(it.str("NodeId"),it.str("CrownId"),it.str("Side"))})},
                photo,o.child("Drive")?.let{AsmDrive(it.str("NodeId"),it.flag("Clockwise",true))})
        }
        fun nextCode(codes:Iterable<String>):String="C-%04d".format(Locale.ROOT,(codes.mapNotNull{if(it.startsWith("C-",true))it.drop(2).toIntOrNull()else null}.maxOrNull()?:0)+1)
    }
}

/** conjuntos.json, junto al catálogo y con la misma forma que en Windows. */
class AssemblyCatalog(folder:File) {
    private val primary=File(folder,"conjuntos.json");private val backup=File(folder,"conjuntos.json.bak");private val draftFile=File(folder,"conjunto-borrador.json")
    @Synchronized fun load():List<Assembly> {
        var failure:Exception?=null
        for(f in listOf(primary,backup))if(f.exists())try{
            val o=JsonIO.parse(f.readBytes()).asJsonObject;require(o.number("SchemaVersion",1.0)<=1.0){"Los conjuntos pertenecen a una versión posterior. Actualiza la aplicación."}
            return o.list("Assemblies").map{Assembly.fromJson(it.asJsonObject)}
        }catch(e:Exception){if(failure==null)failure=e}
        failure?.let{throw it};return emptyList()
    }
    var onChange:(()->Unit)?=null
    /** Cambio hecho por la sincronización: se guarda si [change] devuelve una lista, y no avisa. */
    @Synchronized fun sync(change:(List<Assembly>)->List<Assembly>?){change(load())?.let{write(it)}}
    @Synchronized fun save(items:List<Assembly>){write(items);onChange?.invoke()}
    private fun write(items:List<Assembly>) {
        val o=PartModel.obj("SchemaVersion" to 1,"Application" to "Croquizador de Ejes y Piñones","UpdatedUtc" to Instant.now().toString());o.add("Assemblies",JsonArray().also{a->items.forEach{a.add(it.toJson())}})
        if(primary.exists()&&runCatching{JsonIO.parse(primary.readBytes())}.isSuccess)LocalCatalog.atomic(backup,primary.readBytes());LocalCatalog.atomic(primary,JsonIO.bytes(o))
    }
    @Synchronized fun upsert(a:Assembly):Assembly {
        val all=load();val old=all.firstOrNull{it.documentId==a.documentId};require(old==null||old.updatedUtc==a.updatedUtc){"El conjunto cambió desde que lo abriste. Vuelve a abrirlo antes de guardar."}
        val taken=all.any{it.documentId!=a.documentId&&it.code.equals(a.code,true)};require(!taken||old==null){"Ya existe otro conjunto con el código ${a.code}."}
        // Nuevo, y su número llegó mientras tanto de otro dispositivo: toma el siguiente.
        val saved=a.copy(code=if(taken)Assembly.nextCode(all.map{it.code}) else a.code,updatedUtc=Instant.now().toString());save(all.filter{it.documentId!=a.documentId}+saved);return saved
    }
    @Synchronized fun delete(id:String)=save(load().filter{it.documentId!=id})
    @Synchronized fun nextCode()=Assembly.nextCode(load().map{it.code})
    /** Añade los conjuntos de un paquete. Nunca sustituye los de aquí: si no es idéntico, entra como copia con código nuevo. */
    @Synchronized fun merge(incoming:List<Assembly>,parts:Map<String,Pair<String,String>>):Int {
        if(incoming.isEmpty())return 0
        val items=load().toMutableList();var added=0
        for(raw in incoming){
            var a=raw.copy(nodes=raw.nodes.map{n->parts[n.partId.replace("-","").lowercase()]?.takeIf{n.isPart}?.let{n.copy(partId=it.first,partCode=it.second)}?:n})
            if(items.any{it.documentId==a.documentId&&it.content()==a.content()})continue
            if(items.any{it.documentId==a.documentId||it.code.equals(a.code,true)})a=a.copy(documentId=PartModel.id(),code=Assembly.nextCode(items.map{it.code}+incoming.map{it.code}))
            items.add(a.copy(updatedUtc=Instant.now().toString()));added++
        }
        if(added>0)save(items);return added
    }
    @Synchronized fun writeDraft(a:Assembly)=LocalCatalog.atomic(draftFile,JsonIO.bytes(a.toJson()))
    @Synchronized fun draft():Assembly?=if(!draftFile.exists())null else runCatching{Assembly.fromJson(JsonIO.parse(draftFile.readBytes()).asJsonObject)}.getOrNull()
    @Synchronized fun clearDraft(){draftFile.delete()}
}

data class P2(val x:Double,val y:Double){operator fun plus(o:P2)=P2(x+o.x,y+o.y);operator fun minus(o:P2)=P2(x-o.x,y-o.y);operator fun times(k:Double)=P2(x*k,y*k);val length get()=hypot(x,y)}
data class ChainArc(val center:P2,val radius:Double,val from:P2,val to:P2,val clockwise:Boolean,val sweep:Double)
/** nodes: ruedas de cada arco, en el mismo orden. */
data class ChainLayout(val lines:List<Pair<P2,P2>>,val arcs:List<ChainArc>,val stops:List<Pair<ChainStop,AsmNode>>,val length:Double,val pitch:Double,val standard:String){val links get()=if(pitch>0)(ceil(length/pitch/2)*2).toInt() else 0}

/** Un disco del piñón visto de frente. */
data class AsmLayer(val element:JsonObject,val diameter:Double,val crown:Boolean,val hidden:Boolean)
typealias PartResolver=(AsmNode)->JsonObject?

object AssemblyMath {
    const val SNAP=8.0
    fun crowns(p:JsonObject?)=p?.list("Elements")?.map{it.asJsonObject}?.filter{it.text("Type")=="crown"}?:emptyList()
    fun crown(p:JsonObject?,id:String)=crowns(p).let{c->c.firstOrNull{it.text("Id")==id}?:c.firstOrNull()}
    fun pitchDiameter(e:JsonObject)=when(e.text("Family")){"gear"->e.number("Module")*e.number("Teeth");"mesh"->e.number("MeshPitchDiameter").takeIf{it>0}?:chainPitch(e);else->chainPitch(e)}
    private fun chainPitch(e:JsonObject)=e.number("Pitch")/sin(PI/max(6.0,e.number("Teeth")))
    fun outer(p:JsonObject):Double=crowns(p).maxOfOrNull{PartModel.outer(it)}?:p.list("Elements").maxOfOrNull{it.asJsonObject.number("Diameter")}?:40.0
    fun radius(n:AsmNode,resolve:PartResolver):Double=if(!n.isPart)n.diameter/2 else resolve(n)?.let{outer(it)/2}?:50.0
    fun describe(p:JsonObject):String{val c=crowns(p);return if(c.isEmpty())(if(p.text("DocumentType")=="shaft")"Eje" else "Sin corona") else c.joinToString(" + "){when(it.text("Family")){"gear"->"M${PartModel.fmt(it.number("Module"))} Z${it.number("Teeth").toInt()}";"mesh"->"Banda";else->"${it.text("ChainCode")} Z${it.number("Teeth").toInt()}"}}}

    private fun crownName(c:JsonObject)=when(c.text("Family")){"gear"->"M${PartModel.fmt(c.number("Module"))} Z${c.number("Teeth").toInt()}";"mesh"->"Banda";else->"${c.text("ChainCode")} Z${c.number("Teeth").toInt()}"}
    /** Coronas tal como quedan montadas: sin dar la vuelta, delante está la cara izquierda de la ficha. */
    fun describe(p:JsonObject,flipped:Boolean):String{val c=crowns(p).let{if(flipped)it.reversed() else it};return if(c.size<2)describe(p)+(if(flipped)" · dado la vuelta" else "") else if(c.size==2)"Delante ${crownName(c[0])} · detrás ${crownName(c[1])}" else "De delante a atrás: "+c.joinToString(", "){crownName(it)}}
    fun crownPlace(index:Int,count:Int,flipped:Boolean):String{val i=if(flipped)count-1-index else index;return if(i==0)"Delante" else if(i==count-1)"Detrás" else "${i+1}.ª desde delante"}
    /** Lo que se ve de frente, de atrás hacia delante; las coronas tapadas van al final, marcadas. */
    fun layers(p:JsonObject,flipped:Boolean):List<AsmLayer>{
        val all=p.list("Elements").map{it.asJsonObject};val limit=outer(p);var front=0.0;val seen=mutableListOf<AsmLayer>();val hidden=mutableListOf<AsmLayer>()
        for(e in if(flipped)all.reversed() else all){val crown=e.text("Type")=="crown";val d=if(crown)PartModel.outer(e) else e.number("Diameter")
            if(d>front+1e-6&&d<=limit+1e-6){seen.add(AsmLayer(e,d,crown,false));front=d}else if(crown)hidden.add(AsmLayer(e,d,true,true))}
        return seen.reversed()+hidden
    }

    private fun wrapRadius(n:AsmNode,p:JsonObject?,crownId:String)=if(!n.isPart||p==null)n.diameter/2 else crown(p,crownId)?.let{pitchDiameter(it)/2}?:(outer(p)/2)

    /** Cadena cerrada por tangentes; cada rueda se abraza por dentro o por fuera según el giro del recorrido. */
    fun layout(chain:AsmChain,a:Assembly,resolve:PartResolver):ChainLayout? {
        val stops=chain.stops.mapNotNull{s->a.node(s.nodeId)?.let{s to it}};val k=stops.size;if(k<2)return null
        val c=stops.map{P2(it.second.x,it.second.y)};val parts=stops.map{if(it.second.isPart)resolve(it.second)else null};val r=stops.indices.map{wrapRadius(stops[it].second,parts[it],stops[it].first.crownId)}
        var area=0.0;for(i in 0 until k){val p=c[i];val q=c[(i+1)%k];area+=p.x*q.y-q.x*p.y};val cw=area>=0
        val side=IntArray(k){i->
            when(stops[i].first.side){"out"->1;"in"->-1;else->if(k<3)1 else{val p=c[(i+k-1)%k];val q=c[i];val s=c[(i+1)%k];val cross=(q.x-p.x)*(s.y-q.y)-(q.y-p.y)*(s.x-q.x);if(abs(cross)<1e-9||(cross>0)==cw)1 else -1}}}
        val lines=mutableListOf<Pair<P2,P2>>();val exit=Array(k){P2(0.0,0.0)};val entry=Array(k){P2(0.0,0.0)};var length=0.0
        for(i in 0 until k){
            val j=(i+1)%k;val d=c[j]-c[i];val l=d.length;if(l<1e-6)return null
            val ra=side[i]*r[i];val rb=side[j]*r[j];val th=atan2(d.y,d.x);val ph=acos(((ra-rb)/l).coerceIn(-1.0,1.0));val al=if(cw)th-ph else th+ph;val u=P2(cos(al),sin(al))
            exit[i]=c[i]+u*ra;entry[j]=c[j]+u*rb;lines.add(exit[i] to entry[j]);length+=(entry[j]-exit[i]).length
        }
        val arcs=(0 until k).map{i->val clockwise=cw==(side[i]>0);val ae=atan2(entry[i].y-c[i].y,entry[i].x-c[i].x);val ax=atan2(exit[i].y-c[i].y,exit[i].x-c[i].x);var sweep=(if(clockwise)ax-ae else ae-ax)%(2*PI);if(sweep<0)sweep+=2*PI;length+=r[i]*sweep;ChainArc(c[i],r[i],entry[i],exit[i],clockwise,sweep)}
        val crown=stops.indices.firstNotNullOfOrNull{crown(parts[it],stops[it].first.crownId)}?.takeIf{it.text("Family")=="chain"}
        return ChainLayout(lines,arcs,stops,length,crown?.number("Pitch")?:0.0,crown?.text("ChainCode")?:"")
    }

    private fun gears(p:JsonObject?)=crowns(p).filter{it.text("Family")=="gear"}.sortedByDescending{it.number("Teeth")}
    fun meshDistance(a:JsonObject?,b:JsonObject?):Double?{for(x in gears(a))for(y in gears(b))if(abs(x.number("Module")-y.number("Module"))<1e-6)return x.number("Module")*(x.number("Teeth")+y.number("Teeth"))/2;return null}

    /** Posición permitida más cercana: sin montarse y encajando los engranajes del mismo módulo. */
    fun place(moving:AsmNode,wanted:P2,a:Assembly,resolve:PartResolver):P2 {
        var p=wanted;val mine=if(moving.isPart)resolve(moving)else null
        repeat(4){var changed=false
            for(o in a.nodes){if(o.id==moving.id)continue;val oc=P2(o.x,o.y);var v=p-oc;val d=v.length;v=if(d<1e-6)P2(1.0,0.0)else v*(1/d)
                val mesh=meshDistance(mine,if(o.isPart)resolve(o)else null)
                if(mesh!=null){if(d<mesh+SNAP&&abs(d-mesh)>1e-6){p=oc+v*mesh;changed=true}}
                else{val min=radius(moving,resolve)+radius(o,resolve)+1;if(d<min-1e-6){p=oc+v*min;changed=true}}}
            if(!changed)return p}
        return p
    }
}

/** Vueltas por cada vuelta de la tracción. approx>0: tensor liso, calculado por su diámetro. */
data class NodeMotion(val num:BigInteger,val den:BigInteger,val clockwise:Boolean,val approx:Double=0.0){
    val exact get()=approx==0.0
    val value get()=if(exact)num.toBigDecimal().divide(den.toBigDecimal(),java.math.MathContext.DECIMAL64).toDouble() else approx
    val fraction get()=if(den==BigInteger.ONE)"$num" else "$num/$den"
    val decimal get()=(if(exact)"×" else "≈×")+"%.${if(value<.1)4 else 3}f".format(Locale.ROOT,value).trimEnd('0').trimEnd('.').replace('.',',')
    /** En la rueda: la fracción si es sencilla; si no, el decimal. */
    val label get()=if(exact&&den!=BigInteger.ONE&&den<BigInteger.valueOf(100))fraction else decimal
    val full get()=if(!exact||den==BigInteger.ONE||den>=BigInteger.valueOf(10000))decimal else "$fraction · $decimal"
}
data class Motion(val driveId:String,val nodes:Map<String,NodeMotion>,val forward:Map<String,Boolean>,val broken:Set<String>,val problem:String?)

object AssemblyMotion {
    private fun ratio(m:NodeMotion,mine:Int,theirs:Int,cw:Boolean):NodeMotion{val a=m.num*BigInteger.valueOf(mine.toLong());val b=m.den*BigInteger.valueOf(theirs.toLong());val g=a.gcd(b);return NodeMotion(a/g,b/g,cw)}
    private fun meshing(a:AsmNode,pa:JsonObject,b:AsmNode,pb:JsonObject):Pair<Int,Int>?{
        val d=hypot(a.x-b.x,a.y-b.y);for(x in AssemblyMath.crowns(pa))for(y in AssemblyMath.crowns(pb))if(x.text("Family")=="gear"&&y.text("Family")=="gear"&&abs(x.number("Module")-y.number("Module"))<1e-6&&abs(d-x.number("Module")*(x.number("Teeth")+y.number("Teeth"))/2)<=.05)return x.number("Teeth").toInt() to y.number("Teeth").toInt()
        return null
    }
    fun solve(a:Assembly,resolve:PartResolver):Motion? {
        val drive=a.drive?:return null;val start=a.node(drive.nodeId)?.takeIf{it.isPart&&resolve(it)!=null}?:return null
        val known=linkedMapOf(start.id to NodeMotion(BigInteger.ONE,BigInteger.ONE,drive.clockwise));val via=mutableMapOf<String,String>();val forward=mutableMapOf<String,Boolean>();val broken=mutableSetOf<String>();var problem:String?=null
        val chains=a.chains.mapNotNull{c->AssemblyMath.layout(c,a,resolve)?.let{c to it}};val queue=ArrayDeque(listOf(start))
        fun reach(n:AsmNode,m:NodeMotion,link:String){
            val old=known[n.id];if(old==null){known[n.id]=m;via[n.id]=link;if(m.exact)queue.add(n);return}
            if(!old.exact||!m.exact||old.num==m.num&&old.den==m.den&&old.clockwise==m.clockwise)return
            if(!broken.add(n.id)||problem!=null)return;val by=via[n.id]?:"ser la tracción"
            problem=if(old.num==m.num&&old.den==m.den)"La marca ${n.mark} tendría que girar hacia los dos lados a la vez: en un sentido por $by y en el contrario por $link. Así se bloquea."
                else "La marca ${n.mark} no puede ir a dos velocidades: ${old.full} por $by y ${m.full} por $link. Así se bloquea."
        }
        while(queue.isNotEmpty()){
            val n=queue.removeFirst();val m=known.getValue(n.id);val part=resolve(n)?:continue
            for((chain,l) in chains){
                val at=l.stops.indexOfFirst{it.second.id==n.id};if(at<0)continue
                val mine=AssemblyMath.crown(part,l.stops[at].first.crownId)?.takeIf{it.number("Teeth")>0}?:continue;val z=mine.number("Teeth").toInt()
                forward.putIfAbsent(chain.id,l.arcs[at].clockwise==m.clockwise)
                for(i in l.stops.indices){val o=l.stops[i].second;if(o.id==n.id)continue;val cw=if(l.arcs[i].clockwise==l.arcs[at].clockwise)m.clockwise else !m.clockwise
                    if(!o.isPart){val pitch=if(l.pitch>0)l.pitch else mine.number("Pitch");if(o.diameter>0&&pitch>0)reach(o,NodeMotion(BigInteger.ONE,BigInteger.ONE,cw,m.value*z*pitch/(PI*o.diameter)),chain.name)}
                    else AssemblyMath.crown(resolve(o),l.stops[i].first.crownId)?.takeIf{it.number("Teeth")>0}?.let{reach(o,ratio(m,z,it.number("Teeth").toInt(),cw),chain.name)}}
            }
            for(o in a.nodes){if(o.id==n.id||!o.isPart)continue;val op=resolve(o)?:continue;meshing(n,part,o,op)?.let{reach(o,ratio(m,it.first,it.second,!m.clockwise),"el engrane con la marca ${n.mark}")}}
        }
        return Motion(start.id,known,forward,broken,problem)
    }
}
