package com.kolopenco.croquizador.core

import com.google.gson.JsonArray
import com.google.gson.JsonElement
import com.google.gson.JsonObject
import com.google.gson.JsonPrimitive
import java.io.File
import java.security.MessageDigest
import java.time.Instant
import java.time.LocalDateTime
import java.time.OffsetDateTime
import java.time.ZoneId
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter

// Sincronización con la carpeta de Google Drive: el mismo formato y las mismas reglas que Windows (DriveSync.cs y
// AssemblySync.cs). La copia del móvil es la de trabajo; la de Drive, el punto de encuentro. Un archivo por pieza o
// conjunto (clave = DocumentId) y las fotos por su nombre de contenido. Los borrados viajan como marca.

/** Archivo de la carpeta. [kind]: "pieza", "conjunto" o "foto"; [key]: DocumentId o nombre de la foto. */
data class RemoteFile(val id:String,val name:String,val kind:String,val key:String,val md5:String?)
interface DriveRemote {
    fun list():List<RemoteFile>
    fun download(id:String):ByteArray
    fun upload(existingId:String?,name:String,kind:String,key:String,bytes:ByteArray,mime:String):RemoteFile
}

/** [base]: huella de lo que había en común la última vez. Solo se compara con huellas de este mismo móvil. */
data class SyncEntry(val base:String,val remoteMd5:String?,val code:String)
class SyncState {
    var account="";var lastSync:String?=null
    val pieces=mutableMapOf<String,SyncEntry>();val sets=mutableMapOf<String,SyncEntry>()
    fun save(file:File) {
        fun json(m:Map<String,SyncEntry>)=JsonObject().also{o->m.forEach{(k,e)->o.add(k,PartModel.obj("Base" to e.base,"RemoteMd5" to (e.remoteMd5?:""),"Code" to e.code))}}
        LocalCatalog.atomic(file,JsonIO.bytes(PartModel.obj("Version" to 1,"Account" to account,"LastSync" to (lastSync?:"")).also{it.add("Pieces",json(pieces));it.add("Sets",json(sets))}))
    }
    companion object {
        fun load(file:File):SyncState=SyncState().also{s->if(file.exists())try{
            val o=JsonIO.parse(file.readBytes()).asJsonObject;s.account=o.text("Account");s.lastSync=o.text("LastSync").ifBlank{null}
            for((name,map) in listOf("Pieces" to s.pieces,"Sets" to s.sets))for((k,v) in o.getAsJsonObject(name).entrySet())v.asJsonObject.let{map[k]=SyncEntry(it.text("Base"),it.text("RemoteMd5").ifBlank{null},it.text("Code"))}
        }catch(e:Exception){s.pieces.clear();s.sets.clear();s.lastSync=null}} // sin registro se vuelve a comparar todo; no se pierde nada
    }
}
class SyncReport {
    var uploaded=0;var downloaded=0;var deletedHere=0;var deletedThere=0
    /** Cambios que esperan a que se cierre la pieza abierta, y archivos que esta versión no entiende. */
    val waiting=mutableSetOf<String>();val unreadable=sortedSetOf<String>();val notices=mutableListOf<String>()
    val localChanged get()=downloaded+deletedHere>0||notices.isNotEmpty()
    fun summary()=listOfNotNull(if(downloaded>0)"$downloaded recibida(s)" else null,if(uploaded>0)"$uploaded enviada(s)" else null,if(deletedHere+deletedThere>0)"${deletedHere+deletedThere} borrado(s)" else null,
        if(waiting.isNotEmpty())"${waiting.size} en espera" else null,if(unreadable.isNotEmpty())"${unreadable.size} sin poder leer" else null).joinToString(", ").ifBlank{"sin cambios"}
}

/** [open]: identidades abiertas en el editor o con un borrador pendiente; lo que las cambiaría espera a otra pasada. */
class CatalogSync(private val catalog:LocalCatalog,private val remote:DriveRemote,private val state:SyncState,private val open:()->Set<String> ={emptySet()}) {
    private val report=SyncReport()
    private val photoName=Regex("[0-9a-f]{64}\\.(jpg|jpeg|png|bmp)")

    fun run():SyncReport {
        for(shelf in listOf(Pieces(),Sets()))for(i in 0 until 4)if(!pass(shelf))break // una pasada puede dejar trabajo para la siguiente
        state.lastSync=Instant.now().toString();return report
    }

    /** Una pieza o un conjunto, visto igual para los dos. */
    private class Item(val json:JsonObject,val hash:String) {
        val id=identity(json.text("DocumentId"));val code get()=json.text("Code");val title get()=json.text("Name").ifBlank{"Sin nombre"}
        val updated get()=instant(json.text("UpdatedUtc"))
    }
    private abstract inner class Shelf(val kind:String,val mark:String,val entries:MutableMap<String,SyncEntry>) {
        /** Falla si el documento no es válido o es de una versión posterior. */
        abstract fun item(json:JsonObject):Item
        abstract fun load():List<Item>
        abstract fun mutate(change:(MutableList<Item>,(Item,Collection<String>)->String)->Boolean)
        abstract fun photo(item:Item):String
        abstract fun exists(code:String,clash:Item):String
        abstract fun repeated(code:String,incoming:Item):String
        abstract val conflict:(String)->String
        val gone get()=if(kind=="pieza")"borrada" else "borrado"
    }
    private inner class Pieces:Shelf("pieza","CroquizadorPiezaBorrada",state.pieces) {
        override fun item(json:JsonObject)=PortableDocument.fromJson(current(json)).toJson().let{Item(it,fingerprint(it))}
        /** Windows conserva el número de versión con que se guardó cada pieza hasta que se vuelve a guardar, pero lo que
         *  sube ya está convertido a la estructura actual: aquí basta con ponerlo al día, como al exportar un .cecatalogo. */
        private fun current(json:JsonObject)=if(json.number("SchemaVersion",1.0)<7)json.deepCopy().also{it.addProperty("SchemaVersion",7)} else json
        override fun load()=catalog.snapshot().list("Documents").map{item(it.asJsonObject)}
        override fun photo(item:Item)=item.json.text("PhotoPath")
        override fun exists(code:String,clash:Item)="$code ya existía en otro dispositivo con otra pieza: la tuya (${clash.title}) pasa a ser"
        override fun repeated(code:String,incoming:Item)="$code estaba repetido: la pieza recibida (${incoming.title}) pasa a ser"
        override val conflict={code:String->"$code se modificó en este móvil y en otro dispositivo."}
        override fun mutate(change:(MutableList<Item>,(Item,Collection<String>)->String)->Boolean)=catalog.sync{next->
            val items=next.list("Documents").map{item(it.asJsonObject)}.toMutableList();val counters=next.getAsJsonObject("ReservedNumbers")
            fun number(code:String,prefix:String)=if(code.startsWith("$prefix-",true))code.substringAfter('-').toIntOrNull()?:0 else 0
            val changed=change(items){it,taken->val prefix=if(it.json.text("DocumentType")=="shaft")"EM" else "PM"
                val n=maxOf(counters.number(prefix).toInt(),(items.map{q->q.code}+taken).maxOfOrNull{q->number(q,prefix)}?:0)+1;counters.addProperty(prefix,n);"$prefix-${n.toString().padStart(4,'0')}"}
            // Un número usado en otro dispositivo tampoco se reutiliza aquí.
            for(prefix in listOf("P","E","PM","EM"))counters.addProperty(prefix,maxOf(counters.number(prefix).toInt(),items.maxOfOrNull{number(it.code,prefix)}?:0))
            next.add("Documents",JsonArray().also{a->items.forEach{a.add(it.json)}});changed}
    }
    private inner class Sets:Shelf("conjunto","CroquizadorConjuntoBorrado",state.sets) {
        override fun item(json:JsonObject)=Assembly.fromJson(json).toJson().let{Item(it,fingerprint(it))}
        override fun load()=catalog.assemblies.load().map{item(it.toJson())}
        override fun photo(item:Item)=item.json.get("Photo")?.takeIf{it.isJsonObject}?.asJsonObject?.text("Path")?:""
        override fun exists(code:String,clash:Item)="$code ya existía en otro dispositivo con otro conjunto: el tuyo (${clash.title}) pasa a ser"
        override fun repeated(code:String,incoming:Item)="$code estaba repetido: el conjunto recibido (${incoming.title}) pasa a ser"
        override val conflict={code:String->"El conjunto $code se modificó en este móvil y en otro dispositivo."}
        override fun mutate(change:(MutableList<Item>,(Item,Collection<String>)->String)->Boolean)=catalog.assemblies.sync{all->
            val items=all.map{item(it.toJson())}.toMutableList();val extra=mutableListOf<String>()
            if(change(items){_,taken->Assembly.nextCode(items.map{it.code}+taken+extra).also{extra.add(it)}})items.map{Assembly.fromJson(it.json)} else null}
    }
    private fun Shelf.with(item:Item,vararg fields:Pair<String,String>)=item(item.json.deepCopy().also{o->fields.forEach{(k,v)->o.addProperty(k,v)}})

    private class Pull(val id:String,val expected:String?,val item:Item?,val hash:String,val md5:String)

    private fun pass(shelf:Shelf):Boolean {
        val entries=shelf.entries;val local=shelf.load().associateBy{it.id};val files=remote.list()
        val there=mutableMapOf<String,RemoteFile>();for(f in files)if(f.kind==shelf.kind)runCatching{identity(f.key)}.getOrNull()?.let{there.putIfAbsent(it,f)}
        val photos=files.filter{it.kind=="foto"}.associate{it.key to it.id}.toMutableMap()
        val pulls=mutableListOf<Pull>();val copies=mutableListOf<Item>();val first=mutableSetOf<String>();var again=false

        fun push(id:String,item:Item?,hash:String,existing:RemoteFile?) {
            val entry=entries[id];if(item==null&&existing==null){entries.remove(id);return}
            val code=item?.code?:entry?.code?:"";val bytes:ByteArray;val name:String
            if(item==null){bytes=JsonIO.bytes(PartModel.obj(shelf.mark to true,"DocumentId" to id,"Code" to code,"DeletedUtc" to Instant.now().toString()));name="$code (${shelf.gone}).json";report.deletedThere++}
            else{uploadPhoto(shelf.photo(item),photos);bytes=JsonIO.bytes(item.json);name="$code.json";report.uploaded++}
            if(existing==null&&entry==null)first.add(id)
            remote.upload(existing?.id,name,shelf.kind,existing?.key?:item?.json?.text("DocumentId")?:id,bytes,"application/json")
            entries[id]=SyncEntry(hash,md5(bytes),code)
        }

        for(id in (local.keys+there.keys+entries.keys).toList()) {
            val entry=entries[id];val b=entry?.base;val mine=local[id];val l=if(mine==null){if(b==null)null else DELETED}else mine.hash
            val file=there[id];var r:String?=null;var theirs:Item?=null;var md5:String?=null
            if(file!=null) {
                if(entry!=null&&file.md5!=null&&file.md5==entry.remoteMd5){r=b;md5=file.md5}
                else {
                    val bytes=remote.download(file.id);md5=md5(bytes)
                    // Dañado o guardado por una versión más nueva: no se toca ni aquí ni en Drive.
                    try{val o=JsonIO.parse(bytes).asJsonObject;if(o.has(shelf.mark))r=DELETED else{o.addProperty("DocumentId",file.key);theirs=shelf.item(o);r=theirs.hash}}
                    catch(e:Exception){report.unreadable.add(file.name.removeSuffix(".json"));continue}
                }
            }
            if(l==r){if(l==null)entries.remove(id) else entries[id]=SyncEntry(l,md5?:entry?.remoteMd5,mine?.code?:theirs?.code?:entry?.code?:"");continue}
            // Remoto sin cambios (o desaparecido de la carpeta): manda lo de aquí.
            if(r==b||file==null){push(id,mine,l!!,file);continue}
            val pull=Pull(id,l,theirs,r!!,md5!!)
            if(l==b){pulls.add(pull);continue}
            // Cambiada en los dos lados.
            if(l==DELETED){pulls.add(pull);report.notices.add("${theirs?.code} se borró aquí pero se modificó en otro dispositivo: se ha conservado la versión modificada.");continue}
            if(r==DELETED){push(id,mine,l!!,file);report.notices.add("${mine!!.code} se borró en otro dispositivo pero se modificó aquí: se ha conservado la versión modificada.");continue}
            if(mine==null||theirs==null)continue
            // Primera vez y guardada en el mismo instante: es la misma, que vino por un .cecatalogo. No hay nada que duplicar.
            if(b==null&&mine.updated.toEpochMilli()==theirs.updated.toEpochMilli()){pulls.add(pull);continue}
            val remoteNewer=theirs.updated>=mine.updated
            if(remoteNewer&&id in open()){report.waiting.add(id);continue}
            val older=if(remoteNewer)mine else theirs;if(remoteNewer)pulls.add(pull) else push(id,mine,l!!,file)
            copies.add(shelf.with(older,"DocumentId" to PartModel.id(),"Name" to "${older.title} (conflicto ${DateTimeFormatter.ofPattern("dd/MM/yyyy HH:mm").format(older.updated.atZone(ZoneId.systemDefault()))})"))
            report.notices.add("${shelf.conflict(mine.code)} Se ha mantenido la versión más reciente y la otra queda como copia con «(conflicto …)» en el nombre.")
        }

        for(item in pulls.mapNotNull{it.item}+copies)downloadPhoto(shelf.photo(item),photos)
        if(pulls.isEmpty()&&copies.isEmpty())return again
        val settled=mutableMapOf<String,SyncEntry>();val deferred=mutableSetOf<String>();val news=mutableListOf<String>();var down=0;var gone=0
        shelf.mutate{items,newCode->
            var changed=false;val busy=open();val taken=(entries.values.map{it.code}+pulls.mapNotNull{it.item?.code}).toMutableSet()
            fun fresh(item:Item)=newCode(item,taken).also{taken.add(it)}
            val ready=pulls.filter{p->val now=items.firstOrNull{it.id==p.id}?.hash?:if(entries[p.id]!=null)DELETED else null
                if(p.id in busy){deferred.add(p.id);false}else if(now!=p.expected){again=true;false}else true} // se editó durante la sincronización: en la siguiente pasada
            // Primero se retiran todas las que cambian, para que un intercambio de códigos no parezca una repetición.
            val replaced=items.filter{i->ready.any{it.id==i.id}}.map{it.id}.toSet();if(items.removeAll{it.id in replaced})changed=true
            for(p in ready) {
                var incoming=p.item
                if(incoming==null){if(p.id in replaced)gone++}
                else {
                    val at=items.indexOfFirst{it.code.equals(incoming!!.code,true)}
                    if(at>=0) {
                        // Mismo código creado en dos dispositivos sin conexión: se renumera la que aún no estaba en Drive.
                        val clash=items[at];val old=clash.code
                        if((clash.id !in entries||clash.id in first)&&clash.id !in settled&&clash.id !in busy){items[at]=shelf.with(clash,"Code" to fresh(clash));news.add("${shelf.exists(old,clash)} ${items[at].code}.")}
                        else{incoming=shelf.with(incoming,"Code" to fresh(incoming));news.add("${shelf.repeated(old,incoming)} ${incoming.code}.")}
                        again=true
                    }
                    items.add(incoming);changed=true;down++
                }
                settled[p.id]=SyncEntry(p.hash,p.md5,p.item?.code?:entries[p.id]?.code?:"")
            }
            for(c in copies){items.add(shelf.with(c,"Code" to fresh(c)));changed=true;again=true}
            changed
        }
        entries.putAll(settled);report.waiting.addAll(deferred);report.notices.addAll(news);report.downloaded+=down;report.deletedHere+=gone
        return again
    }

    private fun uploadPhoto(reference:String,there:MutableMap<String,String>) {
        val name=reference.removePrefix("photo:");if(name==reference||!photoName.matches(name)||name in there)return
        val file=File(catalog.photoFolder,name);if(!file.isFile)return
        there[name]=remote.upload(null,name,"foto",name,file.readBytes(),when(name.substringAfterLast('.')){"png"->"image/png";"bmp"->"image/bmp";else->"image/jpeg"}).id
    }
    private fun downloadPhoto(reference:String,there:Map<String,String>) {
        val name=reference.removePrefix("photo:");if(name==reference||!photoName.matches(name))return
        val file=File(catalog.photoFolder,name);if(file.exists())return
        val bytes=remote.download(there[name]?:return);if(JsonIO.sha(bytes)==name.take(64))LocalCatalog.atomic(file,bytes)
    }

    companion object {
        const val DELETED="BORRADA"
        fun md5(bytes:ByteArray):String=MessageDigest.getInstance("MD5").digest(bytes).joinToString(""){"%02x".format(it.toInt() and 255)}
        /** Huella que no depende del orden de los campos ni de cómo se escriban los números. */
        fun fingerprint(json:JsonElement)=JsonIO.sha(JsonIO.bytes(canonical(json)))
        private fun canonical(e:JsonElement):JsonElement=when{
            e.isJsonObject->JsonObject().also{o->e.asJsonObject.entrySet().filter{!it.value.isJsonNull}.sortedBy{it.key}.forEach{(k,v)->o.add(k,canonical(v))}}
            e.isJsonArray->JsonArray().also{a->e.asJsonArray.forEach{a.add(canonical(it))}}
            e.isJsonPrimitive&&e.asJsonPrimitive.isNumber->e.asBigDecimal.let{JsonPrimitive(if(it.signum()==0)"#0" else "#"+it.stripTrailingZeros().toPlainString())}
            else->e}
        private fun instant(s:String):Instant=runCatching{OffsetDateTime.parse(s).toInstant()}.recoverCatching{LocalDateTime.parse(s).toInstant(ZoneOffset.UTC)}.getOrDefault(Instant.EPOCH)
    }
}
