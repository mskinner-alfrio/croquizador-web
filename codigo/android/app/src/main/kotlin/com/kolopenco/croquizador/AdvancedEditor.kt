package com.kolopenco.croquizador

import androidx.compose.runtime.*
import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.Alignment
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.google.gson.JsonObject
import com.kolopenco.croquizador.core.*

@OptIn(ExperimentalMaterial3Api::class)
@Composable fun PropertyContent(vm:AppState,p:JsonObject){
    when(vm.propTab){0->ElementOptions(vm,p);1->BoreOptions(vm,p);2->if(p.text("DocumentType")=="shaft")MachiningList(vm,p,"ShaftKeyways","Chaveteros exteriores")else InteriorKey(vm,p);3->MachiningList(vm,p,"SetScrews","Prisioneros");4->MachiningList(vm,p,"ExtraHoles","Taladros y roscas");else->{MachiningList(vm,p,"Edges","Chaflanes y radios");MachiningList(vm,p,"Grooves","Ranuras para circlip")}}
}
@Composable fun ElementOptions(vm:AppState,p:JsonObject){val e=p.list("Elements").firstOrNull{it.asJsonObject.text("Id")==vm.selectedId}?.asJsonObject?:return;val id=e.text("Id");val crown=e.text("Type")=="crown"
    Panel("Elemento · ${e.text("Label")}"){
        if(crown){Choice("Familia",e.text("Family"),listOf("chain" to "Cadena","gear" to "Engranaje por módulo","mesh" to "Banda metálica")){value->vm.change{n->val x=vm.target(n,id);x.addProperty("Family",value);x.addProperty("OuterDiameter",0);if(value=="mesh")PartModel.applyMesh(x,13);vm.discardInputFields(id,setOf("Teeth","OuterDiameter","Module"))}}
            when(e.text("Family")){"chain"->Choice("Cadena",e.text("ChainCode"),PartModel.chains.map{it.code to it.code}){code->vm.change{n->vm.discardInputFields(id,setOf("Width","OuterDiameter"));PartModel.applyChain(vm.target(n,id),PartModel.chains.first{it.code==code})}};"gear"->Numeric(vm,id,e,"Module","Módulo");"mesh"->Choice("Banda normalizada",e.number("MeshIndex").toInt().toString(),PartModel.meshes.mapIndexed{i,m->i.toString() to m.title}){index->vm.change{n->PartModel.applyMesh(vm.target(n,id),index.toInt());vm.discardInputFields(id,setOf("Teeth","OuterDiameter"))}}}
            Row(horizontalArrangement=Arrangement.spacedBy(8.dp)){Numeric(vm,id,e,"Teeth","Dientes · 6 a 120",Modifier.weight(1f));Numeric(vm,id,e,"Width","Ancho corona (mm)",Modifier.weight(1f))};if(e.text("Family")!="mesh")Numeric(vm,id,e,"OuterDiameter","Ø exterior medido · 0 = calculado");Text("Ø exterior ${PartModel.fmt(PartModel.outer(e))} mm",fontSize=12.sp);PartModel.oldWidth(e)?.let{Text(it,fontSize=12.sp,color=MaterialTheme.colorScheme.error)}
        }else{Choice("Sección",e.text("Section"),listOf("round" to "Circular","square" to "Cuadrada")){value->if(value=="square"&&(e.flag("FlatEnabled")||e.flag("ExternalThread")||p.list("ShaftKeyways").any{it.asJsonObject.text("ElementId")==id}))vm.notice="Retira los mecanizados circulares" to "Quita el planificado, rosca exterior o chavetero de este tramo antes de convertirlo en cuadrado."else vm.field(id,"Section",value)};Row(horizontalArrangement=Arrangement.spacedBy(8.dp)){Numeric(vm,id,e,"Diameter",if(e.text("Section")=="square")"Lado (mm)"else"Diámetro (mm)",Modifier.weight(1f));Numeric(vm,id,e,"Length","Longitud (mm)",Modifier.weight(1f))}}
    }
    if(!crown&&p.text("DocumentType")=="shaft"&&e.text("Section")=="round"){
        Panel("Planificado / medialuna"){Tick("Planificado en todo el tramo",e.flag("FlatEnabled")){value->vm.change{n->val o=vm.target(n,id);o.addProperty("FlatEnabled",value);if(value&&(!o.has("FlatRemaining")||o.number("FlatRemaining")<=o.number("Diameter")/2||o.number("FlatRemaining")>=o.number("Diameter")))o.addProperty("FlatRemaining",o.number("Diameter")*.8);if(!o.has("FlatAngle"))o.addProperty("FlatAngle",0)}};if(e.flag("FlatEnabled")){Numeric(vm,id,e,"FlatRemaining","Medida cara plana a lado opuesto (mm)");Numeric(vm,id,e,"FlatAngle","Orientación (°)")}}
        Panel("Rosca exterior"){Tick("Rosca en todo el tramo",e.flag("ExternalThread")){value->vm.change{n->val o=vm.target(n,id);o.addProperty("ExternalThread",value);if(value&&(!o.has("ThreadPitch")||o.number("ThreadPitch")<=0||o.text("ThreadKind") !in setOf("Paso normal","Paso fino","Paso especial"))){o.addProperty("ThreadPitch",MetricThreads.pitch(o.number("Diameter"),"Paso normal")?:1.0);o.addProperty("ThreadKind",if(MetricThreads.pitch(o.number("Diameter"),"Paso normal")==null)"Paso especial"else"Paso normal")}}};if(e.flag("ExternalThread"))ThreadOptions(vm,id,e,e.number("Diameter"),false)}
    }
}
@Composable fun InteriorKey(vm:AppState,p:JsonObject){val field=if(p.text("DocumentType")=="shaft")"ShaftInternalKeyway"else"Keyway";Panel("Chavetero interior del agujero"){
    Tick("Añadir chavetero interior",p.flag(field)){value->vm.change{it.addProperty(field,value);if(!value)vm.discardInputFields("part",setOf("KeyWidth","KeyDepth"))}}
    if(p.flag(field)){Row(horizontalArrangement=Arrangement.spacedBy(8.dp)){Numeric(vm,"part",p,"KeyWidth","Ancho (mm)",Modifier.weight(1f));Numeric(vm,"part",p,"KeyDepth","Profundidad (mm)",Modifier.weight(1f))};Text("El chavetero pertenece al agujero axial; el plano indica ancho, no profundidad.",fontSize=12.sp)}
}}
@Composable fun BoreOptions(vm:AppState,p:JsonObject){val e=p.list("Elements").first{it.asJsonObject.text("Id")==vm.selectedId}.asJsonObject
    Panel("Agujero axial"){
        if(p.text("DocumentType")=="shaft")Tick("Agujero único en todo el eje",p.flag("ShaftSingleBore",true)){value->vm.change{it.addProperty("ShaftSingleBore",value);vm.discardInputFields(null,setOf(if(value)"AxialBoreDiameter"else"Bore"))}}
        if(p.text("DocumentType")=="shaft"&&!p.flag("ShaftSingleBore",true))Numeric(vm,e.text("Id"),e,"AxialBoreDiameter","Ø de este tramo · 0 = macizo")else Numeric(vm,"part",p,"Bore","Ø axial · 0 = macizo")
    };InteriorKey(vm,p);MachiningList(vm,p,"Recesses","Cajeados interiores")
}
@Composable fun ThreadOptions(vm:AppState,prefix:String,o:JsonObject,diameter:Double,internal:Boolean){
    val kind=o.text("ThreadKind","Paso normal")
    Choice("Tipo de paso",kind,listOf("Paso normal","Paso fino","Paso especial").map{it to it}){k->val pitch=MetricThreads.pitch(diameter,k);if(k!="Paso especial"&&pitch==null)vm.notice="Paso no disponible" to "Esa métrica no dispone de ese paso en la tabla. Selecciona otro o paso especial." else vm.change{p->val x=vm.target(p,prefix);x.addProperty("ThreadKind",k);if(pitch!=null){x.addProperty("ThreadPitch",pitch);vm.discardInputFields(prefix,setOf("ThreadPitch"))}}}
    Numeric(vm,prefix,o,"ThreadPitch","Paso (mm) · editar = especial")
    if(kind=="Paso fino"){val pitches=MetricThreads.table[diameter]?.fine.orEmpty();if(pitches.size>1)Choice("Pasos finos disponibles",PartModel.fmt(o.number("ThreadPitch")),pitches.map{PartModel.fmt(it) to PartModel.fmt(it)}){pitch->vm.change{p->val x=vm.target(p,prefix);x.addProperty("ThreadPitch",pitch.toDouble());x.addProperty("ThreadKind","Paso fino");vm.discardInputFields(prefix,setOf("ThreadPitch"))}}}
    Tick("Rosca invertida · izquierda (LH)",o.flag("ThreadLeftHand")){vm.field(prefix,"ThreadLeftHand",it)}
    if(internal)Numeric(vm,prefix,o,"ThreadLength","Longitud roscada (mm) · 0 = profundidad")
    Text("Tabla ISO 262 / DIN 13. Representación convencional: sin hélice de fabricación.",fontSize=11.sp)
}
@Composable fun MachiningList(vm:AppState,p:JsonObject,list:String,title:String){
    Column(verticalArrangement=Arrangement.spacedBy(10.dp)){
        Panel(title,actions={Pill("Añadir",Ico.plus,enabled=!vm.busy&&!vm.readOnly){vm.addMachining(list)}}){
            if(p.list(list).size()==0)Text("Sin elementos. Las posiciones se miden dentro del tramo elegido.",fontSize=12.sp)
            if(list in setOf("SetScrews","ExtraHoles","ShaftKeyways"))Text("0° arriba · 90° derecha · 180° abajo · 270° izquierda. La vista derecha refleja la orientación.",fontSize=12.sp)
        }
        p.list(list).forEachIndexed{index,node->val o=node.asJsonObject;val prefix="mach:$list:$index";val eligible=p.list("Elements").map{it.asJsonObject}.filter{if(list in setOf("SetScrews","ShaftKeyways"))it.text("Type")=="body"&&(list!="ShaftKeyways"||it.text("Section")=="round")else true}
            key(list,index,o.text("ElementId")){Panel("${title.substringBefore(' ')} ${index+1}",actions={Pill("Quitar",Ico.trash,danger=true,enabled=!vm.busy){vm.removeMachining(list,index)}}){
                if(list!="Recesses")Choice("Elemento mecanizado",o.text("ElementId"),eligible.map{it.text("Id") to (it.text("Label")+" · "+PartModel.title(it))}){vm.field(prefix,"ElementId",it)}
                when(list){
                    "Recesses"->{FieldChoice(vm,prefix,o,"Side","Cara",listOf("Izquierda","Derecha"));Row(horizontalArrangement=Arrangement.spacedBy(8.dp)){Numeric(vm,prefix,o,"EntranceDiameter","Ø entrada (mm)",Modifier.weight(1f));Numeric(vm,prefix,o,"BottomDiameter","Ø fondo (mm)",Modifier.weight(1f))};Numeric(vm,prefix,o,"Depth","Profundidad desde la cara (mm)");Text("Entrada = fondo: recto. Distintos: cónico.",fontSize=11.sp)}
                    "SetScrews"->{FieldChoice(vm,prefix,o,"Thread","Rosca",listOf("M4","M5","M6","M8","M10","M12","M16"));Row(horizontalArrangement=Arrangement.spacedBy(8.dp)){Numeric(vm,prefix,o,"Angle","Ángulo (°)",Modifier.weight(1f));Numeric(vm,prefix,o,"LocalAxial","Centro desde inicio (mm)",Modifier.weight(1f))}}
                    "ExtraHoles"->{FieldChoice(vm,prefix,o,"Direction","Entrada",listOf("Cara izquierda","Cara derecha",Machining.RADIAL));FieldChoice(vm,prefix,o,"Kind","Tipo",listOf("Pasante","Ciego","Rosca","Avellanado"));Field(o.text("Size"),{vm.field(prefix,"Size",it)},if(o.text("Kind")=="Rosca")"Métrica · M8, M10…"else"Diámetro · 8, 10…");Numeric(vm,prefix,o,"Angle","Posición angular (°)");if(o.text("Direction")==Machining.RADIAL)Numeric(vm,prefix,o,"LocalAxial","Centro desde inicio del tramo (mm)")else Numeric(vm,prefix,o,"Radius","Radio al eje (mm) · 0 = centrado")
                        if(o.text("Kind")!="Pasante")Numeric(vm,prefix,o,"Depth","Profundidad del taladro (mm)")else if(o.text("Direction")!=Machining.RADIAL)Tick("Pasante por toda la pieza",o.flag("ThroughWholePart")){vm.field(prefix,"ThroughWholePart",it)}
                        if(o.text("Kind")=="Rosca")ThreadOptions(vm,prefix,o,MetricThreads.nominal(o.text("Size")),true)
                    }
                    "ShaftKeyways"->{Row(horizontalArrangement=Arrangement.spacedBy(8.dp)){Numeric(vm,prefix,o,"Width","Ancho (mm)",Modifier.weight(1f));Numeric(vm,prefix,o,"Depth","Profundidad (mm)",Modifier.weight(1f))};Row(horizontalArrangement=Arrangement.spacedBy(8.dp)){Numeric(vm,prefix,o,"Length","Longitud total (mm)",Modifier.weight(1f));Numeric(vm,prefix,o,"LocalAxial","Inicio en el tramo (mm)",Modifier.weight(1f))};Numeric(vm,prefix,o,"Angle","Posición angular (°)");Text("Extremos interiores redondeados; los extremos abiertos llegan a la cara.",fontSize=11.sp)}
                    "Edges"->{FieldChoice(vm,prefix,o,"Side","Cara / hombro",listOf("Izquierda","Derecha"));FieldChoice(vm,prefix,o,"Target","Borde",listOf("Exterior","Interior"));FieldChoice(vm,prefix,o,"Kind","Acabado",listOf("Chaflán","Radio"));Numeric(vm,prefix,o,"Size","Tamaño (mm) · chaflán a 45° / radio R")}
                    "Grooves"->{FieldChoice(vm,prefix,o,"Target","Alojamiento",listOf("Exterior","Interior"));Numeric(vm,prefix,o,"LocalAxial","Inicio dentro del tramo (mm)");Row(horizontalArrangement=Arrangement.spacedBy(8.dp)){Numeric(vm,prefix,o,"Width","Ancho (mm)",Modifier.weight(1f));Numeric(vm,prefix,o,"Depth","Prof. radial (mm)",Modifier.weight(1f))};Text("Medidas manuales: no prescribe un anillo normalizado.",fontSize=11.sp)}
                }
                val err=Machining.itemError(p,list,index);Text(if(err==null)"✓ Posición válida en el modelo axial"else"⚠ $err",color=if(err==null)androidx.compose.ui.graphics.Color(0xFF28705C)else androidx.compose.ui.graphics.Color(0xFFAA303C),fontSize=12.sp,modifier=Modifier.padding(top=8.dp))
            }}
        }
    }
}
@Composable private fun FieldChoice(vm:AppState,prefix:String,o:JsonObject,field:String,label:String,values:List<String>){Choice(label,o.text(field),values.map{it to it}){value->vm.change{p->val x=vm.target(p,prefix);x.addProperty(field,value);if(field=="Kind"||field=="Direction"){if(x.text("Kind")=="Pasante")vm.discardInputFields(prefix,setOf("Depth"));if(x.text("Kind")!="Rosca")vm.discardInputFields(prefix,setOf("ThreadPitch","ThreadLength"));vm.discardInputFields(prefix,setOf(if(x.text("Direction")==Machining.RADIAL)"Radius"else"LocalAxial"));if(x.text("Kind")!="Pasante"||x.text("Direction")==Machining.RADIAL)x.addProperty("ThroughWholePart",false);if(field=="Kind"&&value=="Rosca"){val nominal=MetricThreads.nominal(x.text("Size"));x.addProperty("ThreadPitch",MetricThreads.pitch(nominal,"Paso normal")?:1.0);x.addProperty("ThreadKind",if(MetricThreads.pitch(nominal,"Paso normal")==null)"Paso especial"else"Paso normal")}}}}}
