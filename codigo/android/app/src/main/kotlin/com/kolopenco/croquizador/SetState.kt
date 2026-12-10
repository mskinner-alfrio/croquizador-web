package com.kolopenco.croquizador

import android.net.Uri
import androidx.compose.runtime.*
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.asImageBitmap
import com.google.gson.JsonObject
import com.kolopenco.croquizador.core.*
import kotlin.math.*

/** Encuadre del lienzo: píxeles por mm y posición en pantalla del origen del croquis. */
data class SetView(val zoom:Float,val origin:Offset)
/** Cadena que se está trazando; id nulo si es nueva. */
data class ChainDraft(val id:String?,val stops:List<ChainStop>)

/** Conjuntos de piñones: lista, conjunto abierto, deshacer y borrador. */
class SetState(private val vm:AppState) {
    private val store get()=vm.repository.assemblies
    var items by mutableStateOf<List<Assembly>>(emptyList());private set
    var loadError by mutableStateOf<String?>(null);private set
    var doc by mutableStateOf<Assembly?>(null);private set
    private var baseline by mutableStateOf<Assembly?>(null)
    var restorable by mutableStateOf<Assembly?>(null);private set
    var selected by mutableStateOf<String?>(null)
    var chain by mutableStateOf<ChainDraft?>(null);private set
    var crownChoice by mutableStateOf<Pair<AsmNode,List<JsonObject>>?>(null)
    private var photoOpen by mutableStateOf(false)
    var photoMode get()=photoOpen;set(v){photoOpen=v;tool("")}
    /** Herramienta de la foto: "" (mover), "scale" (dos puntos) o "crop" (recortar). */
    var photoTool by mutableStateOf("");private set
    /** Los dos puntos de la escala, en fracciones del ancho de la foto entera: así la acompañan. */
    var scalePoints by mutableStateOf<List<P2>>(emptyList())
    fun tool(name:String){photoTool=name;scalePoints=emptyList()}
    var view by mutableStateOf<SetView?>(null)
    private val history=mutableStateListOf<Assembly>()
    private var undoKey:String?=null
    val canUndo get()=if(chain!=null)chain!!.stops.isNotEmpty() else history.isNotEmpty()
    val dirty get()=doc!=null&&doc!=baseline
    val node get()=selected?.let{id->doc?.node(id)}

    private val byId by derivedStateOf{vm.documents.associateBy{it.text("DocumentId").replace("-","").lowercase()}}
    val resolve:PartResolver={n->byId[n.partId.replace("-","").lowercase()]?:if(n.partId.isBlank())vm.documents.firstOrNull{it.text("Code").equals(n.partCode,true)} else null}
    val motion by derivedStateOf{doc?.let{AssemblyMotion.solve(it,resolve)}}
    val layouts by derivedStateOf{doc?.let{d->d.chains.mapNotNull{c->AssemblyMath.layout(c,d,resolve)?.let{c to it}}}?:emptyList()}

    fun read():List<Assembly> =try{val all=store.load();loadError=null;all}catch(e:Exception){loadError=e.message?:"No se pudieron leer los conjuntos";emptyList()}
    fun show(list:List<Assembly>){items=list.sortedBy{it.code}}
    fun offer(draft:Assembly?){restorable=draft}
    fun usedIn(partId:String)=items.filter{a->a.nodes.any{it.isPart&&it.partId.replace("-","").equals(partId.replace("-",""),true)}}

    fun create()=vm.runIO({store.nextCode()}){code->openInternal(Assembly(code=code),true)}
    fun open(a:Assembly)=openInternal(a,false)
    private fun openInternal(a:Assembly,isNew:Boolean){doc=a;baseline=if(isNew)null else a;selected=null;chain=null;photoMode=false;view=null;history.clear();undoKey=null;vm.page="set";if(isNew)queueDraft()}
    fun close(){doc=null;baseline=null;selected=null;chain=null;photoMode=false;history.clear()}
    fun answerRestore(yes:Boolean){val d=restorable;restorable=null;if(yes&&d!=null){openInternal(d,true);baseline=items.firstOrNull{it.documentId==d.documentId}}else vm.runIO({store.clearDraft()})}
    fun duplicate(a:Assembly)=vm.runIO({val c=store.upsert(a.copy(documentId=PartModel.id(),code=store.nextCode(),name=if(a.name.isBlank())"" else "${a.name} (copia)",updatedUtc=""));c to store.load()}){(c,all)->show(all);vm.notice="Conjunto duplicado" to "Nuevo código ${c.code}"}
    fun delete(a:Assembly)=vm.runIO({store.delete(a.documentId);store.load()}){show(it)}

    private fun queueDraft(){val d=doc?:return;if(dirty)vm.draft{store.writeDraft(d)}}
    fun writeNow(){val d=doc?:return;if(dirty)store.writeDraft(d)}
    /** El trabajo de disco de guardar; lo llama AppState cuando ya no hay ningún borrador en marcha. */
    fun persist():Pair<Assembly,List<Assembly>>{val saved=store.upsert(doc!!);store.clearDraft();return saved to store.load()}
    fun saved(a:Assembly,all:List<Assembly>){doc=a;baseline=a;show(all)}
    fun clearDraft()=store.clearDraft()

    /** Varios cambios seguidos con la misma clave (escribir, arrastrar) se deshacen de una vez. */
    fun edit(key:String?=null,change:(Assembly)->Assembly){
        val d=doc?:return;if(vm.busy)return;val n=change(d);if(n==d)return
        if(key==null||key!=undoKey){history.add(d);if(history.size>60)history.removeAt(0)};undoKey=key;doc=n;queueDraft()
    }
    fun endGesture(){undoKey=null}
    fun undo(){
        chain?.let{c->chain=c.copy(stops=c.stops.dropLast(1));return}
        if(history.isEmpty()||vm.busy)return;doc=history.removeAt(history.lastIndex);undoKey=null;if(node==null)selected=null;if(doc?.photo==null)photoMode=false
        if(dirty)queueDraft() else vm.draft{store.clearDraft()}
    }

    private fun r2(v:Double)=round(v*100)/100
    private fun settle(n:AsmNode,at:P2,a:Assembly):AsmNode{val p=AssemblyMath.place(n,at,a,resolve);return n.copy(x=r2(p.x),y=r2(p.y))}
    /** A la derecha de lo que ya hay en ese punto, para no montarlo encima. */
    private fun free(a:Assembly,center:P2,r:Double):P2{var p=center;repeat(40){val hit=a.nodes.firstOrNull{hypot(it.x-p.x,it.y-p.y)<AssemblyMath.radius(it,resolve)+r+20}?:return p;p=P2(hit.x+AssemblyMath.radius(hit,resolve)+r+60,p.y)};return p}
    fun addPart(p:JsonObject,center:P2)=edit{a->val r=AssemblyMath.outer(p)/2
        val n=settle(AsmNode(partId=p.text("DocumentId"),partCode=p.text("Code"),markDx=-(r+25),markDy=-(r+15),mark=a.nodes.size+1),free(a,center,r),a);selected=n.id;photoMode=false;a.copy(nodes=a.nodes+n)}
    fun addIdler(center:P2)=edit{a->val n=settle(AsmNode(kind="idler",label="Tensor",diameter=60.0,markDx=-55.0,markDy=-45.0,mark=a.nodes.size+1),free(a,center,30.0),a);selected=n.id;photoMode=false;a.copy(nodes=a.nodes+n)}
    fun move(id:String,to:P2)=edit("mover $id"){a->a.node(id)?.let{a.with(settle(it,to,a))}?:a}
    fun moveMark(id:String,dx:Double,dy:Double)=edit("marca $id"){a->a.node(id)?.let{a.with(it.copy(markDx=r2(dx),markDy=r2(dy)))}?:a}
    /** Monta la pieza al revés solo en este conjunto; la ficha del catálogo no cambia. */
    fun turnOver(id:String)=edit{a->a.node(id)?.let{a.with(it.copy(flipped=!it.flipped))}?:a}
    fun remove(id:String){edit{it.without(id)};selected=null}
    fun drive(id:String)=edit{it.copy(drive=if(it.drive?.nodeId==id)null else AsmDrive(id,it.drive?.clockwise?:true))}
    fun flip()=edit{it.copy(drive=it.drive?.let{d->d.copy(clockwise=!d.clockwise)})}
    fun side(chainId:String,nodeId:String,side:String)=edit{a->a.copy(chains=a.chains.map{c->if(c.id!=chainId)c else c.copy(stops=c.stops.map{if(it.nodeId==nodeId)it.copy(side=side)else it})})}

    // --- Cadenas: se tocan las ruedas en orden y se termina con el botón o tocando otra vez la primera ---
    fun startChain(c:AsmChain?=null){selected=null;photoMode=false;chain=ChainDraft(c?.id,c?.stops?:emptyList())}
    fun cancelChain(){chain=null}
    fun removeChain(id:String)=edit{it.copy(chains=it.chains.filter{c->c.id!=id})}
    fun tapChain(id:String){
        val c=chain?:return;val a=doc?:return;val n=a.node(id)?:return
        if(c.stops.size>=2&&c.stops.first().nodeId==id){finishChain();return}
        if(c.stops.any{it.nodeId==id}){chain=c.copy(stops=c.stops.filter{it.nodeId!=id});return}
        if(!n.isPart){addStop(id,"");return}
        val part=resolve(n)?:run{vm.notice="Falta la pieza" to "${n.partCode} no está en el catálogo de este móvil.";return}
        val all=AssemblyMath.crowns(part).filter{it.text("Family")=="chain"};if(all.isEmpty()){vm.notice="Sin corona de cadena" to "${part.text("Code")} no tiene ninguna corona de cadena.";return}
        val standard=c.stops.firstNotNullOfOrNull{s->a.node(s.nodeId)?.let(resolve)?.let{p->AssemblyMath.crowns(p).firstOrNull{it.text("Id")==s.crownId}?.text("ChainCode")}}
        val same=if(standard==null)all else all.filter{it.text("ChainCode")==standard}
        when(same.size){0->vm.notice="Cadena distinta" to "La cadena es $standard y ${part.text("Code")} lleva ${all.joinToString(", "){it.text("ChainCode")}}.";1->addStop(id,same[0].text("Id"));else->crownChoice=n to same}
    }
    fun addStop(id:String,crown:String){crownChoice=null;chain=chain?.let{it.copy(stops=it.stops+ChainStop(id,crown))}}
    fun finishChain(){
        val c=chain?:return;if(c.stops.size<2){vm.notice="Faltan ruedas" to "Una cadena necesita al menos dos paradas.";return}
        val draft=AsmChain(stops=c.stops);if(AssemblyMath.layout(draft,doc!!,resolve)==null){vm.notice="Cadena imposible" to "Separa las ruedas y vuelve a intentarlo.";return}
        edit{a->if(c.id!=null)a.copy(chains=a.chains.map{if(it.id==c.id)it.copy(stops=c.stops)else it})
            else{val k=(a.chains.mapNotNull{it.name.drop(1).toIntOrNull()}.maxOrNull()?:0)+1;a.copy(chains=a.chains+draft.copy(name="C$k",color=k-1))}};chain=null
    }

    // --- Ficha y PDF ---
    var pdfRequest:Triple<Assembly,Boolean,Boolean>?=null
    fun openPart(p:JsonObject)=vm.requestPage("part:${p.text("DocumentId")}")
    fun exportPdf(uri:Uri){
        val (a,withPhoto,withMotion)=pdfRequest?:return;pdfRequest=null
        vm.runIO({
            val image=if(withPhoto)a.photo?.let{loadUpright(java.io.File(vm.repository.photoFolder,it.path.substring(6)),2200).asImageBitmap()} else null;val app=vm.getApplication<android.app.Application>()
            val f=java.io.File(app.cacheDir,"conjunto-${PartModel.id()}.pdf");try{SetPdf.generate(a,resolve,image,withMotion,f);app.contentResolver.openOutputStream(uri,"wt").use{out->requireNotNull(out);f.inputStream().use{it.copyTo(out)}}}finally{f.delete()}
        }){vm.notice="PDF generado" to "Hoja A4 del conjunto a escala, con la lista de piezas y cadenas. Generar el PDF no guarda los cambios del conjunto."}
    }

    // --- Foto de fondo ---
    fun photo(uri:Uri,center:P2,visibleWidth:Double)=vm.runIO({vm.storePhoto(uri)}){(ref,aspect)->val w=r2(visibleWidth.coerceIn(5.0,50000.0))
        edit{it.copy(photo=AsmPhoto(ref,r2(center.x-w/2),r2(center.y-w*aspect/2),w,w))};selected=null;photoMode=true}
    fun photo(key:String,change:(AsmPhoto)->AsmPhoto)=edit(key){it.copy(photo=it.photo?.let(change))}
    /** Medida actual entre los dos puntos, en mm. */
    fun scaleLength():Double?{val w=doc?.photo?.width?:return null;val p=scalePoints;return if(p.size<2)null else hypot(p[1].x-p[0].x,p[1].y-p[0].y)*w}
    /** Ajusta la foto para que entre los dos puntos haya [mm]; el primero no se mueve. */
    fun applyScale(mm:Double){val now=scaleLength()?:return;if(now<=0||mm<=0)return;val p=scalePoints[0];photo("escala"){it.scaled(it.x+p.x*it.width,it.y+p.y*it.width,mm/now)};endGesture();tool("")}
    /** Lleva una esquina del recorte (0 sup. izq., 1 sup. der., 2 inf. izq., 3 inf. der.) a un punto del plano. */
    fun cropTo(corner:Int,at:P2,aspect:Double)=photo("recorte"){q->
        val fx=(at.x-q.x)/q.width;val fy=(at.y-q.y)/(q.width*aspect);val least=.05;var l=q.cropX;var t=q.cropY;var r=l+q.cropW;var b=t+q.cropH
        if(corner%2==0)l=fx.coerceIn(0.0,r-least) else r=fx.coerceIn(l+least,1.0);if(corner<2)t=fy.coerceIn(0.0,b-least) else b=fy.coerceIn(t+least,1.0)
        q.copy(cropX=l,cropY=t,cropW=r-l,cropH=b-t)}
    fun removePhoto(){edit{it.copy(photo=null)};photoMode=false}
}
