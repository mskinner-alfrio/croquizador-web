package com.kolopenco.croquizador.core

import com.google.gson.JsonArray
import com.google.gson.JsonElement
import java.io.ByteArrayOutputStream
import java.util.Locale
import java.util.zip.Deflater
import java.util.zip.Inflater

/** Windows CEP1…CEP5 wire format. Payload only; physical validity is a separate gate. */
object GeometryCode {
    private const val ALPHABET = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567"
    const val MAX_CHARACTERS = 16000
    const val MAX_JSON_BYTES = 65536

    fun decode(text: String): JsonArray {
        require(text.length <= MAX_CHARACTERS * 2) { "Código demasiado grande" }
        val code = text.filterNot { it.isWhitespace() }.uppercase(Locale.ROOT)
        require(code.length <= MAX_CHARACTERS && code.matches(Regex("CEP[1-5]-[A-Z2-7]+-[0-9A-F]{8}"))) { "Código CEP incompleto o incompatible" }
        val version = code[3].digitToInt()
        val end = code.lastIndexOf('-')
        val compressed = unbase32(code.substring(5, end))
        require(JsonIO.sha(compressed).take(8).uppercase(Locale.ROOT) == code.substring(end + 1)) { "Código dañado: comprobación de integridad" }
        val inflater = Inflater()
        val output = ByteArrayOutputStream()
        try {
            inflater.setInput(compressed)
            val buffer = ByteArray(4096)
            while (!inflater.finished()) {
                val count = inflater.inflate(buffer)
                require(output.size() + count <= MAX_JSON_BYTES) { "Geometría descomprimida demasiado grande" }
                if (count == 0) require(!inflater.needsInput() && !inflater.needsDictionary()) { "Código comprimido incompleto" }
                require(count > 0 || inflater.finished()) { "Código comprimido no válido" }
                output.write(buffer, 0, count)
            }
            require(inflater.remaining == 0) { "Contenido adicional en el código" }
        } finally { inflater.end() }
        val payload = JsonIO.parse(output.toByteArray(), MAX_JSON_BYTES).asJsonArray
        validate(payload)
        require(integer(payload[0]) == version) { "Versión de prefijo/payload incoherente" }
        return payload
    }

    fun encode(payload: JsonArray): String {
        validate(payload)
        val json = JsonIO.bytes(payload)
        require(json.size <= MAX_JSON_BYTES) { "Geometría demasiado grande" }
        val deflater = Deflater(Deflater.BEST_COMPRESSION)
        val output = ByteArrayOutputStream()
        try {
            deflater.setInput(json); deflater.finish()
            val buffer = ByteArray(4096)
            while (!deflater.finished()) {
                val count = deflater.deflate(buffer)
                require(count > 0) { "No se pudo comprimir la geometría" }
                output.write(buffer, 0, count)
            }
        } finally { deflater.end() }
        val compressed = output.toByteArray()
        val result = "CEP${integer(payload[0])}-${base32(compressed)}-${JsonIO.sha(compressed).take(8).uppercase(Locale.ROOT)}"
        require(result.length <= MAX_CHARACTERS) { "Código demasiado grande" }
        return result
    }

    fun validate(root: JsonArray) {
        require(root.size() in setOf(13, 15)) { "Estructura CEP no válida" }
        val version = integer(root[0])
        require(version in 1..5 && root.size() == if (version == 5) 15 else 13) { "Versión CEP no compatible" }
        flag(root[1]); for (i in listOf(3, 4, 5)) flag(root[i])
        for (i in listOf(2, 6, 7)) require(number(root[i]) >= 0) { "Dimensión negativa" }
        val elements = list(root[8], 128)
        require(elements.size() > 0) { "Perfil vacío" }
        for (node in elements) {
            val e = node.asJsonArray
            when (integer(e[0])) {
                0 -> {
                    require(e.size() == if (version >= 3) 12 else if (version == 2) 11 else 5)
                    flag(e[1]); positive(e[2]); positive(e[3]); require(number(e[4]) >= 0)
                    if (version >= 2) { flag(e[5]); number(e[6]); number(e[7]); flag(e[8]); number(e[9]); token(e[10]) }
                    if (version >= 3) flag(e[11])
                }
                1 -> { require(e.size() == 5); positive(e[1]); teeth(e[2]); positive(e[3]); number(e[4]) }
                2 -> { require(e.size() == 7); positive(e[1]); number(e[2]); number(e[3]); teeth(e[4]); positive(e[5]); number(e[6]) }
                3 -> { require(e.size() == 8); token(e[1]); positive(e[2]); positive(e[3]); require(integer(e[4]) in 1..3); teeth(e[5]); positive(e[6]); number(e[7]) }
                else -> error("Familia CEP no compatible")
            }
            require(integer(root[1]) == 0 || integer(e[0]) == 0) { "Un eje no admite coronas" }
        }
        fun element(value: JsonElement) { require(integer(value) in 0 until elements.size()) { "Mecanizado sin elemento" } }
        for (node in list(root[9])) { val a = node.asJsonArray; require(a.size() == 4); element(a[0]); token(a[1]); number(a[2]); number(a[3]) }
        for (node in list(root[10])) {
            val a = node.asJsonArray; require(a.size() == if (version == 5) 14 else 9); element(a[0])
            for (i in listOf(1, 2, 3, 8)) token(a[i]); for (i in 4..7) number(a[i])
            if (version == 5) { flag(a[9]); number(a[10]); token(a[11]); flag(a[12]); number(a[13]) }
        }
        for (node in list(root[11])) { val a = node.asJsonArray; require(a.size() == 4); token(a[0]); for (i in 1..3) number(a[i]) }
        for (node in list(root[12])) { val a = node.asJsonArray; require(a.size() == 6); element(a[0]); for (i in 1..5) number(a[i]) }
        if (version == 5) {
            for (node in list(root[13])) { val a = node.asJsonArray; require(a.size() == 5); element(a[0]); for (i in 1..3) token(a[i]); positive(a[4]) }
            for (node in list(root[14])) { val a = node.asJsonArray; require(a.size() == 5); element(a[0]); token(a[1]); for (i in 2..4) number(a[i]) }
        }
    }
    private fun number(e: JsonElement): Double {
        require(e.isJsonPrimitive && e.asJsonPrimitive.isNumber)
        return e.asDouble.also { require(it.isFinite() && kotlin.math.abs(it) <= 100000) }
    }
    private fun integer(e: JsonElement): Int { val n = number(e); require(n % 1.0 == 0.0); return n.toInt() }
    private fun flag(e: JsonElement) { require(integer(e) in 0..1) }
    private fun positive(e: JsonElement) { require(number(e) > 0.0) }
    private fun teeth(e: JsonElement) { require(integer(e) in 6..120) { "Dientes: entre 6 y 120" } }
    private fun token(e: JsonElement) { require(e.isJsonPrimitive && e.asJsonPrimitive.isString); require(e.asString.length <= 32 && e.asString.none { it.isISOControl() }) }
    private fun list(e: JsonElement, max: Int = 256): JsonArray { require(e.isJsonArray && e.asJsonArray.size() <= max); return e.asJsonArray }
    private fun base32(bytes: ByteArray): String = buildString {
        var bits = 0; var count = 0
        for (byte in bytes) { bits = (bits shl 8) or (byte.toInt() and 255); count += 8
            while (count >= 5) { count -= 5; append(ALPHABET[(bits ushr count) and 31]) }
        }
        if (count > 0) append(ALPHABET[(bits shl (5 - count)) and 31])
    }
    private fun unbase32(text: String): ByteArray {
        val result = ByteArrayOutputStream(); var bits = 0; var count = 0
        for (c in text) { val value = ALPHABET.indexOf(c); require(value >= 0); bits = (bits shl 5) or value; count += 5
            if (count >= 8) { count -= 8; result.write((bits ushr count) and 255) }
        }
        require(count < 5 && (count == 0 || bits and ((1 shl count) - 1) == 0)) { "Base32 incompleto" }
        return result.toByteArray()
    }
}
