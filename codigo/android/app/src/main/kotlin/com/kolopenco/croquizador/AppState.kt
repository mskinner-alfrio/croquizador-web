package com.kolopenco.croquizador

import android.app.Application
import android.graphics.BitmapFactory
import android.net.Uri
import androidx.compose.runtime.*
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.google.gson.JsonObject
import com.google.gson.JsonArray
import com.kolopenco.croquizador.core.*
import kotlinx.coroutines.*
import java.io.File
import java.io.ByteArrayOutputStream

class AppState(app:Application):AndroidViewModel(app) {
    private companion object { var shared:LocalCatalog?=null }
    // Una sola para todo el proceso: una sincronización puede seguir en marcha al volver a abrir la pantalla.
    val repository=synchronized(Companion){shared?:LocalCatalog(File(app.filesDir,"Croquizador")).also{shared=it}}
    val drive=DriveLink(this)
    var page by mutableStateOf("home");internal set
    val sets=SetState(this)
    /** Conjunto al que se vuelve al cerrar la ficha, si se abrió desde él. */
    var returnSet by mutableStateOf<String?>(null);private set
    var document by mutableStateOf<JsonObject?>(null);private set
    var documents by mutableStateOf<List<JsonObject>>(emptyList());private set
    var selectedId by mutableStateOf("")
    var editorTab by mutableIntStateOf(0)
    var sheetOpen by mutableStateOf(false)
    var propTab by mutableIntStateOf(0)
    fun select(id:String){selectedId=id;sheetOpen=true;editorTab=0}
    var face by mutableStateOf("left")
    var busy by mutableStateOf(false);private set
    var notice by mutableStateOf<Pair<String,String>?>(null)
    var leaveTarget by mutableStateOf<String?>(null)
    var exitRequested by mutableStateOf(false);private set
    var restoreAvailable by mutableStateOf(false)
    var inputs by mutableStateOf<Map<String,String>>(emptyMap());private set
    var invalidInputs by mutableStateOf<Set<String>>(emptySet());private set
    var loadError by mutableStateOf<String?>(null);private set
    var cadResult by mutableStateOf<JsonObject?>(null)
    var cadError by mutableStateOf<String?>(null)
    var cadProgress by mutableStateOf("")
    var cadKey by mutableStateOf("")
    var cadRequestedKey by mutableStateOf("")
    var pdfSnapshot:Pair<JsonObject,JsonObject>?=null
    var cadMesh by mutableStateOf<JsonObject?>(null)
    var meshKey by mutableStateOf("")
    var cadRunning by mutableStateOf(false)
    /** Clave de la geometría válida actual; vacía si la pieza no es válida. Se calcula una vez por cambio. */
    val geometryKey by derivedStateOf { val d=document;try{if(d!=null&&validation==null)PartWireCodec.encode(d)else ""}catch(e:Exception){""} }
    val cadReady get()=geometryKey.isNotEmpty()&&cadResult!=null&&cadError==null&&cadKey==geometryKey
    val can3D get()=geometryKey.isNotEmpty()&&cadError==null
    val solidReady get()=cadMesh!=null&&cadError==null&&geometryKey.isNotEmpty()&&meshKey==geometryKey
    fun cadMessage(msg:JsonObject){
        if(cadRequestedKey.isEmpty()||msg.text("key")!=cadRequestedKey)return;val key=cadRequestedKey.substringBeforeLast('|')
        if(msg.has("progress"))cadProgress=msg.text("progress")
        if(msg.has("result")){val r=msg.getAsJsonObject("result");cadRunning=false;cadError=null;cadProgress="";if(r.has("mesh")){cadMesh=r;meshKey=key};if(r.has("views")){cadResult=r;cadKey=key}}
        if(msg.has("error")){cadRunning=false;cadError=msg.text("error");cadProgress=""}
    }
    private var baseline=""
    private var draftJob:Job?=null
    private var recoveredDraft:JsonObject?=null
    val dirty get()=sets.dirty || document!=null && (JsonIO.gson.toJson(document)!=baseline || invalidInputs.isNotEmpty())
    val readOnly get()=document?.let { PartModel.unsupported(it)!=null } ?: false
    val validation by derivedStateOf { if(invalidInputs.isNotEmpty()) "Corrige los campos marcados antes de guardar" else document?.let { PartModel.validate(it) } }

    init { runIO({
        val catalog=try{repository.snapshot()}catch(e:Exception){loadError=e.message ?: "No se pudo cargar el catálogo";throw e}
        val draft=try{repository.draft()}catch(e:Exception){notice="Borrador no recuperable" to "El borrador está dañado; las piezas guardadas del catálogo siguen disponibles.";null}
        Triple(catalog,draft,repository.assemblies.draft() to sets.read())
    }) { (catalog,draft,saved)->
        sets.show(saved.second);sets.offer(saved.first);sets.loadError?.let { notice="Conjuntos no disponibles" to it }
        documents=catalog.list("Documents").map { it.asJsonObject.deepCopy() };recoveredDraft=draft;restoreAvailable=draft!=null
        repository.onChange=drive::changed;drive.sync()
        if(repository.recovered)notice="Catálogo recuperado" to "Se ha usado la copia de seguridad válida. Tus piezas y reservas están disponibles."
    } }
    internal fun <T> runIO(work:()->T,done:(T)->Unit={}) {
        if(busy)return
        viewModelScope.launch { busy=true;try { val result=withContext(Dispatchers.IO){work()};busy=false;done(result) }catch(e:Exception){if(e is CancellationException)throw e;notice="No se pudo completar" to (e.message ?: "Error de archivo")}finally{busy=false} }
    }
    /** Guarda o borra un borrador con un pequeño retraso; el siguiente cambio sustituye al anterior. */
    internal fun draft(work:()->Unit) { draftJob?.cancel();draftJob=viewModelScope.launch { delay(350);try { withContext(Dispatchers.IO){work()} }catch(e:Exception){if(e is CancellationException)throw e;notice="No se pudo proteger el borrador" to (e.message ?: "Error de archivo")} } }
    fun saveSet(show:Boolean=true,after:()->Unit={}) {
        if(sets.doc==null)return
        viewModelScope.launch { if(busy)return@launch;busy=true
            try { draftJob?.cancelAndJoin();val (a,all)=withContext(Dispatchers.IO){sets.persist()};sets.saved(a,all);if(show)notice="Conjunto guardado" to "${a.code} está guardado en este móvil.";after() }
            catch(e:Exception){if(e is CancellationException)throw e;notice="No se pudo guardar" to (e.message ?: "Error de archivo")}finally{busy=false}
        }
    }
    /** Lo que está abierto o tiene un borrador pendiente: la sincronización no lo cambia. */
    internal fun openIds():Set<String> =listOfNotNull(document?.text("DocumentId"),sets.doc?.documentId,sets.restorable?.documentId,if(restoreAvailable)recoveredDraft?.getAsJsonObject("Document")?.text("DocumentId") else null).map{it.replace("-","").lowercase()}.toSet()
    /** Ha llegado algo de Drive: se refrescan las listas. Si justo se abrió una versión anterior y no se ha tocado, se pone la nueva. */
    internal fun synced() { viewModelScope.launch { try {
        val (docs,all)=withContext(Dispatchers.IO){repository.snapshot().list("Documents").map{it.asJsonObject.deepCopy()} to repository.assemblies.load()};documents=docs;sets.show(all)
        val open=document;if(open!=null&&!dirty)docs.firstOrNull{it.text("DocumentId")==open.text("DocumentId")}?.let{if(it!=open){val back=returnSet;openInternal(it,false);returnSet=back}}
        val set=sets.doc;if(set!=null&&!sets.dirty)all.firstOrNull{it.documentId==set.documentId}?.let{if(it!=set)sets.open(it)}
    }catch(e:Exception){if(e is CancellationException)throw e;notice="No se pudo actualizar el catálogo" to (e.message ?: "Error de archivo")} } }
    private fun refresh() { documents=repository.snapshot().list("Documents").map { it.asJsonObject.deepCopy() } }
    fun requestPage(target:String) { if(busy)return;if(dirty)leaveTarget=target else navigate(target) }
    private fun navigate(target:String) {
        if(target=="exit"){exitRequested=true;return}
        // De un conjunto a la ficha de una de sus piezas, y vuelta.
        if(target.startsWith("part:")){val p=documents.firstOrNull { it.text("DocumentId")==target.substring(5) }?:return;val back=sets.doc?.documentId?.takeIf { id->sets.items.any { it.documentId==id } };sets.close();openInternal(p,false);returnSet=back;return}
        if(target.startsWith("set:")){document=null;inputs=emptyMap();invalidInputs=emptySet();baseline="";returnSet=null;sets.items.firstOrNull { it.documentId==target.substring(4) }?.let { sets.open(it) } ?: run { page="sets" };return}
        returnSet=null
        page=target;if(target!="set")sets.close();if(target!="editor"){document=null;inputs=emptyMap();invalidInputs=emptySet();baseline=""}
        drive.editorClosed()
    }
    fun answerLeave(save:Boolean) {
        val target=leaveTarget ?: return
        if(save&&page=="set")saveSet(false){leaveTarget=null;navigate(target)} else if(save)save(false){leaveTarget=null;navigate(target)} else {
            viewModelScope.launch { if(busy)return@launch;busy=true
                try { draftJob?.cancelAndJoin();withContext(Dispatchers.IO){if(page=="set")sets.clearDraft() else repository.clearDraft()};leaveTarget=null;navigate(target) }
                catch(e:Exception){if(e is CancellationException)throw e;notice="No se pudo descartar" to (e.message ?: "Error de archivo")}
                finally{busy=false}
            }
        }
    }
    fun create(type:String) {
        if(loadError!=null){notice="Revisa los datos" to loadError!!;return}
        runIO({ repository.reserve(type) }) { code->openInternal(PartModel.create(type,code),true);queueDraft() }
    }
    fun open(doc:JsonObject) { if(!busy)openInternal(doc,false) }
    private fun openInternal(doc:JsonObject,isNew:Boolean) { document=doc.deepCopy();baseline=if(isNew)"" else JsonIO.gson.toJson(doc);inputs=emptyMap();invalidInputs=emptySet();selectedId=doc.list("Elements")[0].asJsonObject.text("Id");page="editor";editorTab=0;sheetOpen=false }
    fun save(show:Boolean=true,after:()->Unit={}) {
        if(readOnly){notice="Pieza protegida" to (PartModel.unsupported(document!!) ?: "Solo lectura");return}
        validation?.let { notice="Revisa la pieza" to it;return };cadError?.let {notice="Revisa el sólido CAD" to it;return};val snap=document?.deepCopy() ?: return
        viewModelScope.launch {
            if(busy)return@launch;busy=true
            try {
                draftJob?.cancelAndJoin();val result=withContext(Dispatchers.IO){val saved=repository.save(snap);repository.clearDraft();Pair(saved,repository.snapshot())}
                document=result.first;baseline=JsonIO.gson.toJson(result.first);inputs=emptyMap();invalidInputs=emptySet();documents=result.second.list("Documents").map { it.asJsonObject.deepCopy() }
                if(show)notice="Pieza guardada" to "${result.first.text("Code")} está guardada completa en el catálogo local.";after()
            }catch(e:Exception){if(e is CancellationException)throw e;notice="No se pudo guardar" to (e.message ?: "Error de archivo")}finally{busy=false}
        }
    }
    private fun queueDraft() {
        draftJob?.cancel();if(!dirty || readOnly)return
        val snap=document!!.deepCopy();val raw=inputs.toMap()
        draftJob=viewModelScope.launch { delay(350);try { withContext(Dispatchers.IO){repository.writeDraft(snap,raw)} }catch(e:Exception){if(e is CancellationException)throw e;notice="No se pudo proteger el borrador" to (e.message ?: "Error de archivo")} }
    }
    fun restoreDraft(restore:Boolean) {
        restoreAvailable=false
        if(restore){val draft=recoveredDraft ?: return;val doc=draft.getAsJsonObject("Document");openInternal(doc,true);baseline=documents.firstOrNull { it.text("DocumentId")==doc.text("DocumentId") }?.let { JsonIO.gson.toJson(it) } ?: ""
            inputs=draft.getAsJsonObject("Inputs")?.entrySet()?.associate { it.key to it.value.asString } ?: emptyMap()
            invalidInputs=inputs.filter { (key,value)->!numberValid(key.substringAfterLast(':'),value) }.keys;queueDraft()
        }else runIO({repository.clearDraft()})
    }
    fun flushDraft() { if(sets.dirty&&!busy){val old=draftJob;old?.cancel();draftJob=viewModelScope.launch { old?.join();runCatching { withContext(Dispatchers.IO){sets.writeNow()} } };return};if(dirty && !readOnly&&!busy){val old=draftJob;old?.cancel();val snap=document!!.deepCopy();val raw=inputs.toMap();draftJob=viewModelScope.launch { try { old?.join();withContext(Dispatchers.IO){repository.writeDraft(snap,raw)} }catch(e:Exception){if(e is CancellationException)throw e;notice="No se pudo proteger el borrador" to (e.message ?: "Error de archivo")} }} }
    fun change(block:(JsonObject)->Unit) { if(readOnly||busy)return;val p=document?.deepCopy() ?: return;block(p);document=p;queueDraft() }
    fun text(field:String,value:String) { change { it.addProperty(field,value) } }
    fun discardInputFields(prefix:String?,fields:Set<String>) {
        fun drop(key:String)=key.substringAfterLast(':') in fields&&(prefix==null||key.startsWith("$prefix:"))
        inputs=inputs.filterKeys{!drop(it)};invalidInputs=invalidInputs.filterNot{drop(it)}.toSet()
    }
    fun numberValid(field:String,value:String):Boolean {
        val n=value.replace(',','.').toDoubleOrNull() ?: return false
        if(!n.isFinite() || kotlin.math.abs(n)>100000)return false
        if(field=="Teeth")return n in 6.0..120.0 && n%1==0.0
        return if(field in setOf("Bore","AxialBoreDiameter","LocalAxial","Angle","FlatAngle","Radius","OuterDiameter","ThreadLength"))n>=0 else n>0
    }
    fun numeric(prefix:String,field:String,value:String) {
        if(readOnly||busy)return;val key="$prefix:$field";inputs=inputs+(key to value)
        if(!numberValid(field,value)){invalidInputs=invalidInputs+key;queueDraft();return}
        invalidInputs=invalidInputs-key
        change { p->val obj=target(p,prefix);val number=value.replace(',','.').toDouble();if(field=="Teeth")obj.addProperty(field,number.toInt())else obj.addProperty(field,number);if(field=="ThreadPitch")obj.addProperty("ThreadKind","Paso especial") }
    }
    fun target(p:JsonObject,prefix:String):JsonObject=when{
        prefix=="part"->p
        prefix.startsWith("mach:")->prefix.split(':').let{p.list(it[1])[it[2].toInt()].asJsonObject}
        else->p.list(if(prefix.startsWith("key-"))"ShaftKeyways"else"Elements").first{it.asJsonObject.text(if(prefix.startsWith("key-"))"ElementId"else"Id")==prefix.removePrefix("key-")}.asJsonObject
    }
    fun field(prefix:String,key:String,value:Any){change{p->val o=target(p,prefix);o.add(key,JsonIO.gson.toJsonTree(value));discardInputFields(prefix,setOf(key));if(key=="Size"&&o.text("Kind")=="Rosca"&&o.text("ThreadKind")!="Paso especial"){val pitch=MetricThreads.pitch(MetricThreads.nominal(value.toString()),o.text("ThreadKind"));if(pitch!=null)o.addProperty("ThreadPitch",pitch)else o.addProperty("ThreadKind","Paso especial");discardInputFields(prefix,setOf("ThreadPitch"))}}}
    fun addMachining(list:String){change{p->
        val eligible=p.list("Elements").map{it.asJsonObject}.filter{if(list in setOf("SetScrews","ShaftKeyways"))it.text("Type")=="body"&&(list!="ShaftKeyways"||it.text("Section")=="round")else true}
        if(eligible.isEmpty()){notice="Selecciona un cuerpo" to "Añade un tramo compatible antes de crear este mecanizado.";return@change}
        val e=eligible.firstOrNull{it.text("Id")==selectedId}?:eligible.first();val len=PartModel.length(e);val inner=Machining.inner(p,Machining.start(p,e.text("Id"))+.001)
        val o=when(list){
            "SetScrews"->PartModel.obj("ElementId" to e.text("Id"),"Thread" to "M6","Angle" to 0,"LocalAxial" to len/2)
            "ExtraHoles"->PartModel.obj("ElementId" to e.text("Id"),"Kind" to "Pasante","Size" to "8","Direction" to "Cara izquierda","Depth" to minOf(5.0,len),"LocalAxial" to len/2,"Angle" to 0,"Radius" to if(inner>0)(inner+Machining.root(e))/2 else 0,"Side" to "Ambos","ThroughWholePart" to false,"ThreadPitch" to 1.25,"ThreadKind" to "Paso normal","ThreadLeftHand" to false,"ThreadLength" to minOf(5.0,len))
            "Recesses"->PartModel.obj("Side" to "Izquierda","EntranceDiameter" to maxOf(inner*2+2,PartModel.outer(p.list("Elements")[0].asJsonObject)*.7),"BottomDiameter" to maxOf(inner*2+2,PartModel.outer(p.list("Elements")[0].asJsonObject)*.7),"Depth" to minOf(5.0,PartModel.total(p)/4))
            "ShaftKeyways"->PartModel.obj("ElementId" to e.text("Id"),"Width" to minOf(6.0,len/4),"Depth" to minOf(3.0,(Machining.root(e)-inner)/3),"Length" to minOf(20.0,len*.75),"LocalAxial" to len*.1,"Angle" to 0)
            "Edges"->PartModel.obj("ElementId" to e.text("Id"),"Side" to "Izquierda","Target" to if(e.text("Type")=="crown")"Interior"else"Exterior","Kind" to "Chaflán","Size" to 1)
            else->PartModel.obj("ElementId" to e.text("Id"),"Target" to if(e.text("Type")=="crown")"Interior"else"Exterior","LocalAxial" to len/3,"Width" to minOf(1.5,len/6),"Depth" to .5)
        };p.list(list).add(o)
    }}
    fun removeMachining(list:String,index:Int){change{p->p.list(list).remove(index);inputs=inputs.filterKeys{!it.startsWith("mach:$list:")};invalidInputs=invalidInputs.filterNot{it.startsWith("mach:$list:")}.toSet()}}
    fun add(crown:Boolean=false) { editorTab=0;change { val e=if(crown)PartModel.crown()else PartModel.body();e.addProperty("Label",if(crown)"Corona" else "Tramo ${it.list("Elements").size()+1}");it.list("Elements").add(e);selectedId=e.text("Id") } }
    fun removeSelected() { change { p->require(p.list("Elements").size()>1);p.add("Elements",JsonArray().also { a->p.list("Elements").filter { it.asJsonObject.text("Id")!=selectedId }.forEach { a.add(it) } });for(list in listOf("ShaftKeyways","SetScrews","ExtraHoles","Edges","Grooves"))p.add(list,JsonArray().also { a->p.list(list).filter { it.asJsonObject.text("ElementId")!=selectedId }.forEach { a.add(it) } });inputs=inputs.filterKeys { !it.startsWith("mach:") && !it.startsWith("$selectedId:") && !it.startsWith("key-$selectedId:") };invalidInputs=invalidInputs.filterNot { it.startsWith("mach:") || it.startsWith("$selectedId:")||it.startsWith("key-$selectedId:") }.toSet();selectedId=p.list("Elements")[0].asJsonObject.text("Id") } }
    fun move(id:String,delta:Int) { change { p->val list=p.list("Elements").map { it.deepCopy() }.toMutableList();val at=list.indexOfFirst { it.asJsonObject.text("Id")==id };val to=at+delta;if(to in list.indices){val e=list.removeAt(at);list.add(to,e);p.add("Elements",JsonArray().also { a->list.forEach { a.add(it) } })} } }
    fun mirror(){change { val n=PartModel.mirror(it);for(key in listOf("Elements","ShaftKeyways","SetScrews","ExtraHoles","Recesses","Edges","Grooves"))it.add(key,n.list(key));inputs=emptyMap();invalidInputs=emptySet() }}
    fun setKeyway(enabled:Boolean) { change { p->inputs=inputs.filterKeys { !it.startsWith("key-$selectedId:") };invalidInputs=invalidInputs.filterNot { it.startsWith("key-$selectedId:") }.toSet();p.add("ShaftKeyways",JsonArray().also { a->p.list("ShaftKeyways").filter { it.asJsonObject.text("ElementId")!=selectedId }.forEach { a.add(it) };if(enabled){val e=p.list("Elements").first { it.asJsonObject.text("Id")==selectedId }.asJsonObject;a.add(PartModel.obj("ElementId" to selectedId,"Width" to 6,"Depth" to 3,"Length" to minOf(20.0,PartModel.length(e)),"LocalAxial" to 0,"Angle" to 0))} }) } }
    fun duplicate(doc:JsonObject){runIO({ val dup=repository.duplicate(doc);Pair(dup,repository.snapshot()) }) { (dup,cat)->documents=cat.list("Documents").map { it.asJsonObject.deepCopy() };notice="Pieza duplicada" to "Nuevo código ${dup.text("Code")}" }}
    fun delete(doc:JsonObject){runIO({repository.delete(doc.text("DocumentId"));repository.snapshot()}) { cat->documents=cat.list("Documents").map { it.asJsonObject.deepCopy() } }}
    fun importCode(code:String) {
        try { GeometryCode.decode(code);runIO({Pair(repository.importGeometry(code),repository.snapshot())}){ (p,cat)->documents=cat.list("Documents").map { it.asJsonObject.deepCopy() };openInternal(p,false);notice="Pieza importada" to (if(readOnly)"${p.text("Code")} guardada completa y protegida. Contiene geometría de una versión posterior que todavía no puede editarse aquí." else "${p.text("Code")} guardada en el catálogo y lista para editar.") } }
        catch(e:Exception){notice="Código no válido" to (e.message ?: "Copia el código completo")}
    }
    fun geometryCode():String { if(!readOnly)validation?.let { error(it) };return PartWireCodec.encode(document ?: error("No hay pieza")) }
    fun exportCatalog(uri:Uri) { runIO({val file=File(getApplication<Application>().cacheDir,"catalog-${PartModel.id()}.cecatalogo");try{CatalogArchive.export(file,repository.snapshot(),repository.photoFolder,repository.assemblies.load());getApplication<Application>().contentResolver.openOutputStream(uri,"wt").use { output->requireNotNull(output);file.inputStream().use { it.copyTo(output) } }}finally{file.delete()}}){notice="Catálogo exportado" to "El archivo incluye las piezas completas, los conjuntos, las fotos y las reservas; puedes importarlo en Windows."} }
    fun preparePdf():Boolean {if(!cadReady){notice="Espera al sólido válido" to (validation?:cadError?:cadProgress.ifBlank{"Se están calculando las vistas CAD"});return false};pdfSnapshot=Pair(document!!.deepCopy(),cadResult!!);return true}
    fun exportPdf(uri:Uri){val snapshot=pdfSnapshot?:run{notice="Vuelve a generar el plano" to "No se conserva la petición anterior.";return};pdfSnapshot=null;runIO({val f=File(getApplication<Application>().cacheDir,"plan-${PartModel.id()}.pdf");try{PlanPdf.generate(getApplication(),snapshot.first,snapshot.second,f);getApplication<Application>().contentResolver.openOutputStream(uri,"wt").use{out->requireNotNull(out);f.inputStream().use{it.copyTo(out)}}}finally{f.delete()}}){notice="Plano generado" to "PDF vectorial A4 con cuatro vistas, cotas azules y modelo paramétrico adjunto. Generar el plano no guarda los cambios del catálogo."}}
    fun importCatalog(uri:Uri,keepBoth:Boolean) { runIO({val file=File(getApplication<Application>().cacheDir,"import-${PartModel.id()}.cecatalogo");try{getApplication<Application>().contentResolver.openInputStream(uri).use { input->requireNotNull(input);file.outputStream().use { out->val buffer=ByteArray(65536);var total=0L;while(true){val n=input.read(buffer);if(n<0)break;total+=n;require(total<=512L*1024*1024);out.write(buffer,0,n)} }};val n=repository.importAll(file,keepBoth);Triple(n,repository.snapshot(),repository.assemblies.load())}finally{file.delete()}}){(n,cat,all)->documents=cat.list("Documents").map { it.asJsonObject.deepCopy() };sets.show(all);notice="Catálogo importado" to "Piezas añadidas: ${n.first}. Conjuntos añadidos: ${n.second}. Los conflictos se han conservado con nuevos códigos móviles."} }
    fun photo(uri:Uri) { if(readOnly)return;runIO({storePhoto(uri).first}){ref->change { it.addProperty("PhotoPath",ref) }} }
    /** Copia la foto a la carpeta de la aplicación. Devuelve su referencia y la proporción alto/ancho ya girada. */
    internal fun storePhoto(uri:Uri):Pair<String,Double> {
        val bytes=getApplication<Application>().contentResolver.openInputStream(uri).use { stream->requireNotNull(stream);val out=ByteArrayOutputStream();val b=ByteArray(65536);while(true){val n=stream.read(b);if(n<0)break;require(out.size().toLong()+n<=32L*1024*1024);out.write(b,0,n)};out.toByteArray() }
        val bounds=BitmapFactory.Options().also { it.inJustDecodeBounds=true };BitmapFactory.decodeByteArray(bytes,0,bytes.size,bounds)
        require(bounds.outWidth>0&&bounds.outHeight>0&&bounds.outWidth<=20000&&bounds.outHeight<=20000&&bounds.outWidth.toLong()*bounds.outHeight<=40000000) { "Foto no válida o demasiado grande" }
        val ext=when(bounds.outMimeType){"image/png"->"png";"image/jpeg"->"jpg";"image/bmp"->"bmp";else->error("Selecciona una fotografía JPG, PNG o BMP")}
        val name=JsonIO.sha(bytes)+".$ext";val target=File(repository.photoFolder,name);if(!target.exists())LocalCatalog.atomic(target,bytes)
        val h=bounds.outHeight.toDouble()/bounds.outWidth;return "photo:$name" to (if(turn(target)%180!=0)1/h else h)
    }
}
/** Giro que guardan los móviles en la foto (EXIF), en grados. Igual que en Windows. */
internal fun turn(file:File)=runCatching { when(android.media.ExifInterface(file.path).getAttributeInt(android.media.ExifInterface.TAG_ORIENTATION,1)){3->180;6->90;8->270;else->0} }.getOrDefault(0)
internal fun loadUpright(file:File,max:Int):android.graphics.Bitmap {
    val o=BitmapFactory.Options().also { it.inJustDecodeBounds=true };BitmapFactory.decodeFile(file.path,o);o.inSampleSize=1
    while(maxOf(o.outWidth,o.outHeight)/(o.inSampleSize*2)>=max)o.inSampleSize*=2;o.inJustDecodeBounds=false
    val b=requireNotNull(BitmapFactory.decodeFile(file.path,o));val angle=turn(file);if(angle==0)return b
    return android.graphics.Bitmap.createBitmap(b,0,0,b.width,b.height,android.graphics.Matrix().also { it.postRotate(angle.toFloat()) },true)
}
