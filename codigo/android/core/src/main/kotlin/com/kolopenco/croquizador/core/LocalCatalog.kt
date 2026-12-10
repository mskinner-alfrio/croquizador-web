package com.kolopenco.croquizador.core

import com.google.gson.*
import java.io.File
import java.io.FileOutputStream
import java.nio.file.Files
import java.nio.file.StandardCopyOption
import java.time.Instant
import java.util.zip.ZipFile

/** Android-private repository, testable on JVM. A backup is written from validated state, never raw corrupt bytes. */
class LocalCatalog(val folder:File) {
    private val primary=File(folder,"documents.json")
    private val backup=File(folder,"documents.json.bak")
    private val lockFile=File(folder,"catalog.lock")
    val photoFolder=File(folder,"photos")
    val assemblies=AssemblyCatalog(folder)
    var recovered=false;private set
    init { require(folder.mkdirs()||folder.isDirectory);photoFolder.mkdirs() }
    private fun <T> locked(block:()->T):T = synchronized(LOCK) {
        java.io.RandomAccessFile(lockFile,"rw").use { handle->handle.channel.lock().use { block() } }
    }
    private fun validate(e:JsonObject):JsonObject {
        require(e.number("SchemaVersion")==7.0 && e.has("Documents")) { "Catálogo no compatible" }
        val docs=e.list("Documents").map { PortableDocument.fromJson(it.asJsonObject) }
        require(docs.map { identity(it.documentId) }.distinct().size==docs.size && docs.map { it.code.lowercase() }.distinct().size==docs.size) { "Códigos o identidades repetidos" }
        val counters=e.getAsJsonObject("ReservedNumbers") ?: error("Faltan reservas")
        for((k,v) in counters.entrySet()) require(k in setOf("P","E","PM","EM") && v.asDouble>=0 && v.asDouble<Int.MAX_VALUE && v.asDouble%1==0.0)
        return e
    }
    private fun read():JsonObject {
        if(!primary.exists() && !backup.exists())return PartModel.obj("SchemaVersion" to 7,"Application" to "Croquizador de Ejes y Piñones","LastSprocketNumber" to 0,"LastShaftNumber" to 0,"ReservedNumbers" to PartModel.obj("P" to 0,"E" to 0,"PM" to 0,"EM" to 0),"Documents" to JsonArray())
        try { return validate(JsonIO.parse(primary.readBytes()).asJsonObject) } catch(e:Exception) {
            if(primary.exists())try { val schema=JsonIO.parse(primary.readBytes()).asJsonObject.number("SchemaVersion");require(schema<=7) { "Esquema futuro; no recuperar ni sobrescribir" } } catch(f:Exception){if(f.message?.contains("Esquema futuro")==true)throw f}
            require(backup.exists()) { "No se puede leer el catálogo ni recuperar una copia" }
            recovered=true;return validate(JsonIO.parse(backup.readBytes()).asJsonObject)
        }
    }
    fun snapshot():JsonObject=locked { read().deepCopy() }
    /** Avisa de cada cambio hecho aquí (no de los que trae la sincronización). */
    var onChange:(()->Unit)?=null
        set(value){field=value;assemblies.onChange=value}
    /** Cambio hecho por la sincronización: se guarda si [change] devuelve true, y no avisa. */
    fun sync(change:(JsonObject)->Boolean)=locked { val prev=read();val next=prev.deepCopy();if(change(next))write(prev,next) }
    fun restorePoint():File?=folder.listFiles()?.filter { it.isDirectory&&it.name.startsWith("antes-de-drive-")&&File(it,"documents.json").exists() }?.maxByOrNull { it.name }
    fun exportRestorePoint(target:File) {
        val from=requireNotNull(restorePoint()) { "No hay ninguna copia anterior" };val sets=File(from,"conjuntos.json")
        CatalogArchive.export(target,JsonIO.parse(File(from,"documents.json").readBytes()).asJsonObject,photoFolder,if(sets.exists())JsonIO.parse(sets.readBytes()).asJsonObject.list("Assemblies").map { Assembly.fromJson(it.asJsonObject) } else emptyList())
    }
    /** Copia del catálogo y los conjuntos antes de mezclarlos por primera vez con Drive. No pisa una copia anterior. */
    fun saveRestorePoint():File=locked {
        restorePoint()?.let { old->val sets=File(this.folder,"conjuntos.json");val kept=File(old,"conjuntos.json");if(File(old,"documents.json").readBytes().contentEquals(JsonIO.bytes(read()))&&sets.exists()==kept.exists()&&(!sets.exists()||sets.readBytes().contentEquals(kept.readBytes())))return@locked old }
        val folder=File(folder,"antes-de-drive-"+Instant.now().toString().take(19).replace(":",""));require(folder.mkdirs()||folder.isDirectory) { "No se pudo crear la copia de seguridad" }
        atomic(File(folder,"documents.json"),JsonIO.bytes(read()));File(this.folder,"conjuntos.json").takeIf { it.exists() }?.let { atomic(File(folder,"conjuntos.json"),it.readBytes()) };folder
    }
    private fun commit(previous:JsonObject,next:JsonObject) { write(previous,next);onChange?.invoke() }
    private fun write(previous:JsonObject,next:JsonObject) {
        validate(next);next.addProperty("UpdatedUtc",Instant.now().toString())
        atomic(backup,JsonIO.bytes(previous));atomic(primary,JsonIO.bytes(next))
    }
    fun reserve(type:String):String=locked { val prev=read();val r=MobileNumbering.reserve(prev,type);commit(prev,r.envelope);r.code }
    fun save(document:JsonObject):JsonObject=locked {
        val prev=read();val next=prev.deepCopy();val doc=document.deepCopy();PortableDocument.fromJson(doc)
        require(PartModel.unsupported(doc)==null) { "Pieza protegida: estos mecanizados aún no se editan en Android 0.1" }
        require(PartModel.validate(doc)==null) { PartModel.validate(doc) ?: "Geometría inválida" }
        val docs=next.list("Documents");val old=docs.indexOfFirst { identity(it.asJsonObject.text("DocumentId"))==identity(doc.text("DocumentId")) }
        if(old>=0)require(docs[old].asJsonObject.text("UpdatedUtc")==doc.text("UpdatedUtc")) { "La pieza cambió desde que la abriste. Vuelve a abrirla antes de guardar." }
        // Su número puede haber llegado de otro dispositivo mientras se dibujaba: la nueva toma el siguiente.
        if(old<0&&docs.any { it.asJsonObject.text("Code").equals(doc.text("Code"),true) }) { val r=MobileNumbering.reserve(next,doc.text("DocumentType"));doc.addProperty("Code",r.code);next.add("ReservedNumbers",r.envelope.get("ReservedNumbers")) }
        doc.addProperty("UpdatedUtc",Instant.now().toString());if(old>=0)docs.set(old,doc)else docs.add(doc)
        commit(prev,next);doc.deepCopy()
    }
    /** Explicit import preserves unsupported geometry without allowing its editing. */
    fun importGeometry(code:String):JsonObject=locked {
        val payload=GeometryCode.decode(code);val prev=read()
        val r=MobileNumbering.reserve(prev,if(payload[1].asInt==1)"shaft" else "sprocket")
        val doc=PartWireCodec.decode(code,r.code);PortableDocument.fromJson(doc)
        if(PartModel.unsupported(doc)==null)require(PartModel.validate(doc)==null) { PartModel.validate(doc) ?: "Geometría inválida" }
        r.envelope.list("Documents").add(doc);commit(prev,r.envelope);doc.deepCopy()
    }
    fun delete(id:String)=locked { val prev=read();val n=prev.deepCopy();n.add("Documents",JsonArray().also { a->n.list("Documents").filter { identity(it.asJsonObject.text("DocumentId"))!=identity(id) }.forEach { a.add(it) } });commit(prev,n) }
    fun duplicate(document:JsonObject):JsonObject=locked {
        val prev=read();val r=MobileNumbering.reserve(prev,document.text("DocumentType"));val dup=MobileNumbering.duplicate(PortableDocument.fromJson(document),r).toJson()
        r.envelope.list("Documents").add(dup);commit(prev,r.envelope);dup.deepCopy()
    }
    /** All conflicts must be explicitly resolved before a single catalogue commit. */
    fun importPackage(file:File,keepBoth:Boolean):Int=importAll(file,keepBoth).first
    /** Piezas añadidas y conjuntos añadidos. Los conjuntos siguen a sus piezas aunque hayan recibido otro código. */
    fun importAll(file:File,keepBoth:Boolean):Pair<Int,Int> =locked {
        assemblies.load() // si no se pueden leer los de aquí, no se empieza
        val placed=mutableMapOf<String,Pair<String,String>>()
        val pack=CatalogArchive.inspect(file);val prev=read();var next=prev.deepCopy();var added=0
        val importedReservations=pack.manifest.getAsJsonObject("ReservedNumbers")
        for((k,v) in importedReservations.entrySet())next.getAsJsonObject("ReservedNumbers").addProperty(k,maxOf(next.getAsJsonObject("ReservedNumbers").number(k).toInt(),v.asInt))
        for(doc in pack.documents) {
            var incoming=doc.toJson();val local=next.list("Documents")
            val sameId=local.firstOrNull { identity(it.asJsonObject.text("DocumentId"))==identity(doc.documentId) }?.asJsonObject
            if(sameId==incoming){placed[identity(doc.documentId)]=sameId.text("DocumentId") to sameId.text("Code");continue}
            val conflict=sameId!=null||local.any { it.asJsonObject.text("Code").equals(doc.code,true) }
            if(conflict) {
                require(keepBoth) { "Hay piezas con la misma identidad o código. Confirma conservar ambas para importar." }
                val r=MobileNumbering.reserve(next,doc.documentType);next=r.envelope;incoming=MobileNumbering.duplicate(doc,r).toJson()
            }
            placed[identity(doc.documentId)]=incoming.text("DocumentId") to incoming.text("Code")
            next.list("Documents").add(incoming);added++
        }
        val counters=next.getAsJsonObject("ReservedNumbers");for((k,v) in pack.manifest.getAsJsonObject("ReservedNumbers").entrySet())counters.addProperty(k,maxOf(counters.number(k).toInt(),v.asInt))
        next.addProperty("LastSprocketNumber",maxOf(next.number("LastSprocketNumber").toInt(),counters.number("P").toInt()));next.addProperty("LastShaftNumber",maxOf(next.number("LastShaftNumber").toInt(),counters.number("E").toInt()))
        ZipFile(file).use { zip->for(name in pack.photoNames){val target=File(photoFolder,name);if(target.exists())require(JsonIO.sha(target.readBytes())==name.take(64))else zip.getInputStream(zip.getEntry("photos/$name")).use { input->atomic(target,input.readBytes()) } } }
        commit(prev,next);added to assemblies.merge(pack.assemblies,placed)
    }
    fun writeDraft(p:JsonObject,inputs:Map<String,String>)=locked { atomic(File(folder,"draft.json"),JsonIO.bytes(PartModel.obj("Version" to 1,"Document" to p,"Inputs" to inputs))) }
    fun draft():JsonObject?=locked { val file=File(folder,"draft.json");if(!file.exists())null else JsonIO.parse(file.readBytes()).asJsonObject.also { require(it.number("Version")==1.0);PortableDocument.fromJson(it.getAsJsonObject("Document")) } }
    fun clearDraft()=locked { val f=File(folder,"draft.json");require(!f.exists()||f.delete()) { "No se pudo retirar el borrador" } }
    companion object {
        private val LOCK=Any()
        fun atomic(file:File,bytes:ByteArray) {
            val tmp=File(file.parentFile,file.name+".tmp-${PartModel.id()}")
            try {
                FileOutputStream(tmp).use { it.write(bytes);it.fd.sync() }
                try { Files.move(tmp.toPath(),file.toPath(),StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING) }
                catch(e:java.nio.file.AtomicMoveNotSupportedException) { Files.move(tmp.toPath(),file.toPath(),StandardCopyOption.REPLACE_EXISTING) }
            } finally { if(tmp.exists())tmp.delete() }
        }
    }
}
