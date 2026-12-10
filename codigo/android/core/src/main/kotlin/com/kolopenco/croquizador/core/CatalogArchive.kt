package com.kolopenco.croquizador.core

import com.google.gson.JsonObject
import java.io.File
import java.io.InputStream
import java.io.ByteArrayOutputStream
import java.security.MessageDigest
import java.util.Locale
import java.util.zip.ZipFile
import java.util.zip.ZipOutputStream
import java.util.zip.ZipEntry
import java.time.Instant

/** Read-only package inspection. No ZIP extraction, imports, replacements or photo decoding here. */
object CatalogArchive {
    private const val MAX_PACKAGE = 512L * 1024 * 1024
    private const val MAX_JSON = 32 * 1024 * 1024
    private const val MAX_PHOTO = 32L * 1024 * 1024
    data class Inspection(val manifest: JsonObject, val catalog: JsonObject, val documents: List<PortableDocument>, val photoNames: Set<String>, val assemblies: List<Assembly> = emptyList())

    fun export(destination:File,snapshot:JsonObject,photoFolder:File,assemblies:List<Assembly> =emptyList()) {
        val catalog=snapshot.deepCopy();require(catalog.number("SchemaVersion")==7.0)
        val photos=JsonObject();var total=0L
        val refs=catalog.list("Documents").map{PortableDocument.fromJson(it.asJsonObject).let{d->d.code to d.toJson().text("PhotoPath")}}+assemblies.map{it.code to (it.photo?.path?:"")}
        for((code,ref) in refs) {
            if(ref.isEmpty())continue
            require(ref.startsWith("photo:"));val name=ref.substring(6)
            require(name.matches(Regex("[0-9a-f]{64}\\.(jpg|jpeg|png|bmp)")))
            val file=File(photoFolder,name);require(file.isFile && file.length() in 1..MAX_PHOTO) { "Falta la foto de $code" }
            require(JsonIO.sha(file.readBytes())==name.take(64)) { "Foto local dañada" }
            if(!photos.has(name)){total+=file.length();photos.addProperty(name,name.take(64))}
        }
        // Campo añadido en 2026-12: las versiones que no conocen los conjuntos lo pasan por alto.
        catalog.remove("Assemblies");if(assemblies.isNotEmpty())catalog.add("Assemblies",com.google.gson.JsonArray().also{a->assemblies.forEach{a.add(it.toJson())}})
        val bytes=JsonIO.bytes(catalog);require(bytes.size<=MAX_JSON && total+bytes.size<=MAX_PACKAGE)
        val counters=catalog.getAsJsonObject("ReservedNumbers").deepCopy()
        counters.addProperty("P",maxOf(counters.number("P").toInt(),catalog.number("LastSprocketNumber").toInt()));counters.addProperty("E",maxOf(counters.number("E").toInt(),catalog.number("LastShaftNumber").toInt()))
        val manifest=PartModel.obj("Format" to "CEP-CATALOG","Version" to 1,"DocumentSchemaVersion" to 7,"Units" to "mm","Origin" to "Android","ExportedUtc" to Instant.now().toString(),"ApplicationVersion" to "Android 0.8.2","CatalogSha256" to JsonIO.sha(bytes),"ReservedNumbers" to counters,"Photos" to photos)
        val temp=File(destination.parentFile,destination.name+".tmp-${PartModel.id()}")
        try {
            ZipOutputStream(temp.outputStream()).use { zip->
                fun entry(name:String,b:ByteArray){zip.putNextEntry(ZipEntry(name));zip.write(b);zip.closeEntry()}
                entry("manifest.json",JsonIO.bytes(manifest));entry("catalog.json",bytes)
                for(name in photos.keySet()){zip.putNextEntry(ZipEntry("photos/$name"));File(photoFolder,name).inputStream().use { it.copyTo(zip) };zip.closeEntry()}
            }
            inspect(temp)
            java.nio.file.Files.move(temp.toPath(),destination.toPath(),java.nio.file.StandardCopyOption.REPLACE_EXISTING)
        } finally { if(temp.exists())temp.delete() }
    }

    fun inspect(file: File): Inspection {
        require(file.length() <= MAX_PACKAGE) { "Paquete demasiado grande" }
        return ZipFile(file).use { zip ->
            val entries = zip.entries().asSequence().toList()
            require(entries.size <= 10002 && entries.map { it.name.lowercase(Locale.ROOT) }.distinct().size == entries.size) { "Archivos repetidos o demasiadas entradas" }
            fun read(name: String, limit: Int): ByteArray {
                val entry = zip.getEntry(name) ?: error("Falta $name")
                require(entry.size in 0..limit.toLong()) { "$name demasiado grande" }
                return zip.getInputStream(entry).use { input ->
                    val output = ByteArrayOutputStream(); val buffer = ByteArray(65536)
                    while (true) {
                        val n = input.read(buffer); if (n == -1) break
                        require(output.size().toLong() + n <= limit) { "$name descomprimido demasiado grande" }
                        output.write(buffer, 0, n)
                    }
                    output.toByteArray()
                }
            }
            val manifest = JsonIO.parse(read("manifest.json", 1024 * 1024), 1024 * 1024).asJsonObject
            for (field in listOf("Format", "Version", "DocumentSchemaVersion", "Units", "Origin", "CatalogSha256", "Photos", "ReservedNumbers")) require(manifest.has(field)) { "Manifiesto incompleto: $field" }
            require(manifest.text("Format") == "CEP-CATALOG" && manifest.number("Version") == 1.0 && manifest.number("DocumentSchemaVersion") == 7.0 && manifest.text("Units") == "mm" && manifest.text("Origin") in setOf("Windows", "Android")) { "Formato no compatible; no importar" }
            val bytes = read("catalog.json", MAX_JSON)
            require(JsonIO.sha(bytes) == manifest.text("CatalogSha256")) { "Catálogo dañado" }
            val catalog = JsonIO.parse(bytes).asJsonObject
            require(catalog.number("SchemaVersion") == 7.0 && catalog.has("Documents") && catalog.list("Documents").size() <= 10000)
            val documents = catalog.list("Documents").map { PortableDocument.fromJson(it.asJsonObject) }
            require(documents.map { identity(it.documentId) }.distinct().size == documents.size && documents.map { it.code.lowercase(Locale.ROOT) }.distinct().size == documents.size) { "Identidad o código repetidos" }
            fun counters(value: JsonObject): Map<String, Int> = value.entrySet().associate { (key, entry) ->
                require(key in setOf("P", "E", "PM", "EM") && entry.isJsonPrimitive && entry.asJsonPrimitive.isNumber)
                val n = entry.asDouble; require(n >= 0 && n < Int.MAX_VALUE && n % 1.0 == 0.0)
                key to n.toInt()
            }
            val reserved = counters(manifest.getAsJsonObject("ReservedNumbers"))
            val local = counters(catalog.getAsJsonObject("ReservedNumbers"))
            require(local.all { (key, n) -> n <= reserved.getOrDefault(key, 0) }) { "Reservas incoherentes" }
            for ((key, field) in listOf("P" to "LastSprocketNumber", "E" to "LastShaftNumber")) {
                val n = catalog.number(field); require(n >= 0 && n % 1.0 == 0.0 && n <= reserved.getOrDefault(key, 0))
            }
            val photos = manifest.getAsJsonObject("Photos").entrySet().associate { (name, hash) -> name to hash.asString }
            require(entries.all { it.name in setOf("manifest.json", "catalog.json") || it.name.startsWith("photos/") && it.name.substring(7) in photos }) { "Archivo inesperado o ruta peligrosa" }
            var total = bytes.size.toLong()
            for ((name, hash) in photos) {
                require(name.matches(Regex("[0-9a-f]{64}\\.(jpg|jpeg|png|bmp)")) && hash == name.take(64)) { "Referencia de foto no válida" }
                val entry = zip.getEntry("photos/$name") ?: error("Falta fotografía")
                require(entry.size in 1..MAX_PHOTO)
                val digest = MessageDigest.getInstance("SHA-256")
                zip.getInputStream(entry).use { input ->
                    val length = hashStream(input, digest, MAX_PHOTO)
                    total += length; require(total <= MAX_PACKAGE) { "Paquete descomprimido demasiado grande" }
                }
                require(digest.digest().joinToString("") { "%02x".format(it.toInt() and 255) } == hash) { "Fotografía dañada" }
            }
            for (doc in documents) {
                val photo = doc.toJson().text("PhotoPath")
                require(photo.isEmpty() || photo.startsWith("photo:") && photo.substring(6) in photos) { "Fotografía no portable o ausente" }
            }
            val assemblies = if (catalog.has("Assemblies") && catalog.get("Assemblies").isJsonArray) catalog.list("Assemblies").map { Assembly.fromJson(it.asJsonObject) } else emptyList()
            require(assemblies.size <= 2000 && assemblies.map { it.documentId }.distinct().size == assemblies.size && assemblies.map { it.code.lowercase(Locale.ROOT) }.distinct().size == assemblies.size) { "Conjuntos repetidos" }
            for (a in assemblies) a.photo?.let { require(it.path.startsWith("photo:") && it.path.substring(6) in photos) { "Falta la foto de fondo de ${a.code}" } }
            Inspection(manifest.deepCopy(), catalog.deepCopy(), documents, photos.keys.toSet(), assemblies)
        }
    }
    private fun hashStream(input: InputStream, digest: MessageDigest, max: Long): Long {
        val buffer = ByteArray(65536); var count = 0L
        while (true) { val n = input.read(buffer); if (n == -1) return count; count += n; require(count <= max); digest.update(buffer, 0, n) }
    }
}
