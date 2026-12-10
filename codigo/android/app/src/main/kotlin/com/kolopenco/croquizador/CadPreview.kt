package com.kolopenco.croquizador

import android.graphics.Paint
import android.graphics.RectF
import androidx.compose.runtime.*
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.gestures.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.graphics.drawscope.withTransform
import androidx.compose.ui.input.pointer.pointerInput
import com.google.gson.JsonObject

/** Proyección exacta del sólido. En la vista lateral resalta el elemento seleccionado y, si se pasa onPick,
 *  tocar un cuerpo devuelve su Id (se invierte el zoom/desplazamiento para hallar la posición axial). */
@Composable fun CadPreview(p:JsonObject,view:String,data:JsonObject,modifier:Modifier,selectedId:String?=null,onPick:((String)->Unit)?=null){var zoom by remember{mutableFloatStateOf(1f)};var pan by remember{mutableStateOf(Offset.Zero)};val transform=rememberTransformableState{z,offset,_->zoom=(zoom*z).coerceIn(1f,6f);pan=if(zoom>1)pan+offset else Offset.Zero}
    val doc by rememberUpdatedState(p);val info by rememberUpdatedState(data);val pickNow by rememberUpdatedState(onPick)
    Canvas(modifier.clipToBounds().transformable(transform).pointerInput(view){detectTapGestures(onDoubleTap={zoom=1f;pan=Offset.Zero},onTap={tap->val cb=pickNow
        if(cb!=null&&view=="side"){val c=Offset(size.width/2f,size.height/2f);val pt=(tap-pan-c)/zoom+c;val f=CadDrawing.frame(view,info,RectF(12f,12f,size.width/density-12f,size.height/density-12f));elementAt(doc,((pt.x/density-f.tx)/f.scale).toDouble())?.let(cb)}})}){
        withTransform({translate(pan.x,pan.y);scale(zoom,zoom,center)}){val c=drawContext.canvas.nativeCanvas;c.save();c.scale(density,density);val target=RectF(12f,12f,size.width/density-12f,size.height/density-12f)
            if(selectedId!=null&&view=="side")axialRange(p,selectedId)?.let{(a,b)->val f=CadDrawing.frame(view,data,target);val band=Paint().apply{color=0x301783CD};c.drawRect(f.tx+a.toFloat()*f.scale,target.top,f.tx+b.toFloat()*f.scale,target.bottom,band)}
            CadDrawing.draw(c,p,view,data,target,true,CadDrawing.TEXT);c.restore()}}
}
