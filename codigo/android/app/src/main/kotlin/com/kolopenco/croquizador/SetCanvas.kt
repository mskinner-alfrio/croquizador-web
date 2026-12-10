package com.kolopenco.croquizador

import android.graphics.Paint
import android.graphics.RectF
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.drawscope.*
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChange
import androidx.compose.ui.input.pointer.positionChanged
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.*
import com.kolopenco.croquizador.core.*
import kotlin.math.*

private val ChainColors=listOf(Color(0xFF2B3A48),Color(0xFFD8642F),Color(0xFF1D9E75),Color(0xFF7F77DD),Color(0xFFBA7517),Color(0xFFD4537E))
internal val DriveInk=Color(0xFFC24E14)
internal val MarkInk=Color(0xFFB3261E)
private val MarkGap=17.dp
private val Sheet=Color(0xFFF7FAFC)
internal fun chainColor(i:Int)=ChainColors[i.mod(ChainColors.size)]

/** Parte visible (recortada) de la foto, en mm. */
internal data class PhotoBox(val x:Double,val y:Double,val w:Double,val h:Double)
internal fun visible(p:AsmPhoto,aspect:Double)=PhotoBox(p.x+p.cropX*p.width,p.y+p.cropY*p.width*aspect,p.cropW*p.width,p.cropH*p.width*aspect)
internal fun corners(b:PhotoBox)=listOf(P2(b.x,b.y),P2(b.x+b.w,b.y),P2(b.x,b.y+b.h),P2(b.x+b.w,b.y+b.h))
internal fun bounds(a:Assembly,resolve:PartResolver,photo:PhotoBox?,marks:Boolean=true):RectF? {
    var r:RectF?=null
    fun add(x0:Double,y0:Double,x1:Double,y1:Double){val q=r;if(q==null)r=RectF(x0.toFloat(),y0.toFloat(),x1.toFloat(),y1.toFloat())else q.union(x0.toFloat(),y0.toFloat(),x1.toFloat(),y1.toFloat())}
    for(n in a.nodes){val q=AssemblyMath.radius(n,resolve);add(n.x-q,n.y-q,n.x+q,n.y+q);if(marks)add(n.x+n.markDx-15,n.y+n.markDy-15,n.x+n.markDx+15,n.y+n.markDy+15)}
    photo?.let{add(it.x,it.y,it.x+it.w,it.y+it.h)};return r
}
/** Dónde se ve la marca respecto al centro, en mm: como en Windows, nunca encima de su rueda aunque el croquis esté muy reducido. */
internal fun markOffset(n:AsmNode,resolve:PartResolver,zoom:Float,gap:Float):P2 {
    val d=P2(n.markDx,n.markDy);val min=AssemblyMath.radius(n,resolve)+gap/zoom;return if(d.length>=min)d else if(d.length<1e-6)P2(-min,0.0) else d*(min/d.length)
}
internal fun fit(r:RectF?,width:Float,height:Float,margin:Float):SetView {
    val box=r?.takeIf{it.width()>1&&it.height()>1}?:RectF(-300f,-200f,300f,200f);val z=min((width-2*margin)/box.width(),(height-2*margin)/box.height()).coerceIn(.02f,20f)
    return SetView(z,Offset(width/2f-box.centerX()*z,height/2f-box.centerY()*z))
}

/** Foto de fondo, solo su parte recortada. */
internal fun DrawScope.drawPhoto(p:AsmPhoto,img:ImageBitmap,aspect:Double,v:SetView) {
    val r=visible(p,aspect)
    drawImage(img,IntOffset((p.cropX*img.width).toInt(),(p.cropY*img.height).toInt()),IntSize(max(1,(p.cropW*img.width).toInt()),max(1,(p.cropH*img.height).toInt())),
        IntOffset((r.x*v.zoom+v.origin.x).roundToInt(),(r.y*v.zoom+v.origin.y).roundToInt()),IntSize(max(1,(r.w*v.zoom).roundToInt()),max(1,(r.h*v.zoom).roundToInt())),alpha=p.opacity.toFloat())
}
@Composable fun SetPreview(vm:AppState,a:Assembly,modifier:Modifier) {
    val s=vm.sets;val teeth=remember{mutableMapOf<String,Path>()};val layouts=remember(a,vm.documents){a.chains.mapNotNull{c->AssemblyMath.layout(c,a,s.resolve)?.let{c to it}}}
    Canvas(modifier.background(Sheet,RoundedCornerShape(8.dp))){drawSet(a,s.resolve,layouts,fit(bounds(a,s.resolve,null,false),size.width,size.height,6.dp.toPx()),teeth,small=true)}
}
/** Dibujo de la tarjeta de Inicio: dos piñones unidos por una cadena. */
@Composable fun SetIcon(modifier:Modifier) {
    val wheels=remember{listOf(13 to P2(0.0,0.0),22 to P2(95.0,-38.0)).map{(z,c)->Triple("$z",c,PartModel.create("sprocket","P-0001").also{p->AssemblyMath.crowns(p).forEach{it.addProperty("Teeth",z);it.addProperty("OuterDiameter",0)}})}}
    val resolve:PartResolver=remember{{n->wheels.first{it.first==n.partId}.third}}
    val a=remember{Assembly(nodes=wheels.map{(id,c,_)->AsmNode(id,partId=id,x=c.x,y=c.y)},chains=listOf(AsmChain(color=1,stops=wheels.map{ChainStop(it.first)})))}
    val layouts=remember{a.chains.mapNotNull{c->AssemblyMath.layout(c,a,resolve)?.let{c to it}}};val teeth=remember{mutableMapOf<String,Path>()}
    Canvas(modifier){drawSet(a,resolve,layouts,fit(bounds(a,resolve,null,false),size.width,size.height,3.dp.toPx()),teeth,small=true)}
}

/** Sentido de giro para los textos; las flechas circulares de la fuente del móvil se leen mal. */
@Composable fun TurnIcon(clockwise:Boolean,modifier:Modifier)=Canvas(modifier.semantics{contentDescription=if(clockwise)"a derechas" else "a izquierdas"}) {
    val sign=if(clockwise)1f else -1f;val r=size.minDimension*.36f;val c=Offset(size.width/2,size.height/2);val w=size.minDimension*.11f
    // Tres cuartos de vuelta desde abajo, con la punta arriba.
    drawArc(DriveInk,90f,235f*sign,false,c-Offset(r,r),Size(2*r,2*r),style=Stroke(w,cap=StrokeCap.Round))
    val a=Math.toRadians((90+235*sign).toDouble());val tip=c+Offset(cos(a).toFloat()*r,sin(a).toFloat()*r);val d=Offset(-sin(a).toFloat(),cos(a).toFloat())*sign;val n=Offset(-d.y,d.x)*(r*.6f);val p=tip+d*(r*.75f)
    drawPath(Path().apply{moveTo(p.x,p.y);lineTo(tip.x+n.x,tip.y+n.y);lineTo(tip.x-n.x,tip.y-n.y);close()},DriveInk)
}

@Composable fun SetCanvas(vm:AppState,a:Assembly,photo:ImageBitmap?,aspect:Double,modifier:Modifier) {
    val s=vm.sets;val teeth=remember{mutableMapOf<String,Path>()}
    val aspectNow=rememberUpdatedState(aspect)
    val draft=s.chain?.let{AssemblyMath.layout(AsmChain(stops=it.stops),a,s.resolve)}
    Canvas(modifier.clipToBounds().background(Sheet).testTag("set-canvas").pointerInput(a.documentId){awaitEachGesture{
        val down=awaitFirstDown();val start=down.position;var moved=false;var multi=false
        fun world(p:Offset):P2{val v=s.view?:SetView(1f,Offset.Zero);return P2(((p.x-v.origin.x)/v.zoom).toDouble(),((p.y-v.origin.y)/v.zoom).toDouble())}
        fun onMark(n:AsmNode):Boolean{val v=s.view?:return false;val d=markOffset(n,s.resolve,v.zoom,MarkGap.toPx());return (Offset((n.x+d.x).toFloat(),(n.y+d.y).toFloat())*v.zoom+v.origin-start).getDistance()<22.dp.toPx()}
        val w0=world(start);val now=s.doc?:return@awaitEachGesture
        val hit=now.nodes.lastOrNull{hypot(it.x-w0.x,it.y-w0.y)<=max(AssemblyMath.radius(it,s.resolve),20.dp.toPx()/(s.view?.zoom?:1f).toDouble())}
        // Solo se arrastra lo que ya está seleccionado: así, al desplazar el plano no se mueve nada sin querer.
        val grabbed=if(s.chain==null&&!s.photoMode)s.node else null;val mark=grabbed!=null&&onMark(grabbed);val wheel=!mark&&grabbed!=null&&hit?.id==grabbed.id
        val offset=if(mark)markOffset(grabbed,s.resolve,s.view!!.zoom,MarkGap.toPx()) else P2(0.0,0.0)
        // Con la escala o el recorte abiertos se arrastran sus puntos; fuera de ellos se mueve el plano, no la foto.
        val tool=if(s.photoMode)s.photoTool else "";val reach=32.dp.toPx()
        fun near(points:List<P2>):Int?{val v=s.view?:return null;return points.mapIndexed{i,q->i to (Offset(q.x.toFloat(),q.y.toFloat())*v.zoom+v.origin-start).getDistance()}.filter{it.second<reach}.minByOrNull{it.second}?.first}
        fun onPlan(p:AsmPhoto,f:P2)=P2(p.x+f.x*p.width,p.y+f.y*p.width)
        val ph=now.photo;val grip=if(ph==null||!ph.visible)null else if(tool=="crop")near(corners(visible(ph,aspectNow.value))) else if(tool=="scale")near(s.scalePoints.map{onPlan(ph,it)}) else null
        val from=if(grip==null||ph==null)null else if(tool=="crop")corners(visible(ph,aspectNow.value))[grip] else onPlan(ph,s.scalePoints[grip])
        do {
            val e=awaitPointerEvent();val pressed=e.changes.filter{it.pressed}
            if(pressed.size>=2) {
                multi=true;val z=e.calculateZoom();val pan=e.calculatePan();val c=e.calculateCentroid(useCurrent=false);val v=s.view
                if(v!=null&&c!=Offset.Unspecified) {
                    if(s.photoMode&&tool.isEmpty()){val w=world(c);s.photo("foto"){it.scaled(w.x,w.y,z.toDouble()).let{q->q.copy(x=q.x+pan.x/v.zoom,y=q.y+pan.y/v.zoom)}}}
                    else{val zoom=(v.zoom*z).coerceIn(.02f,20f);s.view=SetView(zoom,c+pan-(c-v.origin)*(zoom/v.zoom))}
                }
            } else if(!multi&&pressed.size==1) {
                val p=pressed[0].position;if(!moved&&(p-start).getDistance()>viewConfiguration.touchSlop)moved=true
                if(moved){val v=s.view;val d=pressed[0].positionChange();val w=world(p)
                    if(from!=null&&grip!=null&&ph!=null){val q=P2(from.x+w.x-w0.x,from.y+w.y-w0.y);if(tool=="crop")s.cropTo(grip,q,aspectNow.value)else s.scalePoints=s.scalePoints.toMutableList().also{it[grip]=P2((q.x-ph.x)/ph.width,(q.y-ph.y)/ph.width)}}
                    else if(wheel)s.move(grabbed.id,P2(grabbed.x+w.x-w0.x,grabbed.y+w.y-w0.y))
                    else if(mark)s.moveMark(grabbed.id,offset.x+w.x-w0.x,offset.y+w.y-w0.y)
                    else if(v!=null){if(s.photoMode&&tool.isEmpty())s.photo("foto"){it.copy(x=it.x+d.x/v.zoom,y=it.y+d.y/v.zoom)}else s.view=v.copy(origin=v.origin+d)}}
            }
            e.changes.forEach{if(it.positionChanged())it.consume()}
        } while(e.changes.any{it.pressed})
        s.endGesture()
        if(!moved&&!multi&&tool=="scale"&&grip==null&&ph!=null&&s.scalePoints.size<2&&visible(ph,aspectNow.value).let{w0.x in it.x..it.x+it.w&&w0.y in it.y..it.y+it.h})s.scalePoints=s.scalePoints+P2((w0.x-ph.x)/ph.width,(w0.y-ph.y)/ph.width)
        if(!moved&&!multi&&!s.photoMode){if(s.chain!=null)hit?.let{s.tapChain(it.id)}else s.selected=(hit?:now.nodes.lastOrNull{onMark(it)})?.id}
    }}) {
        val v=s.view?:return@Canvas
        a.photo?.takeIf{it.visible&&photo!=null}?.let{p->val r=visible(p,aspect)
            if(s.photoMode&&s.photoTool=="crop")drawPhoto(p.copy(cropX=0.0,cropY=0.0,cropW=1.0,cropH=1.0,opacity=p.opacity*.35),photo!!,aspect,v)
            drawPhoto(p,photo!!,aspect,v)
            if(s.photoMode)drawRect(Blue,Offset((r.x*v.zoom+v.origin.x).toFloat(),(r.y*v.zoom+v.origin.y).toFloat()),Size((r.w*v.zoom).toFloat(),(r.h*v.zoom).toFloat()),style=Stroke(2.dp.toPx()))}
        drawSet(a,s.resolve,s.layouts.filter{it.first.id!=s.chain?.id},v,teeth,s.motion,s.selected,s.chain,draft,a.photo?.visible==true&&photo!=null)
        a.photo?.takeIf{it.visible&&photo!=null&&s.photoMode}?.let{p->
            fun at(q:P2)=Offset(q.x.toFloat(),q.y.toFloat())*v.zoom+v.origin
            if(s.photoTool=="crop")corners(visible(p,aspect)).forEach{drawCircle(Color.White,11.dp.toPx(),at(it));drawCircle(Blue,11.dp.toPx(),at(it),style=Stroke(3.dp.toPx()))}
            if(s.photoTool=="scale"){val q=s.scalePoints.map{at(P2(p.x+it.x*p.width,p.y+it.y*p.width))};if(q.size==2){drawLine(Color.White,q[0],q[1],5.dp.toPx());drawLine(MarkInk,q[0],q[1],2.dp.toPx())}
                q.forEach{val k=11.dp.toPx();val g=3.dp.toPx();for((w,ink) in listOf(4.5f to Color.White,2f to MarkInk)){drawCircle(ink,k,it,style=Stroke(w.dp.toPx()));for(d in listOf(Offset(1f,0f),Offset(-1f,0f),Offset(0f,1f),Offset(0f,-1f)))drawLine(ink,it+d*g,it+d*(k*1.5f),w.dp.toPx())}}}
        }
    }
}

/** Dibuja el conjunto: ruedas, cadenas, giro y marcas. [teeth] guarda los perfiles ya calculados, en mm. */
internal fun DrawScope.drawSet(a:Assembly,resolve:PartResolver,layouts:List<Pair<AsmChain,ChainLayout>>,v:SetView,teeth:MutableMap<String,Path>,motion:Motion?=null,selected:String?=null,editing:ChainDraft?=null,draft:ChainLayout?=null,overPhoto:Boolean=false,small:Boolean=false) {
    val fillAlpha=if(overPhoto).45f else 1f;val line=(if(small).8f else 1.3f).dp.toPx()
    val draftColor=chainColor(a.chains.firstOrNull{it.id==editing?.id}?.color?:a.chains.size)
    fun at(x:Double,y:Double)=Offset((x*v.zoom+v.origin.x).toFloat(),(y*v.zoom+v.origin.y).toFloat())
    fun text(t:String,at:Offset,sp:Float,color:Color,halo:Boolean=false)=drawIntoCanvas{c->
        val p=Paint(Paint.ANTI_ALIAS_FLAG).apply{textSize=sp.sp.toPx();textAlign=Paint.Align.CENTER;isFakeBoldText=true};val y=at.y-(p.ascent()+p.descent())/2
        if(halo){p.style=Paint.Style.STROKE;p.strokeWidth=4.dp.toPx();p.strokeJoin=Paint.Join.ROUND;p.color=android.graphics.Color.WHITE;c.nativeCanvas.drawText(t,at.x,y,p);p.style=Paint.Style.FILL}
        p.color=color.toArgb();c.nativeCanvas.drawText(t,at.x,y,p)
    }
    fun arrow(tip:Offset,dir:Offset,size:Float,color:Color){val side=Offset(-dir.y,dir.x)*(size*.6f);val back=tip-dir*(size*1.3f);drawPath(Path().apply{moveTo(tip.x,tip.y);lineTo(back.x+side.x,back.y+side.y);lineTo(back.x-side.x,back.y-side.y);close()},color)}
    for(n in a.nodes) {
        val c=at(n.x,n.y);val part=if(n.isPart)resolve(n) else null;val r=(AssemblyMath.radius(n,resolve)*v.zoom).toFloat()
        if(part==null) {
            val ink=if(n.isPart)MarkInk else Color(0xFF6A7781);drawCircle(if(n.isPart)Color(0xFFFBE3E3) else Color(0xFFE3E7EA),r,c,alpha=fillAlpha);drawCircle(ink,r,c,style=Stroke(line))
            if(!n.isPart)drawCircle(ink,max(2f,r*.2f),c,style=Stroke(line))else if(!small)text("${n.partCode} no está",c,11f,MarkInk,true)
        } else {
            for(l in AssemblyMath.layers(part,n.flipped)) {
                val q=(l.diameter/2*v.zoom).toFloat()
                if(l.hidden)drawCircle(Navy.copy(alpha=.6f),q,c,style=Stroke(line*.8f,pathEffect=PathEffect.dashPathEffect(floatArrayOf(4.dp.toPx(),3.dp.toPx()))))
                else if(l.crown) {
                    val path=teeth.getOrPut(l.element.toString()){Path().apply{PartModel.toothPoints(l.element).forEachIndexed{i,(x,y)->if(i==0)moveTo(x.toFloat(),y.toFloat())else lineTo(x.toFloat(),y.toFloat())};close()}}
                    withTransform({translate(c.x,c.y);scale(v.zoom,v.zoom,Offset.Zero)}){drawPath(path,Color(0xFFD9E8F3),alpha=fillAlpha);drawPath(path,Navy,style=Stroke(line/v.zoom))}
                } else{drawCircle(Color(0xFFEDF4FA),q,c,alpha=fillAlpha);drawCircle(Navy,q,c,style=Stroke(line*.8f))}
            }
            val bore=max(if(small)1.5f.dp.toPx() else 3.dp.toPx(),(part.number("Bore")/2*v.zoom).toFloat());drawCircle(Color.White,bore,c,alpha=if(overPhoto).7f else 1f);drawCircle(Navy,bore,c,style=Stroke(line))
        }
        val ring=if(n.id==selected)Blue else if(editing?.stops?.any{it.nodeId==n.id}==true)draftColor else null
        if(ring!=null)drawCircle(ring,r+6.dp.toPx(),c,style=Stroke(2.5f.dp.toPx()))
    }
    fun chain(l:ChainLayout,color:Color,forward:Boolean?) {
        val w=(3.2f*sqrt(v.zoom*2.6f/density)).coerceIn(if(small)1.2f else 2f,6f).dp.toPx();val path=Path()
        l.arcs.forEachIndexed{i,arc->val f=at(arc.from.x,arc.from.y);path.moveTo(f.x,f.y);val r=(arc.radius*v.zoom).toFloat()
            val from=Math.toDegrees(atan2(arc.from.y-arc.center.y,arc.from.x-arc.center.x)).toFloat();val sweep=Math.toDegrees(arc.sweep).toFloat()
            if(arc.sweep>1e-4&&r>0)path.arcTo(Rect(at(arc.center.x,arc.center.y),r),from,if(arc.clockwise)sweep else -sweep,false)
            at(l.lines[i].second.x,l.lines[i].second.y).let{path.lineTo(it.x,it.y)}}
        drawPath(path,color,style=Stroke(w,pathEffect=if(small)null else PathEffect.dashPathEffect(floatArrayOf(w*1.3f,w*.55f))))
        if(forward!=null&&!small)for((p,q) in l.lines){val s=at(p.x,p.y);val e=at(q.x,q.y);val len=(e-s).getDistance();if(len<60.dp.toPx())continue;arrow(s+(e-s)*(if(forward).36f else .64f),(e-s)/len*(if(forward)1f else -1f),9.dp.toPx(),color)}
    }
    for((c,l) in layouts)chain(l,chainColor(c.color),motion?.forward?.get(c.id))
    if(draft!=null)chain(draft,draftColor,null)
    if(small)return
    if(motion!=null)for(n in a.nodes) {
        val m=motion.nodes[n.id]?:continue;val c=at(n.x,n.y);val r=max((AssemblyMath.radius(n,resolve)*v.zoom*.66).toFloat(),11.dp.toPx());val drive=n.id==motion.driveId
        val ink=if(n.id in motion.broken)MarkInk else if(drive)DriveInk else Color(0xFF0F5E98);val sign=if(m.clockwise)1f else -1f;val half=54f
        drawArc(ink,-90f-half*sign,2*half*sign,false,c-Offset(r,r),Size(2*r,2*r),style=Stroke((if(drive)3.4f else 2.4f).dp.toPx(),cap=StrokeCap.Round))
        val end=Math.toRadians(half*sign.toDouble());val head=(r*.22f).coerceIn(5.dp.toPx(),10.dp.toPx());val dir=Offset(cos(end).toFloat(),sin(end).toFloat())*sign
        arrow(c+Offset(sin(end).toFloat()*r,-cos(end).toFloat()*r)+dir*(head*1.1f),dir,head,ink)
        text(if(drive)"Tracción" else m.label,c+Offset(0f,max(r*.5f,12.dp.toPx())),12f,ink,true)
    }
    for(n in a.nodes) {
        val c=at(n.x,n.y);val off=markOffset(n,resolve,v.zoom,MarkGap.toPx());val p=at(n.x+off.x,n.y+off.y);val q=12.dp.toPx();val d=c-p;val len=d.getDistance();val ink=if(n.id==a.drive?.nodeId)DriveInk else MarkInk
        if(len>q)drawLine(ink,p+d*(q/len),c,1.dp.toPx());drawCircle(ink,2.dp.toPx(),c);drawCircle(Color.White,q,p);drawCircle(ink,q,p,style=Stroke(1.5f.dp.toPx()));text("${n.mark}",p,12f,ink)
    }
}
