package com.kolopenco.croquizador.core

import com.google.gson.*
import com.google.gson.stream.JsonReader
import com.google.gson.stream.JsonToken
import java.io.StringReader
import java.math.BigDecimal
import java.nio.ByteBuffer
import java.nio.charset.CodingErrorAction
import java.security.MessageDigest
import java.time.Instant
import java.util.UUID

object JsonIO {
    val gson: Gson = GsonBuilder().disableHtmlEscaping().create()
    fun parse(bytes: ByteArray, maxBytes: Int = 32 * 1024 * 1024): JsonElement {
        require(bytes.size <= maxBytes) { "JSON demasiado grande" }
        val text = Charsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
            .onUnmappableCharacter(CodingErrorAction.REPORT).decode(ByteBuffer.wrap(bytes)).toString()
        return JsonReader(StringReader(text)).use { reader ->
            reader.strictness = Strictness.STRICT
            fun read(depth: Int): JsonElement {
                require(depth <= 32) { "JSON demasiado profundo" }
                return when (reader.peek()) {
                    JsonToken.BEGIN_OBJECT -> JsonObject().also { obj ->
                        reader.beginObject()
                        while (reader.hasNext()) {
                            val key = reader.nextName()
                            require(!obj.has(key)) { "Campo JSON repetido: $key" }
                            obj.add(key, read(depth + 1))
                        }
                        reader.endObject()
                    }
                    JsonToken.BEGIN_ARRAY -> JsonArray().also { array ->
                        reader.beginArray()
                        while (reader.hasNext()) array.add(read(depth + 1))
                        reader.endArray()
                    }
                    JsonToken.STRING -> JsonPrimitive(reader.nextString())
                    JsonToken.NUMBER -> {
                        val raw = reader.nextString()
                        require(raw.length <= 100) { "Número JSON demasiado extenso" }
                        JsonPrimitive(BigDecimal(raw))
                    }
                    JsonToken.BOOLEAN -> JsonPrimitive(reader.nextBoolean())
                    JsonToken.NULL -> { reader.nextNull(); JsonNull.INSTANCE }
                    else -> error("Contenido JSON no válido")
                }
            }
            val result = read(0)
            require(reader.peek() == JsonToken.END_DOCUMENT) { "Contenido adicional después del JSON" }
            result
        }
    }
    fun bytes(value: JsonElement): ByteArray = gson.toJson(value).toByteArray(Charsets.UTF_8)
    fun sha(bytes: ByteArray): String = MessageDigest.getInstance("SHA-256").digest(bytes)
        .joinToString("") { "%02x".format(it.toInt() and 255) }
}

fun JsonObject.text(key: String, fallback: String = ""): String = get(key)?.let {
    require(it.isJsonPrimitive && it.asJsonPrimitive.isString) { "$key debe ser texto" }; it.asString
} ?: fallback
fun JsonObject.number(key: String, fallback: Double = 0.0): Double = get(key)?.let {
    require(it.isJsonPrimitive && it.asJsonPrimitive.isNumber) { "$key debe ser numérico" }
    it.asDouble.also { n -> require(n.isFinite()) { "$key debe ser finito" } }
} ?: fallback
fun JsonObject.flag(key: String, fallback: Boolean = false): Boolean = get(key)?.let {
    require(it.isJsonPrimitive && it.asJsonPrimitive.isBoolean) { "$key debe ser booleano" }; it.asBoolean
} ?: fallback
fun JsonObject.list(key: String): JsonArray = get(key)?.let {
    require(it.isJsonArray) { "$key debe ser una lista" }; it.asJsonArray
} ?: JsonArray()
internal fun identity(raw: String): String {
    val normal = raw.replace("-", "").lowercase()
    require(normal.matches(Regex("[0-9a-f]{32}"))) { "Identidad de documento no válida" }
    return normal
}

data class AxialSpan(val elementId: String, val start: Double, val length: Double) {
    val end: Double get() = start + length
}

/** Lossless schema-7 document. No flattening, screenshot-only persistence or WPF data binding. */
class PortableDocument private constructor(private val value: JsonObject) {
    val documentType: String get() = value.text("DocumentType")
    val code: String get() = value.text("Code")
    val documentId: String get() = value.text("DocumentId")
    fun toJson(): JsonObject = value.deepCopy()
    fun serialize(): ByteArray = JsonIO.bytes(value)
    fun spans(): List<AxialSpan> {
        var start = 0.0
        return value.list("Elements").map { node ->
            val e = node.asJsonObject
            val length = e.number(if (e.text("Type") == "crown") "Width" else "Length")
            AxialSpan(e.text("Id"), start, length).also { start = it.end }
        }
    }
    companion object {
        fun parse(bytes: ByteArray): PortableDocument = fromJson(JsonIO.parse(bytes).asJsonObject)
        fun fromJson(source: JsonObject): PortableDocument {
            val v = source.deepCopy()
            require(v.number("SchemaVersion") == 7.0) { "Esquema no compatible; no sobrescribir" }
            require(v.text("DocumentType") in setOf("sprocket", "shaft")) { "Tipo de pieza no compatible" }
            identity(v.text("DocumentId"))
            require(v.text("Code").matches(Regex(if (v.text("DocumentType") == "shaft")
                "(?i)(E|EM)-[0-9]{4,9}" else "(?i)(P|PM)-[0-9]{4,9}"))) { "Código no compatible" }
            require(v.text("Code").substringAfter('-').toInt() > 0) { "Numeración no válida" }
            require(v.has("Elements") && v.list("Elements").size() in 1..128) { "Perfil axial no válido" }
            val ids = mutableSetOf<String>()
            for (node in v.list("Elements")) {
                val e = node.asJsonObject
                require(e.text("Id").isNotEmpty() && ids.add(e.text("Id"))) { "Elemento sin ID o repetido" }
                val type = e.text("Type")
                require(type in setOf("body", "crown")) { "Elemento no compatible" }
                require(e.number(if (type == "crown") "Width" else "Length") in Double.MIN_VALUE..100000.0) { "Longitud no válida" }
                if (type == "body") {
                    require(e.text("Section") in setOf("round", "square")) { "Sección no compatible" }
                    require(e.number("Diameter") > 0.0 && e.number("Diameter") <= 100000.0) { "Sección no válida" }
                } else {
                    require(v.text("DocumentType") == "sprocket") { "Un eje no admite coronas" }
                    require(e.text("Family") in setOf("chain", "gear", "mesh")) { "Familia no compatible" }
                    val teeth = e.number("Teeth")
                    require(teeth in 6.0..120.0 && teeth % 1.0 == 0.0) { "Dientes: entre 6 y 120" }
                }
            }
            for (key in listOf("SetScrews", "ExtraHoles", "ShaftKeyways", "Edges", "Grooves")) {
                val items = v.list(key)
                require(items.size() <= 256) { "Demasiados mecanizados" }
                for (item in items) require(item.asJsonObject.text("ElementId") in ids) { "Mecanizado sin elemento: $key" }
            }
            require(v.list("Recesses").size() <= 256) { "Demasiados cajeados" }
            // Full physical validation belongs to the shared/ported machining rules + native CAD.
            // This gate guarantees structure and references only; it never declares a solid valid.
            return PortableDocument(v)
        }
    }
}

/** Pure reservation operation: persist its resulting envelope atomically in the Android repository. */
object MobileNumbering {
    data class Reservation(val code: String, val envelope: JsonObject)
    fun reserve(catalog: JsonObject, documentType: String): Reservation {
        require(documentType in setOf("shaft", "sprocket"))
        require(catalog.number("SchemaVersion") == 7.0)
        val result = catalog.deepCopy()
        val prefix = if (documentType == "shaft") "EM" else "PM"
        val counters = result.getAsJsonObject("ReservedNumbers") ?: JsonObject().also { result.add("ReservedNumbers", it) }
        val reserve = counters.number(prefix)
        require(reserve >= 0 && reserve % 1.0 == 0.0 && reserve <= 999999999)
        val used = result.list("Documents").map { it.asJsonObject.text("Code") }
            .filter { it.startsWith("$prefix-", ignoreCase = true) }
            .map { it.substringAfter('-').toInt() }.maxOrNull() ?: 0
        val next = maxOf(reserve.toInt(), used) + 1
        require(next <= 999999999) { "Numeración agotada" }
        counters.addProperty(prefix, next)
        return Reservation("$prefix-${next.toString().padStart(4, '0')}", result)
    }
    fun duplicate(document: PortableDocument, reservation: Reservation): PortableDocument {
        val json = document.toJson()
        require(reservation.code.startsWith(if (document.documentType == "shaft") "EM-" else "PM-"))
        json.addProperty("DocumentId", UUID.randomUUID().toString().replace("-", ""))
        json.addProperty("Code", reservation.code)
        json.addProperty("UpdatedUtc", Instant.now().toString())
        return PortableDocument.fromJson(json)
    }
}
