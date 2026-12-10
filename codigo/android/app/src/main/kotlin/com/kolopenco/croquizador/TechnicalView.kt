package com.kolopenco.croquizador

import android.graphics.Paint
import android.graphics.BitmapFactory
import androidx.compose.runtime.*
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.gestures.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.spring
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import kotlinx.coroutines.launch
import androidx.compose.foundation.BorderStroke
import androidx.compose.material3.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.Alignment
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.drawscope.*
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.zIndex
import androidx.compose.ui.text.font.FontWeight
import com.google.gson.JsonObject
import com.kolopenco.croquizador.core.*
import java.io.File
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlin.math.*

/** Alturas en que se reparten las cotas de los tramos para que no se pisen. */
private fun sideLanes(elements:List<JsonObject>,s:Float,d:Float):Int {
    val lanes=mutableListOf<MutableList<Pair<Double,Double>>>();var x=0.0
    for(e in elements){val w=PartModel.length(e)*s;val c=x+w/2;val half=PartModel.fmt(PartModel.length(e)).length*3.6*d+5*d;x+=w;(lanes.firstOrNull{l->l.none{c-half<it.second&&c+half>it.first}}?:mutableListOf<Pair<Double,Double>>().also{lanes.add(it)}).add((c-half) to (c+half))}
    return lanes.size
}
/** Escala de la vista lateral. Con cuatro o más alturas de cotas encoge algo la pieza, siempre con un tope. */
private fun sideScale(elements:List<JsonObject>,width:Float,height:Float,d:Float):Float {
    val total=elements.sumOf{PartModel.length(it)};val maxD=elements.maxOf{PartModel.outer(it)}
    fun at(room:Float)=min((width-64*d)/total,(height-room*d)/maxD).toFloat().coerceAtLeast(.01f)
    val s=at(108f);return if(sideLanes(elements,s,d)>3)at(136f) else s
}
/** Miniatura del catálogo, sin cotas: el piñón de frente y el eje de perfil. */
@Composable fun PartThumb(p:JsonObject,modifier:Modifier) {
    val elements=p.list("Elements").map{it.asJsonObject};val crown=AssemblyMath.crowns(p).maxByOrNull{PartModel.outer(it)}
    if(crown!=null)Canvas(modifier){val c=Offset(size.width/2,size.height/2);val s=min(size.width,size.height)*.9f/PartModel.outer(crown).toFloat();val path=Path();PartModel.toothPoints(crown).forEachIndexed{i,q->val x=c.x+q.first.toFloat()*s;val y=c.y+q.second.toFloat()*s;if(i==0)path.moveTo(x,y)else path.lineTo(x,y)};path.close();drawPath(path,Color(0xFFD9E8F3));drawPath(path,Navy,style=Stroke(1.1.dp.toPx()))
        val bore=PartModel.bore(p,crown).toFloat()*s;if(bore>0){drawCircle(Color.White,bore/2,c);drawCircle(Navy,bore/2,c,style=Stroke(1.1.dp.toPx()))}}
    else if(elements.isNotEmpty())Canvas(modifier){val s=min(size.width*.94f/PartModel.total(p).toFloat(),size.height*.8f/elements.maxOf{PartModel.outer(it)}.toFloat());var x=(size.width-PartModel.total(p).toFloat()*s)/2
        for(e in elements){val w=PartModel.length(e).toFloat()*s;val h=PartModel.outer(e).toFloat()*s;drawRect(Color(0xFFD9E8F3),Offset(x,size.height/2-h/2),Size(w,h));drawRect(Navy,Offset(x,size.height/2-h/2),Size(w,h),style=Stroke(1.1.dp.toPx()));x+=w}}
}

@Composable fun TechnicalView(p:JsonObject,face:String,side:Boolean,modifier:Modifier,selectedId:String?=null,onPick:((String)->Unit)?=null) {
    var zoom by remember { mutableFloatStateOf(1f) };var pan by remember { mutableStateOf(Offset.Zero) }
    val transform=rememberTransformableState { z,offset,_->zoom=(zoom*z).coerceIn(1f,5f);pan=if(zoom>1)pan+offset else Offset.Zero }
    val density=LocalDensity.current;val doc by rememberUpdatedState(p);val pickNow by rememberUpdatedState(onPick)
    Canvas(modifier.clipToBounds().transformable(transform).pointerInput(side){detectTapGestures(onDoubleTap={zoom=1f;pan=Offset.Zero},onTap={tap->val cb=pickNow;val list=doc.list("Elements").map{it.asJsonObject}
        if(cb!=null&&side&&list.isNotEmpty()){val d=density.density;val c=Offset(size.width/2f,size.height/2f);val pt=(tap-pan-c)/zoom+c;val total=PartModel.total(doc)
            val s=sideScale(list,size.width.toFloat(),size.height.toFloat(),d);val start=(size.width-total.toFloat()*s)/2;elementAt(doc,((pt.x-start)/s).toDouble())?.let(cb)}})}) {
        val elements=p.list("Elements").map { it.asJsonObject };if(elements.isEmpty())return@Canvas
        val d=density.density;val ink=Color(0xFF233F54);val light=Color(0xFFDCE8F1);val line=Color(0xFF4485B5)
        val paint=Paint(Paint.ANTI_ALIAS_FLAG).apply { color=android.graphics.Color.rgb(25,78,119);textSize=12*d;typeface=android.graphics.Typeface.create("sans-serif-medium",android.graphics.Typeface.NORMAL) }
        fun DrawScope.text(s:String,x:Float,y:Float,center:Boolean=false){drawContext.canvas.nativeCanvas.drawText(s,if(center)x-paint.measureText(s)/2 else x,y,paint)}
        fun DrawScope.dim(a:Float,b:Float,y:Float,label:String,below:Boolean=false){drawLine(line,Offset(a,y),Offset(b,y),.9f*d);for(x in listOf(a,b))drawLine(line,Offset(x,y-3*d),Offset(x,y+3*d),.9f*d);text(label,(a+b)/2,if(below)y+16*d else y-5*d,true)}
        withTransform({translate(pan.x,pan.y);scale(zoom,zoom,Offset(size.width/2,size.height/2))}) {
            if(side) {
                val total=PartModel.total(p);val maxD=elements.maxOf { PartModel.outer(it) };val s=sideScale(elements,size.width,size.height,d)
                val start=(size.width-total.toFloat()*s)/2;val cy=size.height/2+6*d
                drawLine(Color.Gray,Offset(8*d,cy),Offset(size.width-8*d,cy),.7f*d,pathEffect=PathEffect.dashPathEffect(floatArrayOf(5*d,4*d)))
                val pitch=(if(sideLanes(elements,s,d)>2)14.5f else 18f)*d;var x=start;val occupied=Array(6){mutableListOf<Pair<Float,Float>>()}
                for(e in elements) {
                    val w=PartModel.length(e).toFloat()*s;val h=PartModel.outer(e).toFloat()*s;val top=cy-h/2
                    val chosen=selectedId!=null&&e.text("Id")==selectedId;drawRect(if(chosen)Color(0xFFBBDCF5) else light,Offset(x,top),Size(w,h));drawRect(if(chosen)Blue else ink,Offset(x,top),Size(w,h),style=Stroke((if(chosen)2.2f else 1.3f)*d))
                    val bore=PartModel.bore(p,e).toFloat()*s
                    if(bore>0){drawRect(Color.White,Offset(x,cy-bore/2),Size(w,bore));for(y in listOf(cy-bore/2,cy+bore/2))drawLine(ink,Offset(x,y),Offset(x+w,y),.9f*d,pathEffect=PathEffect.dashPathEffect(floatArrayOf(5*d,3*d)))}
                    if(e.text("Type")=="crown")for(f in listOf(.12f,.2f,.8f,.88f))drawLine(ink.copy(alpha=.55f),Offset(x,top+h*f),Offset(x+w,top+h*f),.75f*d)
                    val caption=PartModel.fmt(PartModel.length(e));val cx=x+w/2;val half=paint.measureText(caption)/2+5*d
                    val lane=occupied.indexOfFirst { list->list.none { cx-half<it.second && cx+half>it.first } }.coerceAtLeast(0);occupied[lane].add((cx-half) to (cx+half))
                    val y=cy-maxD.toFloat()*s/2-16*d-lane*pitch
                    for(xx in listOf(x,x+w))drawLine(line.copy(alpha=.6f),Offset(xx,top-3*d),Offset(xx,y),.6f*d)
                    dim(x,x+w,y,caption);x+=w
                }
                var at=0.0
                for(e in elements){for(node in p.list("ShaftKeyways").filter { it.asJsonObject.text("ElementId")==e.text("Id") }) {
                    val k=node.asJsonObject;val a=k.number("Angle")*PI/180;val x1=start+(at+k.number("LocalAxial")).toFloat()*s;val len=k.number("Length").toFloat()*s
                    val visible=sin(a)>=-.05;val y=cy-(cos(a)*e.number("Diameter")/2).toFloat()*s
                    if(abs(sin(a))>.5){val width=k.number("Width").toFloat()*s;drawRoundRect(if(visible)Color.White else light,Offset(x1,y-width/2),Size(len,width),CornerRadius(width/2),style=Fill);drawRoundRect(ink,Offset(x1,y-width/2),Size(len,width),CornerRadius(width/2),style=Stroke(.9f*d,pathEffect=if(visible)null else PathEffect.dashPathEffect(floatArrayOf(4*d,3*d))))}
                    else {val depth=k.number("Depth").toFloat()*s;val yy=if(cos(a)>0)y else y-depth;drawRect(Color.White,Offset(x1,yy),Size(len,depth));drawRect(ink,Offset(x1,yy),Size(len,depth),style=Stroke(.9f*d))}
                };at+=PartModel.length(e)}
                dim(start,start+total.toFloat()*s,cy+maxD.toFloat()*s/2+21*d,"L ${PartModel.fmt(total)}",true)
            } else {
                val maxD=elements.maxOf { PartModel.outer(it)*(if(it.text("Section")=="square"&&it.text("Type")=="body")sqrt(2.0)else 1.0) }
                val s=min(size.width-55*d,size.height-64*d)/maxD.toFloat();val c=Offset(size.width/2,size.height/2)
                drawLine(Color.Gray,Offset(8*d,c.y),Offset(size.width-8*d,c.y),.7f*d,pathEffect=PathEffect.dashPathEffect(floatArrayOf(4*d,4*d)));drawLine(Color.Gray,Offset(c.x,12*d),Offset(c.x,size.height-12*d),.7f*d,pathEffect=PathEffect.dashPathEffect(floatArrayOf(4*d,4*d)))
                val near=if(face=="right")elements.reversed()else elements
                for(e in near.reversed()) {
                    val dia=PartModel.outer(e).toFloat()*s
                    if(e.text("Type")=="crown"&&e.text("Family") in listOf("chain","gear")){
                        val points=PartModel.toothPoints(e);val path=Path();points.forEachIndexed { i,xy->val x=c.x+xy.first.toFloat()*s;val y=c.y+xy.second.toFloat()*s;if(i==0)path.moveTo(x,y)else path.lineTo(x,y) };path.close();drawPath(path,light);drawPath(path,ink,style=Stroke(1.2f*d))
                    } else if(e.text("Section")=="square"&&e.text("Type")=="body"){drawRect(light,Offset(c.x-dia/2,c.y-dia/2),Size(dia,dia));drawRect(ink,Offset(c.x-dia/2,c.y-dia/2),Size(dia,dia),style=Stroke(1.2f*d))}
                    else {drawCircle(light,dia/2,c);drawCircle(ink,dia/2,c,style=Stroke(1.2f*d))}
                }
                val faceBore=PartModel.bore(p,near.first()).toFloat()*s
                if(faceBore>0){drawCircle(Color.White,faceBore/2,c);drawCircle(ink,faceBore/2,c,style=Stroke(1.2f*d))
                    if(p.flag("Keyway")||p.flag("ShaftInternalKeyway")){val w=p.number("KeyWidth").toFloat()*s;val depth=p.number("KeyDepth").toFloat()*s;val y=c.y-sqrt((faceBore/2).pow(2)-(w/2).pow(2).coerceAtMost((faceBore/2).pow(2)));drawRect(Color.White,Offset(c.x-w/2,y-depth),Size(w,depth+2*d));drawRect(ink,Offset(c.x-w/2,y-depth),Size(w,depth),style=Stroke(1.1f*d))}
                }
                for(node in p.list("ShaftKeyways")) {
                    val k=node.asJsonObject;val idx=near.indexOfFirst { it.text("Id")==k.text("ElementId") };if(idx<0)continue;val e=near[idx];val radius=e.number("Diameter")/2;val depth=k.number("Depth")
                    if(near.take(idx).any { PartModel.outer(it)/2>=radius-depth })continue
                    val angle=(k.number("Angle")-90)*PI/180;val r=(radius-depth/2).toFloat()*s;val center=Offset(c.x+cos(angle).toFloat()*r*(if(face=="right")-1 else 1),c.y+sin(angle).toFloat()*r);val w=k.number("Width").toFloat()*s
                    rotate(k.number("Angle").toFloat()*(if(face=="right")-1 else 1),center){drawRect(Color.White,Offset(center.x-w/2,center.y-depth.toFloat()*s/2),Size(w,depth.toFloat()*s));drawRect(ink,Offset(center.x-w/2,center.y-depth.toFloat()*s/2),Size(w,depth.toFloat()*s),style=Stroke(.9f*d))}
                }
                val square=near.first().text("Section")=="square"&&near.first().text("Type")=="body"
                val dimValue=if(square)near.first().number("Diameter")else maxD
                val span=dimValue.toFloat()*s;dim(c.x-span/2,c.x+span/2,15*d,(if(square)"□ " else "Ø máx. ")+PartModel.fmt(dimValue))
                if(faceBore>0)dim(c.x-faceBore/2,c.x+faceBore/2,size.height-25*d,"Ø ${PartModel.fmt(PartModel.bore(p,near.first()))}",true)
            }
        }
    }
}

/** Tarjetas reordenables. Se arrastra al instante desde el asa (⋮⋮) o con pulsación larga en la tarjeta;
 *  la tarjeta salta al pasar la MITAD de la vecina y acompaña al dedo durante todo el gesto. */
@Composable fun AxialProfile(vm:AppState,p:JsonObject) {
    var remove by remember { mutableStateOf(false) }
    val density=LocalDensity.current;val step=with(density){166.dp.toPx()};val haptic=LocalHapticFeedback.current;val scope=rememberCoroutineScope()
    val elements=p.list("Elements").map { it.asJsonObject }
    Column(Modifier.fillMaxWidth()) {
        Row(Modifier.fillMaxWidth().padding(horizontal=10.dp),verticalAlignment=Alignment.CenterVertically){Column(Modifier.weight(1f)){Text("Perfil axial",fontWeight=FontWeight.SemiBold,fontSize=14.sp);if(!vm.readOnly&&elements.size>1)Text("Arrastra el asa",fontSize=11.sp,color=Navy.copy(alpha=.6f),maxLines=1)};Pill("Cuerpo",Ico.plus,enabled=!vm.readOnly&&!vm.busy){vm.add()};if(p.text("DocumentType")=="sprocket")Pill("Corona",Ico.plus,Modifier.padding(start=7.dp),enabled=!vm.readOnly&&!vm.busy){vm.add(true)};Pill("",Ico.trash,Modifier.padding(start=7.dp).semantics{contentDescription="Eliminar elemento"},danger=true,enabled=!vm.readOnly&&!vm.busy&&elements.size>1){remove=true}}
        LazyRow(Modifier.fillMaxWidth().height(142.dp),contentPadding=PaddingValues(horizontal=10.dp,vertical=6.dp),horizontalArrangement=Arrangement.spacedBy(8.dp)) {
            itemsIndexed(elements,key={_,it->it.text("Id")}) { index,e->
                val id=e.text("Id");var drag by remember(id){mutableFloatStateOf(0f)};var dragging by remember(id){mutableStateOf(false)}
                val settle=remember(id){Animatable(0f)};val at by rememberUpdatedState(index);val count by rememberUpdatedState(elements.size)
                val begin={dragging=true;drag=0f;vm.selectedId=id;haptic.performHapticFeedback(HapticFeedbackType.LongPress)}
                val finish={val from=drag;dragging=false;drag=0f;scope.launch{settle.snapTo(from);settle.animateTo(0f,spring(stiffness=Spring.StiffnessMediumLow))};Unit}
                val moveBy={dx:Float->drag+=dx
                    if(abs(drag)>step/2){val direction=if(drag>0)1 else -1
                        if(at+direction in 0 until count){vm.move(id,direction);drag-=direction*step;haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)}
                        else drag=drag.coerceIn(-step/2,step/2)}}
                val selected=vm.selectedId==id
                Card(onClick={vm.select(id)},modifier=Modifier.testTag("axial-card-$index").width(158.dp).fillMaxHeight().then(if(dragging)Modifier else Modifier.animateItem()).zIndex(if(dragging)1f else 0f).graphicsLayer { translationX=if(dragging)drag else settle.value;if(dragging){scaleX=1.04f;scaleY=1.04f;shadowElevation=16f} }.pointerInput(id,vm.readOnly){if(!vm.readOnly)detectDragGesturesAfterLongPress(onDragStart={begin()},onDragEnd={finish()},onDragCancel={finish()}){change,amount->change.consume();moveBy(amount.x)}},border=BorderStroke(if(selected)2.dp else 1.dp,if(selected)Blue else Color(0xFFCCDDEB)),colors=CardDefaults.cardColors(containerColor=if(selected)Color(0xFFE7F3FC)else Color.White)) {
                    Column(Modifier.padding(start=9.dp,bottom=8.dp)){
                        Row(verticalAlignment=Alignment.CenterVertically){
                            Text(if(e.text("Type")=="crown")"CORONA" else if(e.text("Section")=="square")"TRAMO CUADRADO" else "CUERPO / TRAMO",Modifier.weight(1f),fontSize=10.sp,color=Blue)
                            if(!vm.readOnly)Canvas(Modifier.size(width=40.dp,height=30.dp).pointerInput(id){detectDragGestures(onDragStart={begin()},onDragEnd={finish()},onDragCancel={finish()}){change,amount->change.consume();moveBy(amount.x)}}){val r=1.7.dp.toPx();for(ix in 0..1)for(iy in 0..2)drawCircle(if(dragging)Blue else Navy.copy(alpha=.55f),r,Offset(size.width/2+(ix-.5f)*7.dp.toPx(),size.height/2+(iy-1)*6.dp.toPx()))}
                        }
                        Text(PartModel.title(e),Modifier.padding(end=9.dp),fontSize=13.sp,fontWeight=FontWeight.SemiBold,maxLines=2);Spacer(Modifier.height(3.dp));Miniature(e,Modifier.weight(1f).fillMaxWidth().padding(end=9.dp))
                    }
                }
            }
        }
    }
    if(remove)Ask("Eliminar elemento",{remove=false},{Btn("Cancelar"){remove=false};Btn("Eliminar",Ico.trash,look=Look.Danger){remove=false;vm.removeSelected()}}){Say("También se eliminarán sus chaveteros. Las posiciones del resto se recalcularán con el perfil axial.")}
}
@Composable fun Miniature(e:JsonObject,modifier:Modifier) {
    Canvas(modifier) { val center=Offset(size.width/2,size.height/2);val s=min(size.width,size.height)*.7f;val top=center.y-s*.32f;val left=center.x-s*.35f
        if(e.text("Type")=="crown"){val points=PartModel.toothPoints(e);val scale=s/PartModel.outer(e).toFloat();val path=Path();points.forEachIndexed { i,xy->val x=center.x+xy.first.toFloat()*scale;val y=center.y+xy.second.toFloat()*scale;if(i==0)path.moveTo(x,y)else path.lineTo(x,y) };path.close();drawPath(path,Color(0xFFD9E8F3));drawPath(path,Navy,style=Stroke(1.3f));drawCircle(Color.White,s*.12f,center);drawCircle(Navy,s*.12f,center,style=Stroke(1f))}
        else if(e.text("Section")=="square"){val path=Path().apply {moveTo(left,top);lineTo(left+s*.2f,top-s*.16f);lineTo(left+s*.9f,top-s*.16f);lineTo(left+s*.7f,top);close()};drawRect(Color(0xFFD9E8F3),Offset(left,top),Size(s*.7f,s*.7f));drawRect(Navy,Offset(left,top),Size(s*.7f,s*.7f),style=Stroke(1.2f));drawPath(path,Color(0xFFEDF5FC));drawPath(path,Navy,style=Stroke(1.2f));drawLine(Navy,Offset(left+s*.7f,top+s*.7f),Offset(left+s*.9f,top+s*.54f),1.2f);drawLine(Navy,Offset(left+s*.9f,top-s*.16f),Offset(left+s*.9f,top+s*.54f),1.2f)}
        else {drawRect(Color(0xFFD9E8F3),Offset(left,top),Size(s*.7f,s*.65f));drawLine(Navy,Offset(left,top),Offset(left,top+s*.65f),1.2f);drawLine(Navy,Offset(left+s*.7f,top),Offset(left+s*.7f,top+s*.65f),1.2f);for(y in listOf(top,top+s*.65f)){drawOval(Color(0xFFEEF6FC),Offset(left,y-s*.12f),Size(s*.7f,s*.24f));drawOval(Navy,Offset(left,y-s*.12f),Size(s*.7f,s*.24f),style=Stroke(1.2f))}}
    }
}
@Composable fun PhotoPreview(vm:AppState,p:JsonObject) {
    val ref=p.text("PhotoPath")
    val bitmap by produceState<ImageBitmap?>(null,ref) { value=withContext(Dispatchers.IO){try{if(!ref.startsWith("photo:"))null else {val name=ref.substring(6);require(name.matches(Regex("[0-9a-f]{64}\\.(png|jpg|jpeg|bmp)")));val f=File(vm.repository.photoFolder,name);val options=BitmapFactory.Options().also { it.inJustDecodeBounds=true };BitmapFactory.decodeFile(f.path,options);options.inSampleSize=maxOf(1,options.outWidth/600,options.outHeight/600);options.inJustDecodeBounds=false;BitmapFactory.decodeFile(f.path,options)?.asImageBitmap()}}catch(e:Exception){null}} }
    if(bitmap!=null)Image(bitmap!!,"Foto real de la pieza",Modifier.fillMaxWidth().height(160.dp))else Text("Foto real · opcional",fontSize=12.sp,color=Navy.copy(alpha=.6f))
}
