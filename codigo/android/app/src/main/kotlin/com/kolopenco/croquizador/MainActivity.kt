package com.kolopenco.croquizador

import android.os.Bundle
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.SystemBarStyle
import androidx.activity.enableEdgeToEdge
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.Alignment
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import kotlinx.coroutines.launch
import androidx.compose.animation.Crossfade
import androidx.compose.animation.core.spring
import androidx.compose.animation.core.tween
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.material3.*
import androidx.lifecycle.viewmodel.compose.viewModel
import com.google.gson.JsonObject
import com.kolopenco.croquizador.core.*

val Navy=Color(0xFF194E77)
val Blue=Color(0xFF1783CD)
val Pale=Color(0xFFEDF4F8)

class MainActivity:ComponentActivity() {
    private var appState:AppState?=null
    override fun onCreate(savedInstanceState:Bundle?) { super.onCreate(savedInstanceState);enableEdgeToEdge(SystemBarStyle.dark(android.graphics.Color.TRANSPARENT),SystemBarStyle.light(android.graphics.Color.TRANSPARENT,android.graphics.Color.TRANSPARENT));setContent {
        val vm:AppState=viewModel();appState=vm
        MaterialTheme(colorScheme=lightColorScheme(primary=Blue,secondary=Navy,background=Pale,surface=Color.White,surfaceVariant=Color(0xFFDCE8F1),onSurface=Ink)) { CompositionLocalProvider(LocalContentColor provides Ink){App(vm,this)} }
    } }
    override fun onStart(){super.onStart();appState?.drive?.resumed()}
    override fun onStop(){appState?.flushDraft();appState?.drive?.left();super.onStop()}
}

@Composable fun App(vm:AppState,activity:MainActivity) {
    var overflow by remember { mutableStateOf(false) }
    var importCode by remember { mutableStateOf(false) }
    var codeText by remember { mutableStateOf("") }
    var importArchive by remember { mutableStateOf<android.net.Uri?>(null) }
    var show3D by remember { mutableStateOf(false) }
    val savePdf=rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/pdf")){uri->if(uri!=null)vm.exportPdf(uri)else vm.pdfSnapshot=null}
    val openArchive=rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()){ uri->importArchive=uri }
    val saveArchive=rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/octet-stream")){ uri->if(uri!=null)vm.exportCatalog(uri) }
    val photo=rememberLauncherForActivityResult(ActivityResultContracts.GetContent()){ uri->if(uri!=null)vm.photo(uri) }
    val context=LocalContext.current
    fun pdf(){if(vm.preparePdf())savePdf.launch("${vm.document?.text("Code")?:"pieza"}.pdf")}
    fun bring(){openArchive.launch(arrayOf("*/*"))}
    fun send(){saveArchive.launch("Croquizador-Android.cecatalogo")}
    LaunchedEffect(vm.exitRequested){if(vm.exitRequested)activity.finish()}
    BackHandler { if(vm.page=="set"){val s=vm.sets;if(s.chain!=null)s.cancelChain()else if(s.photoTool.isNotEmpty())s.tool("") else if(s.photoMode)s.photoMode=false else if(s.selected!=null)s.selected=null else vm.requestPage("sets")}else if(vm.page=="editor"&&vm.sheetOpen)vm.sheetOpen=false else if(vm.page=="editor"&&vm.editorTab==2)vm.editorTab=0 else if(vm.page=="editor"&&vm.returnSet!=null)vm.requestPage("set:${vm.returnSet}") else if(vm.page=="home")vm.requestPage("exit")else vm.requestPage("home") }
    val narrow=LocalConfiguration.current.screenWidthDp<600
    Column(Modifier.fillMaxSize().background(Pale)) {
        Box(Modifier.fillMaxWidth().background(Navy).windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Top+WindowInsetsSides.Horizontal))) {
            Row(Modifier.fillMaxWidth().padding(horizontal=12.dp,vertical=10.dp),horizontalArrangement=Arrangement.spacedBy(8.dp),verticalAlignment=Alignment.CenterVertically) {
                if(vm.page=="editor"&&vm.returnSet!=null)Glass(if(narrow)"" else "Conjunto",Ico.back,"Volver al conjunto",enabled=!vm.busy){vm.requestPage("set:${vm.returnSet}")}
                else if(vm.page!="home")Glass("",Ico.home,"Inicio",enabled=!vm.busy){vm.requestPage("home")}
                else AppMark(42.dp)
                val (title,under)=when(vm.page){
                    "editor"->(vm.document?.text("Code")?:"") to (vm.document?.text("Name")?.ifBlank{null}?:if(vm.document?.text("DocumentType")=="shaft")"Eje de máquina" else "Piñón")
                    "set"->(vm.sets.doc?.code?:"") to (vm.sets.doc?.name?.ifBlank{null}?:"Conjunto de piñones")
                    "catalog","sets"->"Catálogo" to "Guardado en este móvil"
                    else->(if(narrow)"Croquizador" else "Croquizador de Ejes y Piñones") to "Creado por Kolopenco · V${BuildConfig.VERSION_NAME}"
                }
                Column(Modifier.weight(1f).padding(start=3.dp)){Text(title,color=Color.White,fontWeight=FontWeight.Bold,fontSize=20.sp,lineHeight=24.sp,maxLines=1,overflow=TextOverflow.Ellipsis);Text(under,color=Color(0xFFD6E8F5),fontSize=12.sp,lineHeight=16.sp,maxLines=1,overflow=TextOverflow.Ellipsis)}
                if(vm.page=="editor")Glass("Guardar",Ico.save,solid=true,enabled=!vm.busy&&!vm.readOnly&&vm.validation==null){vm.save()}
                else if(vm.page=="set")Glass("Guardar",Ico.save,solid=true,enabled=!vm.busy&&vm.sets.chain==null){vm.saveSet()}
                else{if(BuildConfig.DRIVE)Glass(if(narrow)"" else "Google Drive",Ico.cloud,"Google Drive"){vm.drive.dialog=true};if(vm.page=="home"&&!narrow)Glass("Abrir catálogo",Ico.book,enabled=!vm.busy){vm.requestPage("catalog")}}
                Box { Glass("",Ico.more,"Más opciones",enabled=!vm.busy){overflow=true}
                    SoftMenu(overflow,{overflow=false},end=true) {
                        fun close(){overflow=false}
                        if(vm.page=="editor") {
                            MenuRow("Vista 3D",Ico.cube,vm.can3D){close();show3D=true}
                            MenuRow("Generar PDF",Ico.pdf,vm.cadReady){close();pdf()}
                            MenuRow("Invertir pieza",Ico.mirror,!vm.readOnly&&vm.invalidInputs.isEmpty()){close();vm.mirror()}
                            MenuRow("Copiar código de pieza",Ico.copy){close();try{val code=vm.geometryCode();(context.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager).setPrimaryClip(ClipData.newPlainText("Geometría CEP",code));vm.notice="Código copiado" to "Incluye solo la geometría. Puedes pegarlo en Windows."}catch(e:Exception){vm.notice="Revisa la pieza" to (e.message ?: "Error de geometría")}}
                            MenuGap()
                        }
                        if(vm.page!="catalog")MenuRow("Catálogo",Ico.book){close();vm.requestPage("catalog")}
                        if(vm.page!="sets")MenuRow("Conjuntos de piñones",Ico.gears,ink=Purple,fill=PurpleFill){close();vm.requestPage("sets")}
                        if(BuildConfig.DRIVE)MenuRow("Google Drive",Ico.cloud){close();vm.drive.dialog=true}
                        MenuGap()
                        MenuRow("Importar con código",Ico.code){close();if(vm.dirty)vm.notice="Guarda o descarta primero" to "Vuelve a Inicio para guardar o descartar la pieza antes de importar otra." else {codeText="";importCode=true}}
                        if(vm.page!="editor"&&vm.page!="set"){MenuRow("Importar catálogo",Ico.down){close();bring()};MenuRow("Exportar catálogo",Ico.up){close();send()}}
                        MenuGap()
                        MenuRow("Acerca de",Ico.info){close();vm.notice="Croquizador · Android ${BuildConfig.VERSION_NAME}" to "Creado por Kolopenco.\n\nEjes, piñones y mecanizados, motor Open CASCADE offline, visor del sólido y PDF vectorial A4 con cuatro vistas. Roscas indicadas convencionalmente, sin hélice de fabricación.\n\nFunciona sin Internet y sin cuotas"+(if(BuildConfig.DRIVE)"; solo usa la red si conectas Google Drive. Si no lo conectas, exporta" else ". Exporta")+" el catálogo antes de desinstalar."}
                        MenuRow("Licencias",Ico.sheet){close();vm.notice="Licencias de las bibliotecas" to context.assets.open("licenses/NOTICE.txt").bufferedReader().use{it.readText()}+"\n\n"+context.assets.open("licenses/Apache-2.0.txt").bufferedReader().use{it.readText()}}
                    }
                }
            }
            // Va encima de la cabecera: al aparecer no empuja la pantalla hacia abajo.
            if(vm.busy)LinearProgressIndicator(Modifier.fillMaxWidth().height(3.dp).align(Alignment.BottomCenter),color=Color.White,trackColor=Color.White.copy(alpha=.2f))
        }
        Column(Modifier.weight(1f).fillMaxWidth().windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Bottom+WindowInsetsSides.Horizontal))) {
            if(vm.page=="editor")Row(Modifier.fillMaxWidth().background(Color.White).padding(horizontal=10.dp,vertical=8.dp),horizontalArrangement=Arrangement.spacedBy(9.dp),verticalAlignment=Alignment.CenterVertically){
                Btn(if(narrow)"3D" else "Vista 3D",Ico.cube,enabled=vm.can3D){show3D=true}
                Btn(if(narrow)"PDF" else "Generar PDF",Ico.pdf,enabled=vm.cadReady){pdf()}
                Spacer(Modifier.weight(1f));run{val ficha=vm.editorTab==2;Btn(if(!ficha)"Ficha" else if(narrow)"Croquis" else "Medidas",if(ficha)Ico.edit else Ico.sheet,Modifier.testTag("toggle-ficha")){vm.sheetOpen=false;vm.editorTab=if(ficha)0 else 2}}
            }
            when(vm.page){"home"->Home(vm,Modifier.weight(1f));"catalog"->Catalog(vm,Modifier.weight(1f),::bring,::send);"sets"->Sets(vm,Modifier.weight(1f));"set"->SetEditor(vm,Modifier.weight(1f));"editor"->Editor(vm,Modifier.weight(1f),{photo.launch("image/*")})}
        }
    }
    CadHost(vm,show3D)
    DriveDialogs(vm)
    if(show3D)Dialog(onDismissRequest={show3D=false},properties=DialogProperties(usePlatformDefaultWidth=false)){Surface(Modifier.fillMaxSize(),color=Pale){Column(Modifier.fillMaxSize().windowInsetsPadding(WindowInsets.safeDrawing)){Row(Modifier.fillMaxWidth().background(Navy).padding(horizontal=12.dp,vertical=10.dp),verticalAlignment=Alignment.CenterVertically){Column(Modifier.weight(1f)){Text("Vista 3D",color=Color.White,fontWeight=FontWeight.Bold,fontSize=20.sp,lineHeight=24.sp);Text(vm.document?.text("Code")?:"",color=Color(0xFFD6E8F5),fontSize=12.sp,lineHeight=16.sp)};Glass("Cerrar",Ico.close){show3D=false}};if(vm.solidReady)SolidViewer(vm.cadMesh!!,Modifier.weight(1f)) else Column(Modifier.weight(1f).fillMaxWidth(),verticalArrangement=Arrangement.Center,horizontalAlignment=Alignment.CenterHorizontally){if(vm.cadError==null)CircularProgressIndicator();Text(vm.cadError?:vm.cadProgress.ifBlank{"Preparando el sólido 3D…"},Modifier.padding(16.dp),fontSize=14.sp,color=if(vm.cadError!=null)Danger else Navy)}}}}
    vm.notice?.let { (title,body)->Notice(title,body,{vm.notice=null}) }
    if(vm.leaveTarget!=null)Ask("Cambios sin guardar",{vm.leaveTarget=null},{Btn("Cancelar"){vm.leaveTarget=null};Btn("Descartar",look=Look.Danger,enabled=!vm.busy){vm.answerLeave(false)};Btn("Guardar y continuar",look=Look.Primary,enabled=!vm.busy&&!vm.readOnly&&vm.validation==null){vm.answerLeave(true)}}){Say("¿Quieres guardar los cambios de ${vm.document?.text("Code")?:vm.sets.doc?.code}? Salir no los guarda automáticamente.")}
    if(vm.restoreAvailable)Ask("Hay un borrador pendiente",{},{Btn("Descartar borrador",look=Look.Danger){vm.restoreDraft(false)};Btn("Recuperar",look=Look.Primary){vm.restoreDraft(true)}}){Say("La última pieza tenía cambios sin guardar. ¿Quieres recuperarla?")}
    if(!vm.restoreAvailable&&vm.page!="editor")vm.sets.restorable?.let { d->Ask("Hay un conjunto sin guardar",{},{Btn("Descartar borrador",look=Look.Danger,enabled=!vm.busy){vm.sets.answerRestore(false)};Btn("Recuperar",look=Look.Primary,enabled=!vm.busy){vm.sets.answerRestore(true)}}){Say("${d.code} tenía cambios sin guardar. ¿Quieres recuperarlo?")} }
    if(importCode)Ask("Importar con código",{importCode=false},{Btn("Cancelar"){importCode=false};Btn("Importar pieza",look=Look.Primary,enabled=codeText.isNotBlank()){importCode=false;vm.importCode(codeText)}}){Say("Pega el código CEP completo del plano o de Windows.");Spacer(Modifier.height(12.dp));Field(codeText,{codeText=it.take(32000)},"Código CEP",Modifier.heightIn(min=120.dp,max=250.dp),lines=12)}
    importArchive?.let { uri->Ask("Importar catálogo",{importArchive=null},{Btn("Cancelar"){importArchive=null};Btn("Importar",look=Look.Primary){importArchive=null;vm.importCatalog(uri,true)}}){Say("Se añadirán las piezas completas, los conjuntos y sus fotos. No se sobrescribe nada de este móvil: si un código ya lo usa una pieza distinta, se conservan las dos y la copia recibe un código nuevo PM-/EM-.")} }
}
@Composable fun Notice(title:String,body:String,dismiss:()->Unit)=Ask(title,dismiss,{Btn("Entendido",look=Look.Primary,onClick=dismiss)}){Column(Modifier.heightIn(max=420.dp).verticalScroll(rememberScrollState())){Say(body)}}
@Composable fun Panel(title:String,modifier:Modifier=Modifier,actions:@Composable RowScope.()->Unit={},content:@Composable ColumnScope.()->Unit) {
    val shape=RoundedCornerShape(14.dp)
    Column(modifier.soft(3.dp,shape).clip(shape).background(Color.White).border(1.dp,Color(0xFFDCE8F1),shape)) {
        Row(Modifier.fillMaxWidth().background(Color(0xFFF8FBFD)).padding(start=14.dp,end=8.dp).heightIn(min=46.dp),verticalAlignment=Alignment.CenterVertically){Text(title,Modifier.weight(1f),fontWeight=FontWeight.SemiBold,fontSize=15.sp,color=Ink);actions()}
        HorizontalDivider(color=Color(0xFFDDE8F0));Column(Modifier.padding(12.dp),content=content)
    }
}
@Composable private fun BigCard(title:String,about:String,go:String,image:Int,enabled:Boolean,modifier:Modifier,onClick:()->Unit) {
    Column(modifier.card().clickable(enabled,onClick=onClick).padding(horizontal=14.dp,vertical=18.dp),horizontalAlignment=Alignment.CenterHorizontally) {
        Box(Modifier.size(112.dp).border(4.dp,Color(0xFFE3F0FA),CircleShape),contentAlignment=Alignment.Center){Image(painterResource(image),null,Modifier.size(80.dp))}
        Text(title,Modifier.padding(top=13.dp),fontSize=18.sp,fontWeight=FontWeight.Bold,color=Ink,maxLines=1)
        Text(about,Modifier.padding(top=4.dp).weight(1f),fontSize=13.sp,lineHeight=17.sp,color=Color(0xFF5A748A),textAlign=TextAlign.Center)
        Go(go,Modifier.padding(top=13.dp))
    }
}
@Composable private fun Go(text:String,modifier:Modifier=Modifier,ink:Color=Blue,fill:Color=Color(0xFFE8F3FB))=Row(modifier.height(36.dp).background(fill,RoundedCornerShape(18.dp)).padding(horizontal=if(text.isEmpty())9.dp else 14.dp),verticalAlignment=Alignment.CenterVertically){if(text.isNotEmpty()){Text(text,fontSize=13.sp,fontWeight=FontWeight.SemiBold,color=ink,maxLines=1);Spacer(Modifier.width(7.dp))};Icon(Ico.arrow,null,Modifier.size(17.dp),tint=ink)}
@Composable private fun WideCard(title:String,about:String,go:String,enabled:Boolean,modifier:Modifier,purple:Boolean=false,disc:ImageVector,onClick:()->Unit) {
    Row(modifier.card().clickable(enabled,onClick=onClick).padding(16.dp),verticalAlignment=Alignment.CenterVertically) {
        if(purple)Disc(disc,ink=Purple,fill=PurpleFill,ring=Color(0xFFE2DAF3)) else Disc(disc)
        Column(Modifier.weight(1f).padding(horizontal=14.dp)){Text(title,fontSize=17.sp,fontWeight=FontWeight.Bold,color=Ink);Text(about,Modifier.padding(top=2.dp),fontSize=13.sp,lineHeight=17.sp,color=Color(0xFF5A748A),maxLines=3,overflow=TextOverflow.Ellipsis)}
        if(purple)Go(go,ink=Purple,fill=PurpleFill) else Go(go)
    }
}
@Composable fun Home(vm:AppState,modifier:Modifier) {
    val ready=!vm.busy&&vm.loadError==null
    BoxWithConstraints(modifier.fillMaxWidth()) {
        val wide=maxWidth>=600.dp
        Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal=16.dp,vertical=20.dp),horizontalAlignment=Alignment.CenterHorizontally) {
            Column(Modifier.widthIn(max=880.dp).fillMaxWidth(),verticalArrangement=Arrangement.spacedBy(14.dp)) {
                Column(Modifier.padding(start=2.dp,bottom=2.dp)){Text("¿Qué quieres croquizar?",fontSize=25.sp,lineHeight=31.sp,fontWeight=FontWeight.Bold,color=Navy);Text("Elige qué dibujar o abre lo que ya tienes guardado.",fontSize=14.sp,color=Color(0xFF5A748A))}
                Row(Modifier.height(IntrinsicSize.Max),horizontalArrangement=Arrangement.spacedBy(14.dp)) {
                    BigCard("Piñón","Cadena, módulo o banda, con agujero y chavetero.","Nuevo piñón",R.drawable.pinon_preview,ready,Modifier.weight(1f).fillMaxHeight().testTag("new-sprocket")){vm.create("sprocket")}
                    BigCard("Eje de máquina","Tramos cilíndricos o cuadrados y chaveteros.","Nuevo eje",R.drawable.eje_preview,ready,Modifier.weight(1f).fillMaxHeight().testTag("new-shaft")){vm.create("shaft")}
                }
                @Composable fun sets(m:Modifier)=WideCard("Conjuntos de piñones","Los piñones de una máquina con sus cadenas, su giro y su velocidad.",if(wide)"Abrir" else "",ready,m.testTag("open-sets"),true,Ico.gears){vm.requestPage("sets")}
                @Composable fun catalog(m:Modifier)=WideCard("Catálogo","Todas tus piezas guardadas. Busca por código, nombre o máquina.",if(wide)"Abrir" else "",!vm.busy,m.testTag("open-catalog"),false,Ico.book){vm.requestPage("catalog")}
                if(wide)Row(Modifier.height(IntrinsicSize.Max),horizontalArrangement=Arrangement.spacedBy(14.dp)){sets(Modifier.weight(1f).fillMaxHeight());catalog(Modifier.weight(1f).fillMaxHeight())} else {sets(Modifier.fillMaxWidth());catalog(Modifier.fillMaxWidth())}
                if(BuildConfig.DRIVE)Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).clickable(role=Role.Button){vm.drive.dialog=true}.padding(horizontal=8.dp,vertical=10.dp).testTag("open-drive"),verticalAlignment=Alignment.CenterVertically,horizontalArrangement=Arrangement.Center){Icon(if(vm.drive.syncing)Ico.sync else Ico.cloud,null,Modifier.size(19.dp),tint=Blue);Text(vm.drive.short,Modifier.padding(start=8.dp),fontSize=13.sp,fontWeight=FontWeight.SemiBold,color=Blue,maxLines=1,overflow=TextOverflow.Ellipsis)}
            }
        }
    }
}
/** Las dos secciones del catálogo, como las pestañas de Windows. */
@Composable fun CatalogTabs(vm:AppState,modifier:Modifier=Modifier)=Segments(listOf("catalog" to "Mis piezas","sets" to "Conjuntos"),vm.page,modifier){vm.requestPage(it)}
@Composable fun Nothing(icon:ImageVector,title:String,body:String)=Column(Modifier.fillMaxWidth().padding(horizontal=24.dp,vertical=40.dp),horizontalAlignment=Alignment.CenterHorizontally){Disc(icon,72.dp);Text(title,Modifier.padding(top=14.dp),fontSize=17.sp,fontWeight=FontWeight.Bold,color=Ink,textAlign=TextAlign.Center);Text(body,Modifier.padding(top=4.dp),fontSize=14.sp,lineHeight=19.sp,color=Color(0xFF5A748A),textAlign=TextAlign.Center)}
/** Tarjeta del catálogo: tocarla la abre; debajo, lo demás que se puede hacer con ella. */
@Composable fun ItemCard(code:String,title:String,machine:String,detail:String,note:String?,enabled:Boolean,open:()->Unit,duplicate:()->Unit,delete:()->Unit,purple:Boolean=false,preview:@Composable ()->Unit) {
    Column(Modifier.fillMaxWidth().card().clickable(enabled,onClick=open).padding(12.dp)) {
        Row(verticalAlignment=Alignment.CenterVertically){Box(Modifier.size(width=112.dp,height=92.dp).background(Color(0xFFF6FAFD),RoundedCornerShape(11.dp)).padding(4.dp),contentAlignment=Alignment.Center){preview()}
            Column(Modifier.weight(1f).padding(start=13.dp)){Text(code,fontSize=13.sp,fontWeight=FontWeight.Bold,color=if(purple)Purple else Blue);Text(title,fontSize=17.sp,lineHeight=21.sp,fontWeight=FontWeight.Bold,color=Ink,maxLines=2,overflow=TextOverflow.Ellipsis);if(machine.isNotBlank())Text(machine,fontSize=13.sp,color=Color(0xFF3F6079),maxLines=1,overflow=TextOverflow.Ellipsis);Text(detail,fontSize=12.sp,color=Color(0xFF6F8CA3));note?.let{Text(it,fontSize=11.sp,color=Color(0xFF785517))}}}
        Row(Modifier.fillMaxWidth().padding(top=11.dp),horizontalArrangement=Arrangement.spacedBy(8.dp)){Pill("Abrir",Ico.edit,Modifier.weight(1f),enabled=enabled,onClick=open);Pill("Duplicar",Ico.copy,Modifier.weight(1f),enabled=enabled,onClick=duplicate);Pill("",Ico.trash,Modifier.width(52.dp).semantics{contentDescription="Eliminar $code"},danger=true,enabled=enabled,onClick=delete)}
    }
}
@Composable fun Catalog(vm:AppState,modifier:Modifier,bring:()->Unit,send:()->Unit) {
    var query by remember { mutableStateOf("") };var type by remember { mutableStateOf("all") };var deleting by remember { mutableStateOf<JsonObject?>(null) }
    BoxWithConstraints(modifier.fillMaxWidth().padding(horizontal=14.dp).padding(top=14.dp)){val wide=maxWidth>=600.dp
    Column(Modifier.fillMaxSize(),verticalArrangement=Arrangement.spacedBy(11.dp)) {
        @Composable fun kinds(m:Modifier)=Segments(listOf("all" to "Todas","sprocket" to "Piñones","shaft" to "Ejes"),type,m){type=it}
        if(wide)Row(horizontalArrangement=Arrangement.spacedBy(9.dp)){CatalogTabs(vm,Modifier.width(250.dp));Spacer(Modifier.weight(1f));Btn("Importar",Ico.down,enabled=!vm.busy,onClick=bring);Btn("Exportar",Ico.up,enabled=!vm.busy,onClick=send)} else CatalogTabs(vm,Modifier.fillMaxWidth())
        if(wide)Row(horizontalArrangement=Arrangement.spacedBy(9.dp),verticalAlignment=Alignment.CenterVertically){SearchBox(query,"Código, nombre, máquina o posición",Modifier.weight(1f),"catalog-search"){query=it};kinds(Modifier.width(270.dp))} else {SearchBox(query,"Código, nombre, máquina o posición",tag="catalog-search"){query=it};kinds(Modifier.fillMaxWidth())}
        val list=vm.documents.filter { p->(type=="all"||p.text("DocumentType")==type)&&listOf("Code","Name","Machine","Position").any { p.text(it).contains(query,true) } }
        Row(horizontalArrangement=Arrangement.spacedBy(9.dp),verticalAlignment=Alignment.CenterVertically){Text(if(list.size==1)"1 pieza" else "${list.size} piezas",Modifier.weight(1f),fontSize=13.sp,color=Color(0xFF5A748A));Btn("Piñón",Ico.plus,enabled=!vm.busy){vm.create("sprocket")};Btn("Eje",Ico.plus,enabled=!vm.busy){vm.create("shaft")}}
        if(list.isEmpty())Nothing(if(vm.documents.isEmpty())Ico.book else Ico.search,if(vm.documents.isEmpty())"Tu catálogo está vacío" else "Ninguna pieza coincide",if(vm.documents.isEmpty())"Crea tu primera pieza, importa un catálogo o conecta Google Drive." else "Prueba con otra palabra o cambia el filtro.")
        androidx.compose.foundation.lazy.grid.LazyVerticalGrid(androidx.compose.foundation.lazy.grid.GridCells.Adaptive(320.dp),Modifier.weight(1f),verticalArrangement=Arrangement.spacedBy(12.dp),horizontalArrangement=Arrangement.spacedBy(12.dp),contentPadding=PaddingValues(bottom=18.dp)) {
            items(list.size,key={list[it].text("DocumentId")}){index->val p=list[index]
                ItemCard(p.text("Code"),p.text("Name").ifBlank{if(p.text("DocumentType")=="shaft")"Eje sin nombre" else "Piñón sin nombre"},listOf(p.text("Machine"),p.text("Position")).filter { it.isNotBlank() }.joinToString(" · "),"${p.list("Elements").size().let{if(it==1)"1 elemento" else "$it elementos"}} · L ${PartModel.fmt(PartModel.total(p))} mm",if(PartModel.unsupported(p)!=null)"Protegida · croquis simplificado" else null,!vm.busy,{vm.open(p)},{vm.duplicate(p)},{deleting=p}){PartThumb(p,Modifier.fillMaxSize())}
            }
        }
    }}
    deleting?.let { p->Ask("Eliminar ${p.text("Code")}",{deleting=null},{Btn("Cancelar"){deleting=null};Btn("Eliminar",Ico.trash,look=Look.Danger){deleting=null;vm.delete(p)}}){Say("Se eliminará esta pieza del catálogo. Su número no se reutilizará."+(if(vm.drive.connected)" También se quitará de Google Drive y de tus otros dispositivos." else "")+vm.sets.usedIn(p.text("DocumentId")).let { u->if(u.isEmpty())"" else "\n\nSe usa en ${u.joinToString(", "){it.code}}: ahí aparecerá como pieza que falta." })} }
}

@Composable fun Editor(vm:AppState,modifier:Modifier,choosePhoto:()->Unit) {
    val p=vm.document ?: return
    Column(modifier.fillMaxWidth()) {
        if(vm.readOnly)Text(PartModel.unsupported(p)!!,Modifier.background(Color(0xFFFFF1CD)).padding(10.dp),fontSize=12.sp,color=Color(0xFF785517))
        else vm.validation?.let { Text(it,Modifier.background(Color(0xFFFFEBEB)).padding(8.dp),fontSize=12.sp,color=Color(0xFF962B38)) }
        BoxWithConstraints(Modifier.weight(1f).fillMaxWidth()) {
            if(maxWidth>=600.dp)Column(Modifier.fillMaxSize()) {
                // Pantalla ancha (Fold desplegado): las vistas, fijas a la izquierda; a la derecha, la ficha o las medidas del elemento.
                Row(Modifier.weight(1f).fillMaxWidth().padding(10.dp),horizontalArrangement=Arrangement.spacedBy(10.dp)) {
                    BoxWithConstraints(Modifier.weight(1.1f).fillMaxHeight()){val free=(maxHeight-158.dp).coerceAtLeast(310.dp) // lo que dejan los títulos: las dos vistas llenan el alto sin desplazarse
                        Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()),verticalArrangement=Arrangement.spacedBy(10.dp)){Views(vm,p,free*.53f,free*.47f)}}
                    Crossfade(vm.editorTab==2,Modifier.weight(1f).fillMaxHeight(),tween(260),label="lado"){ficha->
                        if(ficha)Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())){Ficha(vm,p,choosePhoto)} else PropertiesPanel(vm,p,Modifier.fillMaxSize(),false)}
                }
                AxialProfile(vm,p)
            } else {
                // Pantalla estrecha: el croquis es la pantalla principal y NUNCA cambia de tamaño. Las propiedades son un
                // panel de altura fija que se desliza por encima (solo translación y transparencia: sin reescalar vistas),
                // sigue al dedo al arrastrar la cabecera y se asienta con un muelle lento y sin rebote.
                val ficha=vm.editorTab==2;val wanted=vm.sheetOpen&&!ficha;val scope=rememberCoroutineScope()
                val progress=remember { Animatable(0f) };val smooth=spring<Float>(dampingRatio=1f,stiffness=170f)
                LaunchedEffect(wanted){progress.animateTo(if(wanted)1f else 0f,smooth)}
                val sheetHeight by animateDpAsState(if(maxHeight<430.dp)maxHeight else maxHeight*.66f,label="sheetHeight")
                val room=maxHeight-sheetHeight;val heightPx=with(LocalDensity.current){sheetHeight.toPx()};val roomPx=with(LocalDensity.current){room.toPx()}
                Box(Modifier.fillMaxSize().clipToBounds()) {
                    Column(Modifier.fillMaxSize()) {
                        if(ficha)Column(Modifier.weight(1f).fillMaxWidth().verticalScroll(rememberScrollState()).padding(10.dp)){Ficha(vm,p,choosePhoto)}
                        else {Column(Modifier.weight(1f).fillMaxWidth().verticalScroll(rememberScrollState()).padding(10.dp),verticalArrangement=Arrangement.spacedBy(10.dp)){Views(vm,p)};AxialProfile(vm,p)}
                    }
                    if(!ficha&&progress.value>.001f) {
                        Box(Modifier.fillMaxSize().graphicsLayer{alpha=(progress.value*1.6f).coerceAtMost(1f)}.background(Pale).pointerInput(Unit){detectTapGestures{vm.sheetOpen=false}})
                        if(room>=96.dp)Box(Modifier.fillMaxWidth().height(room).graphicsLayer{translationY=-(1f-progress.value)*roomPx}.padding(8.dp).background(Color.White,RoundedCornerShape(12.dp)).border(1.dp,Color(0xFFD1E1EE),RoundedCornerShape(12.dp))){SideView(vm,p,Modifier.fillMaxSize())}
                        PropertiesPanel(vm,p,Modifier.align(Alignment.BottomCenter).fillMaxWidth().height(sheetHeight).graphicsLayer{translationY=(1f-progress.value)*heightPx},true,
                            onPull={dy->scope.launch{progress.snapTo((progress.value-dy/heightPx).coerceIn(0f,1f))}},
                            onRelease={if(progress.value<.72f)vm.sheetOpen=false else scope.launch{progress.animateTo(1f,smooth)}})
                    }
                }
            }
        }
    }
}
/** Las vistas se dibujan siempre al instante con el croquis paramétrico; cuando el CAD termina
 *  en segundo plano se sustituyen por la proyección exacta del sólido, sin bloquear la edición. */
@Composable fun Views(vm:AppState,p:JsonObject,front:Dp=205.dp,side:Dp=180.dp) {
    val views=if(vm.cadReady)vm.cadResult!!.getAsJsonObject("views") else null
    vm.cadError?.let{Panel("Revisa la geometría"){Text(it,color=Color(0xFFAA303C))}}
    Panel("Vista frontal",actions={ViewStatus(vm,views!=null);Spacer(Modifier.width(8.dp));Segments(listOf("left" to "Izq.","right" to "Der."),vm.face,Modifier.width(116.dp).height(36.dp)){vm.face=it}}){
        if(views!=null)CadPreview(p,vm.face,views.getAsJsonObject(vm.face),Modifier.fillMaxWidth().height(front)) else TechnicalView(p,vm.face,false,Modifier.fillMaxWidth().height(front))
    }
    Panel("Vista lateral",actions={Text("L ${PartModel.fmt(PartModel.total(p))} mm",fontSize=12.sp,color=Navy.copy(alpha=.7f))}){SideView(vm,p,Modifier.fillMaxWidth().height(side))}
}
@Composable fun ViewStatus(vm:AppState,exact:Boolean) {
    if(vm.geometryKey.isEmpty()||vm.cadError!=null)return
    if(exact)Text("Vista exacta",fontSize=10.sp,color=Navy.copy(alpha=.55f))
    else{CircularProgressIndicator(Modifier.size(11.dp),strokeWidth=1.5.dp,color=Blue);Spacer(Modifier.width(5.dp));Text("Vista rápida",fontSize=10.sp,color=Navy.copy(alpha=.55f))}
}
/** Campo numérico compacto: etiqueta encima y caja de 42 dp, para poder poner dos por fila. */
@Composable fun Numeric(vm:AppState,prefix:String,obj:JsonObject,field:String,label:String,modifier:Modifier=Modifier) {
    val key="$prefix:$field";val value=vm.inputs[key] ?: PartModel.fmt(obj.number(field))
    val error=key in vm.invalidInputs;val enabled=!vm.readOnly&&!vm.busy;var focused by remember { mutableStateOf(false) }
    val box=RoundedCornerShape(8.dp);val red=Color(0xFFAA303C)
    Column(modifier.fillMaxWidth()) {
        Text(label,fontSize=11.sp,color=if(error)red else Navy.copy(alpha=.7f),maxLines=1,overflow=TextOverflow.Ellipsis)
        BasicTextField(value,{vm.numeric(prefix,field,it)},enabled=enabled,singleLine=true,textStyle=TextStyle(color=Navy,fontSize=17.sp,fontWeight=FontWeight.SemiBold),keyboardOptions=KeyboardOptions(keyboardType=KeyboardType.Decimal),cursorBrush=SolidColor(Blue),
            modifier=Modifier.fillMaxWidth().padding(top=2.dp).height(42.dp).background(if(error)Color(0xFFFFEBEB) else if(enabled)Color.White else Color(0xFFF2F5F8),box).border(if(focused||error)2.dp else 1.dp,if(error)red else if(focused)Blue else FieldLine,box).onFocusChanged{focused=it.isFocused}.testTag("numeric-$field"),
            decorationBox={inner->Box(Modifier.fillMaxSize().padding(horizontal=10.dp),contentAlignment=Alignment.CenterStart){inner()}})
    }
}
/** Selector: con dos o tres opciones cortas se muestran todas a la vista; con más, lista desplegable. */
@Composable fun Choice(label:String,current:String,values:List<Pair<String,String>>,enabled:Boolean=true,onChoose:(String)->Unit) {
    var show by remember { mutableStateOf(false) };val box=RoundedCornerShape(8.dp)
    Column(Modifier.fillMaxWidth()) {
        Text(label,fontSize=11.sp,color=Navy.copy(alpha=.7f),maxLines=1,overflow=TextOverflow.Ellipsis)
        if(values.size in 2..3&&values.all { it.second.length<=14 })Row(Modifier.fillMaxWidth().padding(top=2.dp).height(42.dp).background(Color(0xFFE5EFF6),RoundedCornerShape(9.dp)).padding(3.dp),horizontalArrangement=Arrangement.spacedBy(3.dp)) {
            for((value,text) in values){val selected=value==current
                Box(Modifier.weight(1f).fillMaxHeight().clip(RoundedCornerShape(7.dp)).background(if(selected)Color.White else Color.Transparent).clickable(enabled=enabled){if(!selected)onChoose(value)},contentAlignment=Alignment.Center){Text(text,fontSize=13.sp,maxLines=1,color=if(selected)Blue else Navy.copy(alpha=.75f),fontWeight=if(selected)FontWeight.SemiBold else FontWeight.Normal)}}
        } else Box {
            Row(Modifier.fillMaxWidth().padding(top=2.dp).height(42.dp).clip(box).background(Color.White).border(1.dp,FieldLine,box).clickable(enabled=enabled){show=true}.padding(horizontal=10.dp),verticalAlignment=Alignment.CenterVertically){Text(values.firstOrNull { it.first==current }?.second ?: current,Modifier.weight(1f),fontSize=15.sp,color=Navy,fontWeight=FontWeight.SemiBold,maxLines=1,overflow=TextOverflow.Ellipsis);Icon(Ico.chevron,null,Modifier.size(19.dp),tint=Blue)}
            SoftMenu(show,{show=false}){for((value,text) in values)MenuRow(text,selected=value==current){show=false;onChoose(value)}}
        }
    }
}
@Composable fun Ficha(vm:AppState,p:JsonObject,choosePhoto:()->Unit) {
    Panel("Ficha · ${p.text("Code")}") {
        for((field,title) in listOf("Name" to "Nombre","Machine" to "Máquina","Position" to "Posición","Notes" to "Observaciones")){Field(p.text(field),{vm.text(field,it)},title,enabled=!vm.readOnly&&!vm.busy,lines=if(field=="Notes")4 else 1);Spacer(Modifier.height(11.dp))}
        for((field,title) in listOf("Material" to "Material · opcional","Treatment" to "Tratamiento · opcional")){Field(p.text(field),{vm.text(field,it)},title,enabled=!vm.readOnly&&!vm.busy);Spacer(Modifier.height(11.dp))}
        PhotoPreview(vm,p)
        Row(Modifier.padding(vertical=10.dp),horizontalArrangement=Arrangement.spacedBy(9.dp)){Btn(if(p.text("PhotoPath").isBlank())"Añadir foto" else "Cambiar foto",Ico.photo,enabled=!vm.readOnly,onClick=choosePhoto);if(p.text("PhotoPath").isNotBlank())Btn("Quitar",Ico.trash,look=Look.Danger,enabled=!vm.readOnly){vm.text("PhotoPath","")}}
        HorizontalDivider();Text("${p.list("Elements").size()} elementos · L ${PartModel.fmt(PartModel.total(p))} mm",Modifier.padding(top=10.dp),fontSize=13.sp)
    }
}
