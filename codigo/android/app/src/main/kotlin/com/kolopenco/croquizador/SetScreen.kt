package com.kolopenco.croquizador

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import com.google.gson.JsonObject
import com.kolopenco.croquizador.core.*
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.io.File
import kotlin.math.roundToInt

private fun plural(n:Int,word:String,many:String=word+"s")="$n ${if(n==1)word else many}"

@Composable fun Sets(vm:AppState,modifier:Modifier) {
    val s=vm.sets;var query by remember{mutableStateOf("")};var deleting by remember{mutableStateOf<Assembly?>(null)}
    Column(modifier.fillMaxWidth().padding(horizontal=14.dp).padding(top=14.dp),verticalArrangement=Arrangement.spacedBy(11.dp)) {
        CatalogTabs(vm,Modifier.widthIn(max=250.dp).takeIf{androidx.compose.ui.platform.LocalConfiguration.current.screenWidthDp>=600}?:Modifier.fillMaxWidth())
        s.loadError?.let{Text("No se pueden leer los conjuntos guardados: $it",color=MarkInk,fontSize=13.sp)}
        SearchBox(query,"Código, nombre, máquina o piñón"){query=it}
        val list=s.items.filter{a->listOf(a.code,a.name,a.machine).plus(a.nodes.map{it.partCode}).any{it.contains(query,true)}}
        Row(verticalAlignment=Alignment.CenterVertically){Text(plural(list.size,"conjunto"),Modifier.weight(1f),fontSize=13.sp,color=Color(0xFF5A748A));Btn("Nuevo conjunto",Ico.plus,Modifier.testTag("add-assembly"),enabled=!vm.busy&&s.loadError==null){s.create()}}
        if(list.isEmpty())Nothing(if(s.items.isEmpty())Ico.gears else Ico.search,if(s.items.isEmpty())"Todavía no hay conjuntos" else "Ningún conjunto coincide",if(s.items.isEmpty())"Crea uno para dibujar cómo van montados los piñones de una máquina." else "Prueba con otra palabra.")
        LazyVerticalGrid(GridCells.Adaptive(320.dp),Modifier.weight(1f),verticalArrangement=Arrangement.spacedBy(12.dp),horizontalArrangement=Arrangement.spacedBy(12.dp),contentPadding=PaddingValues(bottom=18.dp)){items(list.size,key={list[it].documentId}){i->val a=list[i]
            ItemCard(a.code,a.title,a.machine,"${plural(a.nodes.size,"elemento")} · ${plural(a.chains.size,"cadena")}",null,!vm.busy,{s.open(a)},{s.duplicate(a)},{deleting=a},true){SetPreview(vm,a,Modifier.fillMaxSize())}}}
    }
    deleting?.let{a->Ask("Eliminar ${a.code}",{deleting=null},{Btn("Cancelar"){deleting=null};Btn("Eliminar",Ico.trash,look=Look.Danger){deleting=null;s.delete(a)}}){Say("Se eliminará el conjunto"+(if(vm.drive.connected)", también en Google Drive y en tus otros dispositivos" else "")+". Sus piñones siguen en el catálogo.")}}
}

@Composable private fun photoImage(vm:AppState,ref:String?):ImageBitmap? {
    val image by produceState<ImageBitmap?>(null,ref){value=null;value=withContext(Dispatchers.IO){if(ref?.startsWith("photo:")==true)runCatching{loadUpright(File(vm.repository.photoFolder,ref.substring(6)),1600).asImageBitmap()}.getOrNull() else null}}
    return image
}

@Composable fun SetEditor(vm:AppState,modifier:Modifier) {
    val s=vm.sets;val a=s.doc?:return;var picking by remember{mutableStateOf(false)};var area by remember{mutableStateOf(IntSize.Zero)}
    val image=photoImage(vm,a.photo?.path);val aspect=image?.let{it.height.toDouble()/it.width}?:.75;val margin=with(LocalDensity.current){28.dp.toPx()}
    fun frame(){if(area!=IntSize.Zero)s.view=fit(bounds(a,s.resolve,a.photo?.takeIf{it.visible}?.let{visible(it,aspect)}),area.width.toFloat(),area.height.toFloat(),margin)}
    fun center():P2{val v=s.view?:return P2(0.0,0.0);return P2(((area.width/2f-v.origin.x)/v.zoom).toDouble(),((area.height/2f-v.origin.y)/v.zoom).toDouble())}
    val choosePhoto=rememberLauncherForActivityResult(ActivityResultContracts.GetContent()){uri->if(uri!=null)s.photo(uri,center(),s.view?.let{area.width*.9/it.zoom}?:400.0)}
    val savePdf=rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/pdf")){uri->if(uri!=null)s.exportPdf(uri)else s.pdfRequest=null}
    var pdf by remember{mutableStateOf(false)};var pdfPhoto by remember{mutableStateOf(true)};var pdfMotion by remember{mutableStateOf(true)}
    // Encuadra al abrir, cuando ya se sabe el tamaño del lienzo y, si lleva foto, su proporción.
    LaunchedEffect(a.documentId,area,image!=null){if(s.view==null&&(a.photo==null||image!=null))frame()}
    Column(modifier.fillMaxWidth()) {
        Row(Modifier.fillMaxWidth().background(Color.White).horizontalScroll(rememberScrollState()).padding(horizontal=10.dp,vertical=8.dp),horizontalArrangement=Arrangement.spacedBy(9.dp),verticalAlignment=Alignment.CenterVertically) {
            @Composable fun tool(text:String,icon:ImageVector,enabled:Boolean=true,tag:String="",look:Look=Look.Plain,action:()->Unit)=Btn(text,icon,Modifier.testTag(tag),look,enabled&&!vm.busy,action)
            val chain=s.chain
            if(chain!=null){tool("Terminar cadena",Ico.check,chain.stops.size>=2,"chain-done",Look.Primary){s.finishChain()};tool("Deshacer",Ico.undo,s.canUndo){s.undo()};tool("Cancelar",Ico.close){s.cancelChain()}}
            else{tool("Piñón",Ico.plus,tag="set-add-part"){picking=true};tool("Tensor",Ico.idler,tag="set-add-idler"){s.addIdler(center())};tool("Cadena",Ico.chain,a.nodes.size>=2,"set-add-chain"){s.startChain()}
                tool("Deshacer",Ico.undo,s.canUndo,"set-undo"){s.undo()};tool("Foto",Ico.photo,tag="set-photo"){if(a.photo==null)choosePhoto.launch("image/*")else{s.selected=null;s.photoMode=!s.photoMode}};tool("Encuadrar",Ico.fit){frame()};tool("PDF",Ico.pdf,a.nodes.isNotEmpty(),"set-pdf"){pdf=true}}
        }
        BoxWithConstraints(Modifier.weight(1f).fillMaxWidth()) {
            val low=maxHeight*.4f
            if(maxWidth>=600.dp)Row(Modifier.fillMaxSize()){SetCanvas(vm,a,image,aspect,Modifier.weight(1.5f).fillMaxHeight().onSizeChanged{area=it});SetPanel(vm,a,Modifier.weight(1f).fillMaxHeight()){choosePhoto.launch("image/*")}}
            else Column(Modifier.fillMaxSize()){SetCanvas(vm,a,image,aspect,Modifier.weight(1f).fillMaxWidth().onSizeChanged{area=it});HorizontalDivider(color=Color(0xFFD1E1EE));SetPanel(vm,a,Modifier.fillMaxWidth().height(low)){choosePhoto.launch("image/*")}}
        }
    }
    if(pdf)Ask("PDF del conjunto",{pdf=false},{Btn("Cancelar"){pdf=false};Btn("Generar",Ico.pdf,look=Look.Primary){pdf=false;s.pdfRequest=Triple(a,a.photo!=null&&pdfPhoto,pdfMotion);savePdf.launch("${a.code}.pdf")}}) {
        Say("Una hoja A4 a escala con el croquis, las piezas y las cadenas.");Spacer(Modifier.height(8.dp))
        if(a.photo!=null)Tick("Con la foto de la máquina",pdfPhoto){pdfPhoto=it}
        if(s.motion!=null)Tick("Con el sentido de giro y las velocidades",pdfMotion){pdfMotion=it}
    }
    if(picking)PartPicker(vm,{picking=false}){picking=false;s.addPart(it,center())}
    s.crownChoice?.let{(n,crowns)->Ask("¿Por qué corona pasa la cadena?",{s.crownChoice=null},{Btn("Cancelar"){s.crownChoice=null}}){val all=AssemblyMath.crowns(s.resolve(n));for(c in crowns){val i=all.indexOf(c)
        Btn("Z${c.number("Teeth").toInt()} · ${c.text("ChainCode")} · ${AssemblyMath.crownPlace(i,all.size,n.flipped)}",modifier=Modifier.fillMaxWidth().padding(vertical=4.dp)){s.addStop(n.id,c.text("Id"))}}}}
}

@Composable private fun PartPicker(vm:AppState,dismiss:()->Unit,choose:(JsonObject)->Unit) {
    var query by remember{mutableStateOf("")};val list=vm.documents.filter{p->p.text("DocumentType")!="shaft"&&listOf("Code","Name","Machine","Position").any{p.text(it).contains(query,true)}}
    Ask("Añadir piñón",dismiss,{Btn("Cerrar",onClick=dismiss)}){SearchBox(query,"Código, nombre o máquina"){query=it}
        if(list.isEmpty())Text(if(vm.documents.none{it.text("DocumentType")!="shaft"})"Todavía no hay piñones en el catálogo." else "Ninguno coincide.",Modifier.padding(top=14.dp),fontSize=14.sp,color=Color(0xFF5A748A))
        LazyColumn(Modifier.padding(top=8.dp).heightIn(max=400.dp)){items(list.size,key={list[it].text("DocumentId")}){i->val p=list[i];Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(11.dp)).clickable{choose(p)}.padding(horizontal=6.dp,vertical=9.dp).testTag("pick-${p.text("Code")}"),verticalAlignment=Alignment.CenterVertically){
            AssemblyMath.crowns(p).maxByOrNull{PartModel.outer(it)}?.let{Miniature(it,Modifier.size(42.dp))}
            Column(Modifier.padding(start=10.dp)){Text("${p.text("Code")} · ${p.text("Name").ifBlank{"Sin nombre"}}",fontWeight=FontWeight.SemiBold,maxLines=1,overflow=TextOverflow.Ellipsis);Text(AssemblyMath.describe(p),fontSize=12.sp,color=Color(0xFF5A748A))}}}}}
}

@Composable private fun Mark(n:Int,drive:Boolean){val ink=if(drive)DriveInk else MarkInk;Box(Modifier.size(26.dp).border(1.5.dp,ink,CircleShape),contentAlignment=Alignment.Center){Text("$n",fontSize=12.sp,lineHeight=14.sp,fontWeight=FontWeight.Bold,color=ink)}}
@Composable private fun Title(t:String,modifier:Modifier=Modifier)=Text(t,modifier,fontWeight=FontWeight.Bold,fontSize=16.sp,maxLines=2,overflow=TextOverflow.Ellipsis)
@Composable private fun Hint(t:String)=Text(t,fontSize=12.sp,lineHeight=16.sp,color=Navy.copy(alpha=.7f))
private fun label(s:SetState,n:AsmNode)=if(!n.isPart)"${n.label.ifBlank{"Tensor"}} Ø${PartModel.fmt(n.diameter)}" else s.resolve(n)?.let{"${it.text("Code")} · ${it.text("Name").ifBlank{AssemblyMath.describe(it)}}"}?:"${n.partCode} · no está en el catálogo"

@Composable private fun SetPanel(vm:AppState,a:Assembly,modifier:Modifier,choosePhoto:()->Unit) {
    val s=vm.sets;val n=s.node;val motion=s.motion;val scroll=rememberScrollState();val chain=s.chain;val photo=a.photo
    LaunchedEffect(s.selected,s.photoMode,s.photoTool,chain!=null){scroll.scrollTo(0)}
    Column(modifier.background(Color.White).verticalScroll(scroll).padding(12.dp),verticalArrangement=Arrangement.spacedBy(9.dp)) {
        motion?.problem?.let{Text(it,Modifier.fillMaxWidth().background(Color(0xFFFFEBEB),RoundedCornerShape(8.dp)).padding(10.dp),fontSize=13.sp,color=Color(0xFF962B38))}
        if(chain!=null) {
            Title(if(chain.id==null)"Cadena nueva" else "Editar cadena")
            Text(if(chain.stops.isEmpty())"Ninguna rueda todavía" else chain.stops.mapNotNull{a.node(it.nodeId)?.mark}.joinToString(" → "),fontSize=18.sp,fontWeight=FontWeight.SemiBold,color=Blue)
            Hint("Toca las ruedas en el orden en que las recorre la cadena. Para cerrarla, toca otra vez la primera o pulsa «Terminar cadena». Si tocas otra que ya está, la quitas.")
        } else if(s.photoMode&&photo!=null&&s.photoTool=="crop") {
            Row(verticalAlignment=Alignment.CenterVertically){Title("Recortar la foto",Modifier.weight(1f));Pill("Listo",Ico.check){s.tool("")}}
            Hint("Arrastra las esquinas. La foto original no se toca: puedes volver a verla entera cuando quieras.")
            Btn("Foto entera",Ico.photo,enabled=photo.cropW<1||photo.cropH<1){s.photo("recorte"){it.copy(cropX=0.0,cropY=0.0,cropW=1.0,cropH=1.0)};s.endGesture()}
        } else if(s.photoMode&&photo!=null&&s.photoTool=="scale") {
            Row(verticalAlignment=Alignment.CenterVertically){Title("Escala con una medida",Modifier.weight(1f));Pill("Cancelar",Ico.close){s.tool("")}}
            val length=s.scaleLength();var raw by remember{mutableStateOf("")};val mm=raw.replace(",",".").toDoubleOrNull()?.takeIf{it in 1.0..20000.0}
            Hint(when(s.scalePoints.size){0->"Toca en la foto el primer punto de algo que hayas medido. Con dos dedos acercas el plano para afinar.";1->"Toca el segundo punto.";else->"Escribe cuánto hay de verdad entre los dos puntos. Puedes arrastrarlos para afinar."})
            if(length!=null){Field(raw,{raw=it},"Medida real (mm)",Modifier.testTag("set-scale"),error=raw.isNotBlank()&&mm==null,hint="Ahora mide ${PartModel.fmt((length*10).roundToInt()/10.0)} mm",keyboard=KeyboardOptions(keyboardType=KeyboardType.Decimal))
                Btn("Aplicar escala",Ico.check,look=Look.Primary,enabled=mm!=null){mm?.let{s.applyScale(it)}}}
        } else if(s.photoMode&&photo!=null) {
            Row(verticalAlignment=Alignment.CenterVertically){Title("Foto de fondo",Modifier.weight(1f));Pill("Listo",Ico.check){s.photoMode=false}}
            Hint("Con un dedo mueves la foto; con dos, la agrandas o la encoges.")
            Row(horizontalArrangement=Arrangement.spacedBy(8.dp)){Btn("Escala",Ico.ruler,enabled=photo.visible){s.tool("scale")};Btn("Recortar",Ico.crop,enabled=photo.visible){s.tool("crop")}}
            Text("Opacidad ${(photo.opacity*100).roundToInt()} %",fontSize=13.sp);SlideBar(photo.opacity.toFloat(),.05f..1f,{s.endGesture()}){v->s.photo("opacidad"){it.copy(opacity=(v*100).roundToInt()/100.0)}}
            Row(Modifier.horizontalScroll(rememberScrollState()),horizontalArrangement=Arrangement.spacedBy(8.dp)){Btn(if(photo.visible)"Ocultar" else "Mostrar",Ico.eye){s.photo("ver"){it.copy(visible=!it.visible)};s.endGesture()};Btn("Cambiar",Ico.photo,onClick=choosePhoto);Btn("Quitar",Ico.trash,look=Look.Danger){s.removePhoto()}}
        } else if(n!=null) {
            val part=if(n.isPart)s.resolve(n) else null;val m=motion?.nodes?.get(n.id);val drive=a.drive?.nodeId==n.id
            Row(verticalAlignment=Alignment.CenterVertically){Mark(n.mark,drive);Title(label(s,n),Modifier.weight(1f).padding(start=8.dp));Pill("Listo",Ico.check){s.selected=null}}
            if(m!=null)Row(verticalAlignment=Alignment.CenterVertically){TurnIcon(m.clockwise,Modifier.size(20.dp));Spacer(Modifier.width(6.dp));val way=if(m.clockwise)"a derechas" else "a izquierdas"
                Text(if(drive)"Tracción · gira $way" else "${m.full} de la tracción${if(m.exact)"" else " (aproximada)"} · $way",fontSize=15.sp,fontWeight=FontWeight.SemiBold,color=DriveInk)}
            if(part!=null) {
                val crowns=AssemblyMath.crowns(part).size;if(part.text("Name").isNotBlank()||crowns>1||n.flipped)Text(AssemblyMath.describe(part,n.flipped),fontSize=13.sp)
                Row(Modifier.horizontalScroll(rememberScrollState()),horizontalArrangement=Arrangement.spacedBy(8.dp)){Btn(if(n.flipped)"Volver a su cara" else "Dar la vuelta",Ico.turnOver,Modifier.testTag("set-turn-over")){s.turnOver(n.id)};Btn("Abrir ficha",Ico.edit){s.openPart(part)}}
                if(drive)Row(Modifier.horizontalScroll(rememberScrollState()),horizontalArrangement=Arrangement.spacedBy(8.dp)){Btn("Invertir giro",Ico.turn,Modifier.testTag("set-flip"),Look.Motor){s.flip()};Btn("Quitar tracción",Ico.close){s.drive(n.id)}}
                else Btn("Marcar como tracción (motor)",Ico.power,Modifier.testTag("set-drive")){s.drive(n.id)}
            }
            if(!n.isPart)key(n.id) {
                var raw by remember{mutableStateOf(PartModel.fmt(n.diameter))};fun value(t:String)=t.replace(',','.').toDoubleOrNull()?.takeIf{it in 5.0..2000.0}
                Field(raw,{t->raw=t;value(t)?.let{d->s.edit("diámetro ${n.id}"){q->q.node(n.id)?.let{q.with(it.copy(diameter=d))}?:q}}},"Diámetro (mm)",error=value(raw)==null,keyboard=KeyboardOptions(keyboardType=KeyboardType.Decimal))
                Field(n.material,{v->s.edit("material ${n.id}"){q->q.node(n.id)?.let{q.with(it.copy(material=v.take(60)))}?:q}},"Material · opcional")
            }
            for(c in a.chains){val stop=c.stops.firstOrNull{it.nodeId==n.id}?:continue;Choice("Lado de la cadena ${c.name}",stop.side,listOf("" to "Automático","out" to "Por fuera","in" to "Por dentro"),onChoose={s.side(c.id,n.id,it)})}
            Hint("Arrastra la rueda o su marca numerada para moverlas.")
            Pill("Quitar del conjunto",Ico.trash,danger=true){s.remove(n.id)}
        } else {
            if(a.nodes.isEmpty())Hint("Añade piñones del catálogo y colócalos. Después, toca uno para ver sus opciones.")
            else {
                Title(if(motion==null)"Piezas" else "Giro y velocidades")
                if(motion==null)Hint("Toca un piñón y márcalo como tracción para ver hacia dónde gira cada uno y a qué velocidad.")
                Column{for(e in a.nodes.sortedBy{it.mark}){val m=motion?.nodes?.get(e.id);val drive=e.id==a.drive?.nodeId
                    Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(8.dp)).clickable{s.selected=e.id}.padding(vertical=6.dp),verticalAlignment=Alignment.CenterVertically){Mark(e.mark,drive);Text(label(s,e),Modifier.weight(1f).padding(horizontal=8.dp),fontSize=14.sp,maxLines=1,overflow=TextOverflow.Ellipsis)
                        if(m!=null){TurnIcon(m.clockwise,Modifier.size(16.dp));Spacer(Modifier.width(4.dp))}
                        Text(if(motion==null)"" else if(m==null)"sin conectar" else if(drive)"tracción" else m.full,fontSize=13.sp,color=if(m==null)Navy.copy(alpha=.6f) else DriveInk,fontWeight=FontWeight.SemiBold)}}}
            }
            if(a.chains.isNotEmpty()) {
                Title("Cadenas")
                for(c in a.chains){val l=s.layouts.firstOrNull{it.first.id==c.id}?.second
                    Row(Modifier.fillMaxWidth(),verticalAlignment=Alignment.CenterVertically){Box(Modifier.size(width=20.dp,height=5.dp).background(chainColor(c.color)))
                        Column(Modifier.weight(1f).padding(start=8.dp)){Text("${c.name}${l?.standard?.takeIf{it.isNotBlank()}?.let{" · $it"}?:""} · ${c.stops.mapNotNull{a.node(it.nodeId)?.mark}.joinToString("–")}",fontSize=14.sp,fontWeight=FontWeight.SemiBold);if(l!=null)Text("${l.length.roundToInt()} mm${if(l.links>0)" · ${l.links} eslabones" else ""}",fontSize=12.sp)}
                        Pill("Editar",Ico.edit){s.startChain(c)};Spacer(Modifier.width(7.dp));Pill("",Ico.trash,Modifier.semantics{contentDescription="Quitar cadena ${c.name}"},danger=true){s.removeChain(c.id)}}}
            }
            Title("Ficha")
            Field(a.name,{v->s.edit("nombre"){it.copy(name=v)}},"Nombre",Modifier.testTag("set-name"))
            Field(a.machine,{v->s.edit("máquina"){it.copy(machine=v)}},"Máquina")
            Field(a.notes,{v->s.edit("notas"){it.copy(notes=v)}},"Observaciones",lines=4)
        }
    }
}
