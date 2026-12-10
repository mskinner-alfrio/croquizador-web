package com.kolopenco.croquizador

import androidx.compose.animation.*
import androidx.compose.animation.core.*
import androidx.compose.foundation.*
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.material3.ripple
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.graphics.vector.PathParser
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import androidx.compose.ui.window.*

// Controles propios, con la misma tónica que la aplicación de Windows (App.xaml): cabecera de cristal, botones blancos
// con su icono en un cuadro azul claro, pestañas segmentadas y tarjetas con sombra suave.
val Ink=Color(0xFF153A59)
val Line=Color(0xFFD3E1EC)
val Danger=Color(0xFFA52F2F)
val Purple=Color(0xFF6B4FA8)
val PurpleFill=Color(0xFFF0EBF9)
private val DangerFill=Color(0xFFFCEAE8)
private val ShadowInk=Color(0xFF0F3A5C)

/** Iconos de trazo fino en un lienzo de 24, para no depender de ningún paquete de iconos. */
object Ico {
    private fun line(d:String,dots:String="")=ImageVector.Builder(defaultWidth=24.dp,defaultHeight=24.dp,viewportWidth=24f,viewportHeight=24f)
        .addPath(PathParser().parsePathString(d).toNodes(),stroke=SolidColor(Color.Black),strokeLineWidth=1.6f,strokeLineCap=StrokeCap.Round,strokeLineJoin=StrokeJoin.Round)
        .also{if(dots.isNotEmpty())it.addPath(PathParser().parsePathString(dots).toNodes(),fill=SolidColor(Color.Black))}.build()
    private fun o(x:Double,y:Double,r:Double)="M${x-r},$y a$r,$r 0 1,0 ${2*r},0 a$r,$r 0 1,0 ${-2*r},0 "
    private fun gear(x:Double,y:Double,r:Double)=buildString{for(i in 0 until 8){val a=Math.PI/4*i;for((k,da,q) in listOf(Triple(0,-.30,.74),Triple(1,-.19,1.0),Triple(2,.19,1.0),Triple(3,.30,.74)))append(if(i==0&&k==0)"M" else "L").append("%.2f,%.2f ".format(java.util.Locale.ROOT,x+Math.cos(a+da)*r*q,y+Math.sin(a+da)*r*q))};append("Z ")}
    val home=line("M4,11 L12,4 L20,11 M6,9.5 V19.5 H10 V14.5 H14 V19.5 H18 V9.5")
    val book=line("M7,3.5 H17 A2,2 0 0 1 19,5.5 V20.5 H7 A2,2 0 0 1 5,18.5 V5.5 A2,2 0 0 1 7,3.5 Z M5,18.5 A2,2 0 0 1 7,16.8 H19 M9,7 H15 V9.5 H9 Z")
    val gears=line(gear(8.6,8.6,6.2)+o(8.6,8.6,1.9)+gear(16.8,16.8,5.2)+o(16.8,16.8,1.5))
    val cloud=line("M7,18.5 A4.2,4.2 0 0 1 6.6,10.1 A5.6,5.6 0 0 1 17.3,9.7 A4.4,4.4 0 0 1 17,18.5 Z")
    val more=line("M0,0",o(12.0,5.5,1.5)+o(12.0,12.0,1.5)+o(12.0,18.5,1.5))
    val plus=line("M12,5 V19 M5,12 H19")
    val minus=line("M5,12 H19")
    val save=line("M5,4 H16 L20,8 V18.5 A1.5,1.5 0 0 1 18.5,20 H5.5 A1.5,1.5 0 0 1 4,18.5 V5 A1,1 0 0 1 5,4 Z M8,4 V8.5 H14.5 V4 M7.5,20 V13.5 H16.5 V20")
    val cube=line("M12,3 L20,7.5 V16.5 L12,21 L4,16.5 V7.5 Z M4,7.5 L12,12 L20,7.5 M12,12 V21")
    val pdf=line("M6,3.5 H14 L19,8.5 V19 A1.5,1.5 0 0 1 17.5,20.5 H6.5 A1.5,1.5 0 0 1 5,19 V4.5 A1,1 0 0 1 6,3.5 Z M14,3.5 V8.5 H19 M12,11 V17 M9.3,14.5 L12,17.2 L14.7,14.5")
    val sheet=line("M6,4 H18 A1.5,1.5 0 0 1 19.5,5.5 V18.5 A1.5,1.5 0 0 1 18,20 H6 A1.5,1.5 0 0 1 4.5,18.5 V5.5 A1.5,1.5 0 0 1 6,4 Z M8,8.5 H16 M8,12 H16 M8,15.5 H13")
    val edit=line("M4.5,19.5 L5.5,15 L16,4.5 A2.1,2.1 0 0 1 19.5,8 L9,18.5 Z M14,6.5 L17.5,10")
    val copy=line("M9,8.5 H18.5 A1,1 0 0 1 19.5,9.5 V19.5 A1,1 0 0 1 18.5,20.5 H9 A1,1 0 0 1 8,19.5 V9.5 A1,1 0 0 1 9,8.5 Z M5.5,15.5 A1,1 0 0 1 4.5,14.5 V4.5 A1,1 0 0 1 5.5,3.5 H15 A1,1 0 0 1 16,4.5 V5.5")
    val trash=line("M4.5,6.5 H19.5 M9.5,6.5 V4 H14.5 V6.5 M6.5,6.5 L7.3,19.5 A1,1 0 0 0 8.3,20.5 H15.7 A1,1 0 0 0 16.7,19.5 L17.5,6.5 M10.3,10.5 V16.5 M13.7,10.5 V16.5")
    val down=line("M12,4 V15.5 M7,10.8 L12,15.8 L17,10.8 M5,20 H19")
    val up=line("M12,20 V8.5 M7,13.2 L12,8.2 L17,13.2 M5,4 H19")
    val code=line("M8.5,7 L3.5,12 L8.5,17 M15.5,7 L20.5,12 L15.5,17 M13.5,5 L10.5,19")
    val mirror=line("M12,3.5 V6 M12,9 V11 M12,13.5 V15.5 M12,18 V20.5 M8.5,7 L3.5,17 H8.5 Z M15.5,7 L20.5,17 H15.5 Z")
    val info=line(o(12.0,12.0,8.5)+"M12,11 V16.5 M12,7.6 V7.8")
    val search=line(o(10.5,10.5,6.0)+"M15,15 L20,20")
    val close=line("M6,6 L18,18 M18,6 L6,18")
    val check=line("M5,12.5 L10,17.5 L19,7")
    val back=line("M14.5,5 L7.5,12 L14.5,19")
    val arrow=line("M4.5,12 H19 M13,6 L19,12 L13,18")
    val chevron=line("M6.5,9.5 L12,15 L17.5,9.5")
    val undo=line("M8.5,5 L4,9.5 L8.5,14 M4.5,9.5 H14.5 A5,5 0 0 1 14.5,19.5 H10")
    val photo=line("M5,6 H19 A1.5,1.5 0 0 1 20.5,7.5 V17.5 A1.5,1.5 0 0 1 19,19 H5 A1.5,1.5 0 0 1 3.5,17.5 V7.5 A1.5,1.5 0 0 1 5,6 Z M4,16.5 L9,11.5 L13,15.5 L15.5,13 L20,17 "+o(15.8,9.6,1.1))
    val fit=line("M4,9 V4 H9 M15,4 H20 V9 M20,15 V20 H15 M9,20 H4 V15")
    val chain=line("M10,8 H7 A4,4 0 0 0 7,16 H10 M14,8 H17 A4,4 0 0 1 17,16 H14 M8.5,12 H15.5")
    val idler=line(o(12.0,12.0,7.5)+o(12.0,12.0,2.2))
    val turnOver=line("M4,9 A8.5,5 0 0 1 20,9 M20,4.5 V9 H15.5 M20,15 A8.5,5 0 0 1 4,15 M4,19.5 V15 H8.5")
    val turn=line("M19.5,12 A7.5,7.5 0 1 1 17,6.5 M17.5,2.8 V7 H13.3")
    val power=line("M13,3 L5.5,13.5 H11.5 L10.5,21 L18.5,10.5 H12.5 Z")
    val crop=line("M7,3 V17 H21 M3,7 H17 V21")
    val ruler=line("M3.5,15.5 L15.5,3.5 L20.5,8.5 L8.5,20.5 Z M7.5,11.5 L9.8,13.8 M10.5,8.5 L12,10 M13.3,5.7 L15.6,8")
    val eye=line("M3,12 C6,6.8 9,5.5 12,5.5 C15,5.5 18,6.8 21,12 C18,17.2 15,18.5 12,18.5 C9,18.5 6,17.2 3,12 Z "+o(12.0,12.0,2.6))
    val sync=line("M19.5,10 A7.8,7.8 0 0 0 5.5,8 M5,4 V8.5 H9.5 M4.5,14 A7.8,7.8 0 0 0 18.5,16 M19,20 V15.5 H14.5")
}

/** Sombra azulada y suave de las tarjetas; la de Android por defecto es negra y dura. */
fun Modifier.soft(height:Dp,shape:Shape)=shadow(height,shape,ambientColor=ShadowInk.copy(alpha=.35f),spotColor=ShadowInk.copy(alpha=.45f))
fun Modifier.card(shape:Shape=RoundedCornerShape(16.dp))=soft(5.dp,shape).clip(shape).background(Color.White).border(1.dp,Color(0xFFDCE8F1),shape)

enum class Look{Plain,Primary,Danger,Motor}

/** Botón de trabajo: blanco con el icono en su cuadro azul claro. El principal de cada pantalla va en azul lleno. */
@Composable fun Btn(text:String,icon:ImageVector?=null,modifier:Modifier=Modifier,look:Look=Look.Plain,enabled:Boolean=true,onClick:()->Unit) {
    val shape=RoundedCornerShape(11.dp);val full=look==Look.Primary||look==Look.Motor
    val touch=remember{MutableInteractionSource()};val pressed by touch.collectIsPressedAsState()
    val base=when(look){Look.Primary->Blue;Look.Motor->DriveInk;else->Color.White}
    val fill by animateColorAsState(if(pressed)lerp(base,Navy,if(full).22f else .07f) else base,tween(160),label="fill")
    val ink=when(look){Look.Primary,Look.Motor->Color.White;Look.Danger->Danger;else->Ink}
    Row(modifier.alpha(if(enabled)1f else .5f).height(44.dp).soft(if(enabled)3.dp else 0.dp,shape).clip(shape).background(fill).border(1.dp,if(full)fill else Line,shape)
        .clickable(touch,ripple(),enabled,role=Role.Button,onClick=onClick).padding(start=if(icon==null)16.dp else 7.dp,end=if(icon==null)16.dp else 13.dp),horizontalArrangement=Arrangement.Center,verticalAlignment=Alignment.CenterVertically) {
        if(icon!=null){Box(Modifier.size(30.dp).background(when{full->Color.White.copy(alpha=.18f);look==Look.Danger->DangerFill;else->SelectedFill},RoundedCornerShape(8.dp)),contentAlignment=Alignment.Center){Icon(icon,null,Modifier.size(18.dp),tint=if(full)Color.White else if(look==Look.Danger)Danger else Blue)};Spacer(Modifier.width(9.dp))}
        Text(text,fontSize=14.sp,fontWeight=FontWeight.SemiBold,color=ink,maxLines=1,overflow=TextOverflow.Ellipsis)
    }
}
/** Acción secundaria dentro de una tarjeta: pastilla suave, sin sombra. */
@Composable fun Pill(text:String,icon:ImageVector?=null,modifier:Modifier=Modifier,danger:Boolean=false,enabled:Boolean=true,ink:Color=if(danger)Danger else Blue,fill:Color=if(danger)DangerFill else SelectedFill,onClick:()->Unit) {
    Row(modifier.alpha(if(enabled)1f else .45f).height(36.dp).clip(RoundedCornerShape(18.dp)).background(fill).clickable(enabled,role=Role.Button,onClick=onClick).padding(horizontal=if(text.isEmpty())9.dp else 13.dp),horizontalArrangement=Arrangement.Center,verticalAlignment=Alignment.CenterVertically) {
        if(icon!=null)Icon(icon,null,Modifier.size(17.dp),tint=ink);if(text.isNotEmpty()){if(icon!=null)Spacer(Modifier.width(6.dp));Text(text,fontSize=13.sp,fontWeight=FontWeight.SemiBold,color=ink,maxLines=1,overflow=TextOverflow.Ellipsis)}
    }
}
/** Botón de la cabecera azul: cristal translúcido; `solid` es el principal, en blanco. */
@Composable fun Glass(text:String,icon:ImageVector,description:String?=null,solid:Boolean=false,enabled:Boolean=true,modifier:Modifier=Modifier,onClick:()->Unit) {
    val shape=RoundedCornerShape(11.dp)
    Row(modifier.alpha(if(enabled)1f else .5f).height(42.dp).widthIn(min=42.dp).clip(shape).background(if(solid)Color.White else Color.White.copy(alpha=.12f)).border(1.dp,Color.White.copy(alpha=if(solid)1f else .25f),shape).clickable(enabled,role=Role.Button,onClick=onClick).padding(horizontal=if(text.isEmpty())10.dp else 13.dp),horizontalArrangement=Arrangement.Center,verticalAlignment=Alignment.CenterVertically) {
        Icon(icon,description,Modifier.size(20.dp),tint=if(solid)Blue else Color.White);if(text.isNotEmpty()){Spacer(Modifier.width(8.dp));Text(text,fontSize=14.sp,fontWeight=FontWeight.SemiBold,color=if(solid)Navy else Color.White,maxLines=1)}
    }
}
/** Pestañas segmentadas: la activa es una pastilla blanca que se desliza. */
@Composable fun <T> Segments(options:List<Pair<T,String>>,current:T,modifier:Modifier=Modifier,onChoose:(T)->Unit) {
    val at=options.indexOfFirst{it.first==current}.coerceAtLeast(0);val place by animateFloatAsState(at.toFloat(),spring(1f,260f),label="segment")
    BoxWithConstraints(modifier.height(44.dp).clip(RoundedCornerShape(13.dp)).background(Color(0xFFDCE8F1)).padding(4.dp)) {
        val width=maxWidth/options.size;val px=with(LocalDensity.current){width.toPx()}
        Box(Modifier.graphicsLayer{translationX=place*px}.width(width).fillMaxHeight().soft(3.dp,RoundedCornerShape(10.dp)).background(Color.White,RoundedCornerShape(10.dp)))
        Row(Modifier.fillMaxSize()){for((value,text) in options)Box(Modifier.width(width).fillMaxHeight().clip(RoundedCornerShape(10.dp)).clickable(role=Role.Tab){if(value!=current)onChoose(value)},contentAlignment=Alignment.Center){Text(text,fontSize=14.sp,fontWeight=FontWeight.SemiBold,color=if(value==current)Navy else Color(0xFF4E708A),maxLines=1)}}
    }
}
/** Buscador redondeado con lupa y una X para borrar. */
@Composable fun SearchBox(value:String,hint:String,modifier:Modifier=Modifier,tag:String="",onChange:(String)->Unit) {
    var focused by remember{mutableStateOf(false)};val shape=RoundedCornerShape(13.dp);val edge by animateColorAsState(if(focused)Blue else Color(0xFFC8D8E5),tween(180),label="edge")
    BasicTextField(value,onChange,singleLine=true,textStyle=TextStyle(color=Ink,fontSize=15.sp),cursorBrush=SolidColor(Blue),modifier=modifier.fillMaxWidth().height(46.dp).clip(shape).background(Color.White).border(1.5.dp,edge,shape).onFocusChanged{focused=it.isFocused}.testTag(tag),decorationBox={inner->
        Row(Modifier.padding(start=13.dp,end=8.dp),verticalAlignment=Alignment.CenterVertically){Icon(Ico.search,null,Modifier.size(19.dp),tint=if(focused)Blue else Color(0xFF6F8CA3));Spacer(Modifier.width(10.dp))
            Box(Modifier.weight(1f),contentAlignment=Alignment.CenterStart){if(value.isEmpty())Text(hint,fontSize=15.sp,color=Color(0xFF7F98AB),maxLines=1,overflow=TextOverflow.Ellipsis);inner()}
            if(value.isNotEmpty())Box(Modifier.size(30.dp).clip(CircleShape).background(Color(0xFFEAF3FA)).clickable{onChange("")},contentAlignment=Alignment.Center){Icon(Ico.close,"Borrar búsqueda",Modifier.size(14.dp),tint=Color(0xFF4E708A))}}
    })
}
/** Campo de texto con la etiqueta encima, igual que los numéricos. */
@Composable fun Field(value:String,onChange:(String)->Unit,label:String,modifier:Modifier=Modifier,enabled:Boolean=true,lines:Int=1,error:Boolean=false,hint:String="",keyboard:KeyboardOptions=KeyboardOptions.Default) {
    var focused by remember{mutableStateOf(false)};val shape=RoundedCornerShape(10.dp)
    Column(Modifier.fillMaxWidth()) {
        Text(label,fontSize=12.sp,color=if(error)Danger else Navy.copy(alpha=.75f),maxLines=1,overflow=TextOverflow.Ellipsis)
        BasicTextField(value,onChange,enabled=enabled,singleLine=lines==1,maxLines=if(lines==1)1 else lines,textStyle=TextStyle(color=Ink,fontSize=16.sp),keyboardOptions=keyboard,cursorBrush=SolidColor(Blue),
            modifier=modifier.fillMaxWidth().padding(top=3.dp).heightIn(min=44.dp).background(if(error)Color(0xFFFFEBEB) else if(enabled)Color.White else Color(0xFFF2F5F8),shape).border(if(focused||error)2.dp else 1.dp,if(error)Danger else if(focused)Blue else FieldLine,shape).onFocusChanged{focused=it.isFocused},
            decorationBox={inner->Box(Modifier.padding(horizontal=12.dp,vertical=11.dp),contentAlignment=if(lines==1)Alignment.CenterStart else Alignment.TopStart){inner()}})
        if(hint.isNotEmpty())Text(hint,Modifier.padding(top=4.dp),fontSize=12.sp,color=Navy.copy(alpha=.7f))
    }
}
@Composable fun Tick(label:String,value:Boolean,enabled:Boolean=true,onChange:(Boolean)->Unit) {
    val fill by animateColorAsState(if(value)Blue else Color.White,tween(160),label="tick")
    Row(Modifier.fillMaxWidth().alpha(if(enabled)1f else .5f).clip(RoundedCornerShape(9.dp)).clickable(enabled,role=Role.Checkbox){onChange(!value)}.heightIn(min=44.dp),verticalAlignment=Alignment.CenterVertically) {
        Box(Modifier.size(23.dp).background(fill,RoundedCornerShape(7.dp)).border(1.5.dp,if(value)Blue else FieldLine,RoundedCornerShape(7.dp)),contentAlignment=Alignment.Center){if(value)Icon(Ico.check,null,Modifier.size(17.dp),tint=Color.White)}
        Text(label,Modifier.padding(start=10.dp),fontSize=14.sp,color=Ink)
    }
}

/** Cuadro de diálogo: los botones van abajo a la derecha y bajan de línea si no caben. */
@OptIn(ExperimentalLayoutApi::class)
@Composable fun Ask(title:String,dismiss:()->Unit,buttons:@Composable ()->Unit,body:@Composable ColumnScope.()->Unit) {
    Dialog(onDismissRequest=dismiss) {
        Column(Modifier.widthIn(max=460.dp).fillMaxWidth().clip(RoundedCornerShape(20.dp)).background(Color.White).padding(20.dp)) {
            Text(title,fontSize=19.sp,lineHeight=24.sp,fontWeight=FontWeight.Bold,color=Ink);Spacer(Modifier.height(10.dp))
            Column(Modifier.weight(1f,false),content=body);Spacer(Modifier.height(18.dp))
            FlowRow(Modifier.fillMaxWidth(),horizontalArrangement=Arrangement.spacedBy(9.dp,Alignment.End),verticalArrangement=Arrangement.spacedBy(9.dp)){buttons()}
        }
    }
}
@Composable fun Say(text:String)=Text(text,fontSize=15.sp,lineHeight=21.sp,color=Ink.copy(alpha=.88f))

private class Near(val end:Boolean,val margin:Int):PopupPositionProvider {
    override fun calculatePosition(anchorBounds:IntRect,windowSize:IntSize,layoutDirection:LayoutDirection,popupContentSize:IntSize):IntOffset {
        val x=(if(end)anchorBounds.right-popupContentSize.width+margin else anchorBounds.left-margin).coerceIn(0,(windowSize.width-popupContentSize.width).coerceAtLeast(0))
        val below=anchorBounds.bottom;val above=anchorBounds.top-popupContentSize.height
        return IntOffset(x,if(below+popupContentSize.height<=windowSize.height)below else if(above>=0)above else (windowSize.height-popupContentSize.height).coerceAtLeast(0))
    }
}
/** Menú propio: aparece y se va con un fundido y un desplazamiento corto, sin cambiar de tamaño. */
@Composable fun SoftMenu(show:Boolean,dismiss:()->Unit,end:Boolean=false,content:@Composable ColumnScope.()->Unit) {
    val state=remember{MutableTransitionState(false)};state.targetState=show;val margin=with(LocalDensity.current){12.dp.roundToPx()}
    if(state.currentState||state.targetState)Popup(remember(end,margin){Near(end,margin)},dismiss,PopupProperties(focusable=true)) {
        AnimatedVisibility(state,enter=fadeIn(tween(200))+slideInVertically(tween(240)){-it/14},exit=fadeOut(tween(150))) {
            val shape=RoundedCornerShape(16.dp)
            Column(Modifier.padding(start=12.dp,end=12.dp,top=7.dp,bottom=20.dp).soft(12.dp,shape).clip(shape).background(Color.White).border(1.dp,Line,shape).width(IntrinsicSize.Max).widthIn(min=210.dp,max=320.dp).heightIn(max=600.dp).verticalScroll(rememberScrollState()).padding(7.dp),content=content)
        }
    }
}
@Composable fun MenuRow(text:String,icon:ImageVector?=null,enabled:Boolean=true,selected:Boolean=false,ink:Color=Blue,fill:Color=SelectedFill,onClick:()->Unit) {
    Row(Modifier.fillMaxWidth().alpha(if(enabled)1f else .42f).clip(RoundedCornerShape(11.dp)).background(if(selected)SelectedFill else Color.Transparent).clickable(enabled,role=Role.Button,onClick=onClick).padding(horizontal=8.dp).heightIn(min=46.dp),verticalAlignment=Alignment.CenterVertically) {
        if(icon!=null){Box(Modifier.size(32.dp).background(fill,RoundedCornerShape(9.dp)),contentAlignment=Alignment.Center){Icon(icon,null,Modifier.size(19.dp),tint=ink)};Spacer(Modifier.width(11.dp))}
        Text(text,Modifier.weight(1f),fontSize=15.sp,fontWeight=if(selected)FontWeight.SemiBold else FontWeight.Medium,color=if(selected)Blue else Ink,maxLines=1,overflow=TextOverflow.Ellipsis);Spacer(Modifier.width(10.dp))
        if(selected)Icon(Ico.check,null,Modifier.size(18.dp),tint=Blue)
    }
}
@Composable fun MenuGap()=Box(Modifier.fillMaxWidth().padding(vertical=6.dp,horizontal=8.dp).height(1.dp).background(Color(0xFFE3ECF3)))

/** Círculo con icono de las tarjetas de Inicio. */
@Composable fun Disc(icon:ImageVector,size:Dp=58.dp,ink:Color=Blue,fill:Color=Color(0xFFE8F3FB),ring:Color=Color(0xFFD6E8F5))=Box(Modifier.size(size).background(fill,CircleShape).border(3.dp,ring,CircleShape),contentAlignment=Alignment.Center){Icon(icon,null,Modifier.size(size*.5f),tint=ink)}
/** El mismo dibujo del icono de la aplicación. */
@Composable fun AppMark(size:Dp)=Box(Modifier.size(size).clip(RoundedCornerShape(size*.24f)).background(Brush.verticalGradient(0f to Color(0xFF12559B),.6f to Color(0xFF022E5E),1f to Color(0xFF012247))).border(1.dp,Color.White.copy(alpha=.28f),RoundedCornerShape(size*.24f)),contentAlignment=Alignment.Center){Image(painterResource(R.drawable.ic_launcher_art),null,Modifier.requiredSize(size*1.45f))}
/** Barra fina con un pomo blanco, en lugar de la genérica de Android. */
@OptIn(androidx.compose.material3.ExperimentalMaterial3Api::class)
@Composable fun SlideBar(value:Float,range:ClosedFloatingPointRange<Float>,done:()->Unit,onChange:(Float)->Unit)=androidx.compose.material3.Slider(value,onChange,onValueChangeFinished=done,valueRange=range,
    thumb={Box(Modifier.size(24.dp).soft(3.dp,CircleShape).background(Color.White,CircleShape).border(2.dp,Blue,CircleShape),contentAlignment=Alignment.Center){Box(Modifier.size(8.dp).background(Blue,CircleShape))}},
    track={t->Box(Modifier.fillMaxWidth().height(6.dp).background(Color(0xFFDCE8F1),CircleShape)){Box(Modifier.fillMaxWidth(((t.value-range.start)/(range.endInclusive-range.start)).coerceIn(0f,1f)).fillMaxHeight().background(Blue,CircleShape))}})
