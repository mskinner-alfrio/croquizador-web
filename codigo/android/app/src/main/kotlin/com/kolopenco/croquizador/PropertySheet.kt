package com.kolopenco.croquizador

import androidx.compose.runtime.*
import androidx.compose.foundation.*
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.google.gson.JsonObject
import com.kolopenco.croquizador.core.*

val FieldLine=Color(0xFFAFC9DC)
val SelectedFill=Color(0xFFE7F3FC)

/** Tramo axial [inicio, fin] de un elemento, en mm desde la cara izquierda. */
fun axialRange(p:JsonObject,id:String):Pair<Double,Double>?{var at=0.0;for(n in p.list("Elements")){val e=n.asJsonObject;val l=PartModel.length(e);if(e.text("Id")==id)return at to at+l;at+=l};return null}
/** Elemento que ocupa una posición axial, para seleccionar tocando la vista lateral. */
fun elementAt(p:JsonObject,x:Double):String?{var at=0.0;for(n in p.list("Elements")){val e=n.asJsonObject;val l=PartModel.length(e);if(x>=at&&x<=at+l)return e.text("Id");at+=l};return null}

/** Vista lateral con el elemento seleccionado resaltado; tocar un cuerpo lo selecciona y abre sus propiedades. */
@Composable fun SideView(vm:AppState,p:JsonObject,modifier:Modifier){
    val views=if(vm.cadReady)vm.cadResult!!.getAsJsonObject("views") else null
    val pick:(String)->Unit={if(!vm.busy)vm.select(it)}
    if(views!=null)CadPreview(p,"side",views.getAsJsonObject("side"),modifier,vm.selectedId,pick) else TechnicalView(p,vm.face,true,modifier,vm.selectedId,pick)
}

/** Propiedades del elemento seleccionado. En pantalla estrecha es el panel que sube sobre el croquis
 *  (sheet=true, se cierra deslizando la cabecera hacia abajo); en pantalla ancha es la columna derecha. */
@Composable fun PropertiesPanel(vm:AppState,p:JsonObject,modifier:Modifier,sheet:Boolean,onPull:(Float)->Unit={},onRelease:()->Unit={}){
    val elements=p.list("Elements").map{it.asJsonObject};if(elements.isEmpty())return
    val index=elements.indexOfFirst{it.text("Id")==vm.selectedId}.coerceAtLeast(0);val e=elements[index]
    val shape=if(sheet)RoundedCornerShape(topStart=18.dp,topEnd=18.dp) else RoundedCornerShape(12.dp)
    Column(modifier.shadow(if(sheet)14.dp else 0.dp,shape).background(Color.White,shape).border(1.dp,if(sheet)Blue.copy(alpha=.55f) else Color(0xFFD1E1EE),shape).clip(shape).testTag("properties-panel")){
        val pull by rememberUpdatedState(onPull);val release by rememberUpdatedState(onRelease)
        Column(if(sheet)Modifier.pointerInput(Unit){detectVerticalDragGestures(onDragEnd={release()},onDragCancel={release()}){change,dy->change.consume();pull(dy)}} else Modifier){
            // Asa: se arrastra (el panel sigue al dedo) o se toca para cerrar.
            if(sheet)Box(Modifier.fillMaxWidth().height(24.dp).clickable(interactionSource=remember{MutableInteractionSource()},indication=null){vm.sheetOpen=false}.semantics{contentDescription="Cerrar propiedades"},contentAlignment=Alignment.Center){Canvas(Modifier.size(width=46.dp,height=9.dp)){val path=Path().apply{moveTo(0f,size.height*.2f);lineTo(size.width/2,size.height*.85f);lineTo(size.width,size.height*.2f)};drawPath(path,Color(0xFF8FB4D1),style=Stroke(4.dp.toPx(),cap=StrokeCap.Round,join=StrokeJoin.Round))}}
            Row(Modifier.fillMaxWidth().padding(horizontal=8.dp,vertical=6.dp),verticalAlignment=Alignment.CenterVertically){
                ArrowButton(true,index>0,"Elemento anterior"){vm.selectedId=elements[index-1].text("Id")}
                Column(Modifier.weight(1f).padding(horizontal=6.dp),horizontalAlignment=Alignment.CenterHorizontally){
                    Text("${e.text("Label").ifBlank{if(e.text("Type")=="crown")"Corona" else "Tramo"}} · ${PartModel.title(e)}",fontWeight=FontWeight.Bold,fontSize=16.sp,color=Navy,textAlign=TextAlign.Center,maxLines=1,overflow=TextOverflow.Ellipsis)
                    Text("Elemento ${index+1} de ${elements.size}",fontSize=11.sp,color=Navy.copy(alpha=.65f),textAlign=TextAlign.Center)
                }
                ArrowButton(false,index<elements.lastIndex,"Elemento siguiente"){vm.selectedId=elements[index+1].text("Id")}
            }
        }
        PropTabs(vm)
        HorizontalDivider(color=Color(0xFFDDE8F0))
        Column(Modifier.weight(1f).fillMaxWidth().background(Pale).verticalScroll(rememberScrollState()).padding(10.dp),verticalArrangement=Arrangement.spacedBy(10.dp)){PropertyContent(vm,p)}
    }
}

@Composable private fun ArrowButton(left:Boolean,enabled:Boolean,description:String,onClick:()->Unit){
    Box(Modifier.size(46.dp).clip(CircleShape).background(if(enabled)SelectedFill else Color(0xFFF2F5F8)).clickable(enabled=enabled,onClick=onClick).semantics{contentDescription=description},contentAlignment=Alignment.Center){
        Canvas(Modifier.size(22.dp)){val w=size.width;val h=size.height;val x1=if(left)w*.62f else w*.38f;val x2=if(left)w*.32f else w*.68f
            val path=Path().apply{moveTo(x1,h*.16f);lineTo(x2,h*.5f);lineTo(x1,h*.84f)}
            drawPath(path,if(enabled)Blue else Color(0xFFB9C8D4),style=Stroke(3.2.dp.toPx(),cap=StrokeCap.Round,join=StrokeJoin.Round))}
    }
}

@Composable private fun PropTabs(vm:AppState){
    Row(Modifier.fillMaxWidth().padding(horizontal=6.dp).padding(bottom=6.dp),horizontalArrangement=Arrangement.spacedBy(2.dp)){
        listOf("Elemento","Agujero","Chavetas","Prision.","Taladros","Acabados").forEachIndexed{i,label->val selected=vm.propTab==i;val tint=if(selected)Blue else Navy.copy(alpha=.7f)
            Column(Modifier.weight(1f).clip(RoundedCornerShape(10.dp)).background(if(selected)SelectedFill else Color.Transparent).clickable{vm.propTab=i}.padding(vertical=6.dp).testTag("prop-tab-$i"),horizontalAlignment=Alignment.CenterHorizontally){
                TabGlyph(i,tint,Modifier.size(24.dp))
                Text(label,fontSize=10.sp,color=tint,fontWeight=if(selected)FontWeight.SemiBold else FontWeight.Normal,maxLines=1,softWrap=false,overflow=TextOverflow.Clip)
            }
        }
    }
}

/** Iconos propios de cada ficha, dibujados para no depender de ningún paquete de iconos. */
@Composable private fun TabGlyph(kind:Int,tint:Color,modifier:Modifier){
    Canvas(modifier){val w=size.width;val h=size.height;val c=Offset(w/2,h/2);val thick=1.7.dp.toPx();val line=Stroke(thick,cap=StrokeCap.Round,join=StrokeJoin.Round);val r=w*.38f
        when(kind){
            0->{drawOval(tint,Offset(w*.12f,h*.22f),Size(w*.22f,h*.56f),style=line);drawOval(tint,Offset(w*.66f,h*.22f),Size(w*.22f,h*.56f),style=line);drawLine(tint,Offset(w*.23f,h*.22f),Offset(w*.77f,h*.22f),thick);drawLine(tint,Offset(w*.23f,h*.78f),Offset(w*.77f,h*.78f),thick)}
            1->{drawCircle(tint,r,c,style=line);drawCircle(tint,r*.45f,c,style=line)}
            2->{drawCircle(tint,r,c,style=line);drawRect(tint,Offset(c.x-w*.1f,c.y-r-w*.02f),Size(w*.2f,w*.22f))}
            3->{drawCircle(tint,r,c,style=line);drawLine(tint,Offset(c.x,c.y-r),Offset(c.x,c.y-r*.25f),2.6.dp.toPx(),cap=StrokeCap.Round);drawLine(tint,Offset(c.x-w*.11f,c.y-r),Offset(c.x+w*.11f,c.y-r),2.6.dp.toPx(),cap=StrokeCap.Round)}
            4->{drawCircle(tint,r,c,style=line);for(a in listOf(-90.0,30.0,150.0)){val rad=Math.toRadians(a);drawCircle(tint,w*.07f,Offset(c.x+(Math.cos(rad)*r*.55).toFloat(),c.y+(Math.sin(rad)*r*.55).toFloat()))}}
            else->{val path=Path().apply{moveTo(w*.14f,h*.84f);lineTo(w*.14f,h*.42f);lineTo(w*.42f,h*.16f);lineTo(w*.86f,h*.16f)};drawPath(path,tint,style=line);drawLine(tint.copy(alpha=.45f),Offset(w*.14f,h*.16f),Offset(w*.86f,h*.84f),1.dp.toPx())}
        }
    }
}
