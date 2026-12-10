package com.kolopenco.croquizador.core

import com.google.gson.*

object PartWireCodec {
    fun encode(p: JsonObject): String {
        PortableDocument.fromJson(p)
        val elements=p.list("Elements");fun index(id:String)=elements.indexOfFirst { it.asJsonObject.text("Id")==id }.also { require(it>=0) }
        val holes=p.list("ExtraHoles")
        val v5=p.list("Edges").size()>0 || p.list("Grooves").size()>0 || holes.any { val h=it.asJsonObject;h.flag("ThroughWholePart")||h.number("ThreadPitch")>0||h.number("ThreadLength")>0||h.flag("ThreadLeftHand") }
        val v4=holes.any { it.asJsonObject.text("Direction")=="Lateral (radial)" }
        val v2=elements.any { val e=it.asJsonObject;e.flag("FlatEnabled")||e.flag("ExternalThread") }
        val v3=v5||v4||elements.any { val e=it.asJsonObject;e.flag("ExternalThread")&&e.flag("ThreadLeftHand") }
        val version=if(v5)5 else if(v4)4 else if(v3)3 else if(v2)2 else 1
        fun f(b:Boolean)=if(b)1 else 0
        val es=JsonArray()
        for(n in elements) { val e=n.asJsonObject
            val row=if(e.text("Type")=="body") {
                val r=PartModel.arr(0,if(e.text("Section")=="square")1 else 0,e.number("Diameter"),e.number("Length"),e.number("AxialBoreDiameter"))
                if(version>=2) {r.add(f(e.flag("FlatEnabled")));r.add(if(e.flag("FlatEnabled"))e.number("FlatRemaining") else 0.0);r.add(if(e.flag("FlatEnabled"))e.number("FlatAngle") else 0.0);r.add(f(e.flag("ExternalThread")));r.add(if(e.flag("ExternalThread"))e.number("ThreadPitch") else 0.0);r.add(if(e.flag("ExternalThread"))e.text("ThreadKind") else "")}
                if(version>=3)r.add(f(e.flag("ExternalThread")&&e.flag("ThreadLeftHand")));r
            } else when(e.text("Family")) {
                "gear"->PartModel.arr(1,e.number("Module"),e.number("Teeth").toInt(),e.number("Width"),e.number("OuterDiameter"))
                "mesh"->PartModel.arr(2,e.number("Pitch"),e.number("MeshWire"),e.number("MeshPitchDiameter"),e.number("Teeth").toInt(),e.number("Width"),e.number("OuterDiameter"))
                else->PartModel.arr(3,e.text("ChainCode"),e.number("Pitch"),e.number("RollerDiameter"),e.number("Rows",1.0).toInt(),e.number("Teeth").toInt(),e.number("Width"),e.number("OuterDiameter"))
            };es.add(row)
        }
        fun rows(key:String,make:(JsonObject)->JsonArray)=JsonArray().also { a->p.list(key).forEach { a.add(make(it.asJsonObject)) } }
        val screws=rows("SetScrews") { s->PartModel.arr(index(s.text("ElementId")),s.text("Thread"),s.number("Angle"),s.number("LocalAxial")) }
        val hs=rows("ExtraHoles") { h->PartModel.arr(index(h.text("ElementId")),h.text("Kind"),h.text("Size"),h.text("Direction"),h.number("Depth"),h.number("LocalAxial"),h.number("Angle"),h.number("Radius"),h.text("Side")).also { a->if(v5){a.add(f(h.flag("ThroughWholePart")));a.add(h.number("ThreadPitch"));a.add(h.text("ThreadKind","Paso normal"));a.add(f(h.flag("ThreadLeftHand")));a.add(h.number("ThreadLength"))} } }
        val rs=rows("Recesses"){r->PartModel.arr(r.text("Side"),r.number("EntranceDiameter"),r.number("BottomDiameter"),r.number("Depth"))}
        val ks=rows("ShaftKeyways"){k->PartModel.arr(index(k.text("ElementId")),k.number("Width"),k.number("Depth"),k.number("Length"),k.number("LocalAxial"),k.number("Angle"))}
        val root=PartModel.arr(version,if(p.text("DocumentType")=="shaft")1 else 0,p.number("Bore"),f(p.flag("ShaftSingleBore",true)),f(p.flag("Keyway")),f(p.flag("ShaftInternalKeyway")),p.number("KeyWidth"),p.number("KeyDepth"),es,screws,hs,rs,ks)
        if(v5){root.add(rows("Edges"){e->PartModel.arr(index(e.text("ElementId")),e.text("Side"),e.text("Target"),e.text("Kind"),e.number("Size"))});root.add(rows("Grooves"){g->PartModel.arr(index(g.text("ElementId")),g.text("Target"),g.number("LocalAxial"),g.number("Width"),g.number("Depth"))})}
        return GeometryCode.encode(root)
    }
    fun decode(code:String,assignedCode:String):JsonObject {
        val a=GeometryCode.decode(code);val version=a[0].asInt;val p=PartModel.create(if(a[1].asInt==1)"shaft" else "sprocket",assignedCode)
        for((key,i) in listOf("Bore" to 2,"KeyWidth" to 6,"KeyDepth" to 7))p.add(key,a[i].deepCopy())
        for((key,i) in listOf("ShaftSingleBore" to 3,"Keyway" to 4,"ShaftInternalKeyway" to 5))p.addProperty(key,a[i].asInt==1)
        val es=JsonArray()
        for(node in a[8].asJsonArray){val r=node.asJsonArray;val e=if(r[0].asInt==0)PartModel.body() else PartModel.crown()
            fun map(vararg fields:Pair<String,Int>){fields.forEach { (key,i)->e.add(key,r[i].deepCopy()) }}
            when(r[0].asInt){
                0->{e.addProperty("Section",if(r[1].asInt==1)"square" else "round");map("Diameter" to 2,"Length" to 3,"AxialBoreDiameter" to 4);if(version>=2){e.addProperty("FlatEnabled",r[5].asInt==1);map("FlatRemaining" to 6,"FlatAngle" to 7,"ThreadPitch" to 9,"ThreadKind" to 10);e.addProperty("ExternalThread",r[8].asInt==1)};if(version>=3)e.addProperty("ThreadLeftHand",r[11].asInt==1)}
                1->{e.addProperty("Family","gear");map("Module" to 1,"Teeth" to 2,"Width" to 3,"OuterDiameter" to 4)}
                2->{e.addProperty("Family","mesh");map("Pitch" to 1,"MeshWire" to 2,"MeshPitchDiameter" to 3,"Teeth" to 4,"Width" to 5,"OuterDiameter" to 6)}
                3->{map("ChainCode" to 1,"Pitch" to 2,"RollerDiameter" to 3,"Rows" to 4,"Teeth" to 5,"Width" to 6,"OuterDiameter" to 7)}
            };es.add(e)
        };p.add("Elements",es)
        fun list(key:String,i:Int,fields:List<String>,element:Boolean=true){val list=JsonArray();for(node in a[i].asJsonArray){val r=node.asJsonArray;val o=JsonObject();if(element)o.addProperty("ElementId",es[r[0].asInt].asJsonObject.text("Id"));fields.forEachIndexed { at,k->o.add(k,r[at+if(element)1 else 0].deepCopy()) };list.add(o)};p.add(key,list)}
        list("SetScrews",9,listOf("Thread","Angle","LocalAxial"))
        list("ExtraHoles",10,listOf("Kind","Size","Direction","Depth","LocalAxial","Angle","Radius","Side")+if(version==5)listOf("ThroughWholePart","ThreadPitch","ThreadKind","ThreadLeftHand","ThreadLength")else emptyList())
        for(node in p.list("ExtraHoles")){val h=node.asJsonObject;for(key in listOf("ThroughWholePart","ThreadLeftHand"))if(h.has(key))h.addProperty(key,h[key].asInt==1)}
        list("Recesses",11,listOf("Side","EntranceDiameter","BottomDiameter","Depth"),false)
        list("ShaftKeyways",12,listOf("Width","Depth","Length","LocalAxial","Angle"))
        if(version==5){list("Edges",13,listOf("Side","Target","Kind","Size"));list("Grooves",14,listOf("Target","LocalAxial","Width","Depth"))}
        PortableDocument.fromJson(p);return p
    }
}
