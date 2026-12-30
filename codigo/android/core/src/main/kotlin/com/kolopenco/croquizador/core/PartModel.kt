package com.kolopenco.croquizador.core

import com.google.gson.*
import java.util.UUID
import kotlin.math.*

object PartModel {
    fun id() = UUID.randomUUID().toString().replace("-", "")
    fun obj(vararg pairs: Pair<String, Any?>): JsonObject = JsonObject().also { o -> pairs.forEach { (k,v) -> o.add(k, JsonIO.gson.toJsonTree(v)) } }
    fun arr(vararg values: Any?): JsonArray = JsonIO.gson.toJsonTree(values.toList()).asJsonArray
    fun body(): JsonObject = obj("Id" to id(), "Type" to "body", "Family" to "chain", "Label" to "Cuerpo", "Section" to "round", "Diameter" to 40, "Length" to 20, "AxialBoreDiameter" to 0, "FlatEnabled" to false, "ExternalThread" to false)
    fun crown(): JsonObject = obj("Id" to id(), "Type" to "crown", "Family" to "chain", "Label" to "Corona", "Section" to "round", "Teeth" to 20, "Width" to 7.2, "Module" to 2, "ChainCode" to "08B-1", "Pitch" to 12.7, "RollerDiameter" to 8.51, "Rows" to 1, "OuterDiameter" to 0)
    fun create(type: String, code: String): JsonObject = obj("SchemaVersion" to 7, "DocumentId" to id(), "DocumentType" to type, "Code" to code,
        "Name" to "", "Machine" to "", "Position" to "", "Notes" to "", "Bore" to if(type=="shaft") 0 else 25, "ShaftSingleBore" to true, "ShaftInternalKeyway" to false,
        "Keyway" to false, "KeyWidth" to 8, "KeyDepth" to 4, "Tolerance" to "", "Material" to "", "Treatment" to "", "Hardness" to "", "Finish" to "", "PhotoPath" to "",
        "Elements" to if(type=="shaft") arr(body().also { it.addProperty("Diameter",35); it.addProperty("Length",40) },body().also { it.addProperty("Diameter",50); it.addProperty("Length",60) },body().also { it.addProperty("Diameter",30); it.addProperty("Length",35) }) else arr(body().also { it.addProperty("Diameter",45) },crown(),body().also { it.addProperty("Diameter",45); it.addProperty("Length",10) }),
        "SetScrews" to JsonArray(), "ExtraHoles" to JsonArray(), "Recesses" to JsonArray(), "ShaftKeyways" to JsonArray(), "Edges" to JsonArray(), "Grooves" to JsonArray())
    fun length(e: JsonObject) = e.number(if(e.text("Type")=="crown") "Width" else "Length")
    fun total(p: JsonObject) = p.list("Elements").sumOf { length(it.asJsonObject) }
    fun outer(e: JsonObject): Double {
        if(e.text("Type")!="crown") return e.number("Diameter")
        if(e.number("OuterDiameter")>0) return e.number("OuterDiameter")
        val z = e.number("Teeth").coerceAtLeast(6.0)
        if(e.text("Family")=="gear") return e.number("Module")*(z+2)
        if(e.text("Family")=="mesh") return e.number("MeshPitchDiameter",70.0)+2*max(e.number("MeshWire"),1.0)
        val pitch=e.number("Pitch"); val d=pitch/sin(PI/z)
        return d+pitch*(2.25-1.6/z)/2-e.number("RollerDiameter")
    }
    fun bore(p: JsonObject,e: JsonObject) = if(p.text("DocumentType")=="shaft" && !p.flag("ShaftSingleBore",true)) e.number("AxialBoreDiameter") else p.number("Bore")
    fun title(e: JsonObject) = if(e.text("Type")=="crown") {
        (when(e.text("Family")){"gear"->"M${fmt(e.number("Module"))}";"mesh"->"Banda";else->e.text("ChainCode")})+" · Z${e.number("Teeth").toInt()} · ${fmt(length(e))} mm"
    } else (if(e.text("Section")=="square") "□" else "Ø")+fmt(e.number("Diameter"))+" × "+fmt(length(e))+" mm"
    fun fmt(n: Double) = if(n == floor(n)) n.toLong().toString() else "%.3f".format(java.util.Locale.ROOT,n).trimEnd('0').trimEnd('.')
    data class Chain(val code:String,val pitch:Double,val roller:Double,val width:Double,val rows:Int)
    val chains=listOf(Chain("05B-1",8.0,5.0,2.8,1),Chain("05B-2",8.0,5.0,8.3,2),Chain("05B-3",8.0,5.0,13.9,3),Chain("06B-1",9.525,6.35,5.3,1),Chain("06B-2",9.525,6.35,15.4,2),Chain("06B-3",9.525,6.35,25.5,3),Chain("08B-1",12.7,8.51,7.2,1),Chain("08B-2",12.7,8.51,21.0,2),Chain("08B-3",12.7,8.51,34.8,3),Chain("10B-1",15.875,10.16,9.2,1),Chain("10B-2",15.875,10.16,25.6,2),Chain("10B-3",15.875,10.16,42.2,3),Chain("12B-1",19.05,12.07,11.1,1),Chain("12B-2",19.05,12.07,30.3,2),Chain("12B-3",19.05,12.07,49.8,3),Chain("16B-1",25.4,15.88,16.2,1),Chain("16B-2",25.4,15.88,47.7,2),Chain("16B-3",25.4,15.88,79.6,3),Chain("20B-1",31.75,19.05,18.5,1),Chain("20B-2",31.75,19.05,54.6,2),Chain("20B-3",31.75,19.05,91.0,3))
    /** Paso transversal de ISO 606 y ancho de la corona simple. Las mismas cuentas que ChainRows.cs, model.js y solid-engine.js. */
    private val strands=mapOf("05B" to (5.64 to 2.8),"06B" to (10.24 to 5.3),"08B" to (13.92 to 7.2),"10B" to (16.59 to 9.2),"12B" to (19.46 to 11.1),"16B" to (31.88 to 16.2),"20B" to (36.45 to 18.5))
    data class Strands(val count:Int,val width:Double,val step:Double)
    /** Filas de una corona doble o triple: ancho de cada una y distancia entre centros. Nulo si es simple. */
    fun strands(e:JsonObject):Strands?{
        if(e.text("Type")!="crown"||e.text("Family")!="chain")return null;val n=e.number("Rows",1.0).toInt();val (step,simple)=strands[e.text("ChainCode").substringBefore('-')]?:return null;if(n<2)return null
        val total=e.number("Width");val w=(total-(n-1)*step).let{if(it>0&&it<step)it else simple};return Strands(n,w,(total-w)/(n-1))
    }
    fun applyChain(e: JsonObject,c: Chain) { e.addProperty("ChainCode",c.code);e.addProperty("Pitch",c.pitch);e.addProperty("RollerDiameter",c.roller);e.addProperty("Width",c.width);e.addProperty("Rows",c.rows);e.addProperty("OuterDiameter",0) }
    data class Mesh(val pitch:Double,val wire:Double,val outside:Double,val teeth:Int,val primitive:Double,val shaft:String){val title get()="${fmt(pitch)} × ${fmt(wire)} · Z$teeth · Ø${fmt(outside)} · $shaft"}
    val meshes=listOf(Mesh(4.24,.89,31.75,20,27.43,"1/2\""),Mesh(4.24,.89,50.8,34,46.99,"3/4\""),Mesh(4.24,1.27,50.8,34,46.99,"1\""),Mesh(5.64,.89,50.8,25,45.72,"3/4\""),Mesh(5.64,.89,76.2,39,71.12,"3/4\""),Mesh(5.64,1.27,76.2,39,71.12,"1\""),Mesh(6.35,1.27,31.75,13,27.43,"1/2\""),Mesh(6.35,1.27,50.8,22,44.96,"3/4\""),Mesh(6.35,1.27,76.2,35,71.12,"3/4\""),Mesh(6.35,1.27,76.2,35,71.12,"1\""),Mesh(7.26,1.27,31.75,12,27.43,"1/2\""),Mesh(7.26,1.27,31.75,12,27.43,"5/8\""),Mesh(7.26,1.27,31.75,12,27.43,"3/4\""),Mesh(7.26,1.27,50.8,20,45.72,"3/4\""),Mesh(7.26,1.57,50.8,20,45.72,"1\""),Mesh(7.26,1.57,76.2,29,68.58,"3/4\""),Mesh(7.26,1.57,76.2,29,68.58,"1\""),Mesh(12.7,1.83,41.4,8,32.51,"3/4\""),Mesh(12.7,1.83,50.8,11,44.96,"3/4\""),Mesh(12.7,1.83,76.2,17,68.58,"3/4\""),Mesh(12.7,2.34,76.2,17,68.58,"1\""),Mesh(12.7,2.34,107.95,24,97.28,"1\""),Mesh(20.32,2.34,76.2,10,65.53,"3/4\""),Mesh(20.32,2.34,107.95,15,99.31,"1\""))
    /** Hasta la 0.8.2 la tabla daba 8,7 y 14,6 mm para la 05B doble y triple. La pieza guardada no se cambia sola: se avisa. */
    fun oldWidth(e:JsonObject):String? = if(e.text("Type")!="crown"||e.text("Family")!="chain")null else when(e.text("ChainCode") to e.number("Width")){("05B-2" to 8.7)->"8,3";("05B-3" to 14.6)->"13,9";else->null}?.let{"Este ancho venía de una tabla equivocada. Para ${e.text("ChainCode")} pon $it mm."}
    fun applyMesh(e:JsonObject,index:Int){val m=meshes[index];e.addProperty("MeshIndex",index);e.addProperty("Pitch",m.pitch);e.addProperty("MeshWire",m.wire);e.addProperty("OuterDiameter",m.outside);e.addProperty("Teeth",m.teeth);e.addProperty("MeshPitchDiameter",m.primitive);e.addProperty("MeshShaft",m.shaft);e.addProperty("Rows",1)}
    fun unsupported(p: JsonObject): String? {
        if(p.list("Elements").any{val e=it.asJsonObject;e.text("Type") !in setOf("body","crown")||e.text("Type")=="crown"&&e.text("Family") !in setOf("chain","gear","mesh")})return "Geometría de una versión futura; documento protegido."
        return null
    }
    fun validate(p: JsonObject): String? = try {
        PortableDocument.fromJson(p)
        for(node in p.list("Elements")) {
            val e=node.asJsonObject; val inner=bore(p,e); val root=Machining.root(e)*2
            require(inner>=0 && inner<root-0.001) { "El agujero debe quedar dentro del material de ${e.text("Label")}." }
            if(e.text("Type")=="crown")require(outer(e)>root+.001){"El diámetro exterior no puede ser menor que el fondo del dentado"}
            if(e.text("Type")=="crown")require(when(e.text("Family")){"gear"->e.number("Module")>0;"mesh"->e.number("MeshWire")>0&&e.number("MeshPitchDiameter")>0;else->e.number("Pitch")>0&&e.number("RollerDiameter")>0}){"Módulo/paso o banda no válidos"}
        }
        if(p.flag("Keyway")&&p.text("DocumentType")!="shaft") {
            require(p.number("Bore")>0 && p.number("KeyWidth")>0 && p.number("KeyWidth")<p.number("Bore") && p.number("KeyDepth")>0) { "Revisa el agujero y el chavetero interior" }
            require(p.list("Elements").none { Machining.keyOut(p,it.asJsonObject,p.number("Bore"),Machining.root(it.asJsonObject)) }) { "El chavetero interior se sale del material: en una corona no puede llegar al fondo del diente. Reduce su profundidad o el agujero" }
        }
        for(node in p.list("ShaftKeyways")) {
            val k=node.asJsonObject;val e=p.list("Elements").first { it.asJsonObject.text("Id")==k.text("ElementId") }.asJsonObject
            require(e.text("Type")=="body" && e.text("Section")=="round") { "El chavetero exterior necesita un tramo circular" }
            require(k.number("Width")>0 && k.number("Width")<e.number("Diameter") && k.number("Depth")>0 && e.number("Diameter")/2-k.number("Depth")>bore(p,e)/2+.001) { "El chavetero invade el agujero o no tiene material" }
            require(k.number("Length")>=k.number("Width") && k.number("LocalAxial")>=0 && k.number("LocalAxial")+k.number("Length")<=length(e)+.001) { "El chavetero debe quedar dentro del tramo y medir al menos su ancho" }
            require(k.number("Angle").isFinite())
        }
        Machining.validate(p)
    } catch(e:Exception) { e.message ?: "Revisa la geometría" }
    fun mirror(p: JsonObject): JsonObject = Machining.mirror(p)
    /** Same sampled tooth profile as the validated Windows 2D editor, in millimetres. */
    fun toothPoints(e: JsonObject): List<Pair<Double,Double>> {
        val z=e.number("Teeth").toInt().coerceIn(6,120);val gear=e.text("Family")=="gear";val outer=outer(e)/2
        val root=if(gear) max(e.number("Module")*.5,e.number("Module")*(z-2.5)/2) else max(1.0,e.number("Pitch")/sin(PI/z)/2-e.number("RollerDiameter")/2)
        val depth=outer-root;fun smooth(t:Double)=t*t*(3-2*t)
        return (0 until z*24).map { i -> val u=(i%24)/24.0;val q=min(u,1-u)
            val f=if(gear) { if(q<.20) .02*smooth(q/.20) else if(q<.37) .02+.96*smooth((q-.20)/.17) else .98+.02*smooth((q-.37)/.13) }
                else { if(q<.16) .035*smooth(q/.16) else if(q<.39) .035+.90*smooth((q-.16)/.23) else .935+.065*smooth((q-.39)/.11) }
            val r=root+depth*f-if(gear) 0.0 else .012*depth*((q-.5)/.11).pow(2)
            val angle=-PI/2+2*PI*i/(z*24); Pair(cos(angle)*r,sin(angle)*r)
        }
    }
}
