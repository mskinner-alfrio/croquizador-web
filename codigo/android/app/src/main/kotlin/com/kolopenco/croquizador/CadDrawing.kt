package com.kolopenco.croquizador

import android.graphics.*
import androidx.core.graphics.PathParser
import com.google.gson.JsonObject
import com.kolopenco.croquizador.core.*
import kotlin.math.*

object CadDrawing {
    const val DIM=0xFF4C8FBC.toInt();const val TEXT=0xFF194E77.toInt()
    data class Frame(val view:String,val box:FloatArray,val target:RectF,val scale:Float){val tx=target.centerX()-(box[0]+box[2]/2)*scale;val ty=target.centerY()-(box[1]+box[3]/2)*scale;fun point(x:Double,y:Double)=PointF(tx+x.toFloat()*scale,ty+y.toFloat()*scale)}
    fun frame(view:String,data:JsonObject,target:RectF):Frame {val b=data.getAsJsonArray("box").map{it.asFloat}.toFloatArray();return Frame(view,b,target,min(target.width()/max(b[2],.001f),target.height()/max(b[3],.001f)))}
    fun paths(p:JsonObject,view:String,data:JsonObject,hidden:Boolean):List<String>{val rows=data.list(if(hidden)"hidden"else"visible").map{it.asString};if(!hidden)return rows
        if(view=="iso")return emptyList()
        if(view in setOf("left","right")){val radii=p.list("Elements").filter{it.asJsonObject.text("Type")=="body"}.map{it.asJsonObject.number("Diameter")/2}.distinct();val circles=linkedSetOf<Double>();for(path in rows){val arcs=Regex("[Aa]\\s+([0-9.eE+-]+)\\s+([0-9.eE+-]+)").findAll(path).toList();if(arcs.isNotEmpty()&&arcs.all{m->radii.any{abs(it-m.groupValues[1].toDouble())<.01&&abs(it-m.groupValues[2].toDouble())<.01}})arcs.forEach{m->circles.add(radii.first{abs(it-m.groupValues[1].toDouble())<.01})}};return circles.map{r->"M $r 0 A $r $r 0 1 0 -$r 0 A $r $r 0 1 0 $r 0 Z"}}
        var at=0.0;val crowns=p.list("Elements").mapNotNull{n->val e=n.asJsonObject;val a=at;at+=PartModel.length(e);if(e.text("Type")=="crown")Triple(a,at,e)else null}
        fun omit(a:Double,b:Double,y:Double):Boolean= crowns.any{(l,r,e)->
            val levels=mutableListOf(PartModel.bore(p,e)/2,-PartModel.bore(p,e)/2)
            if(p.flag("Keyway")||p.flag("ShaftInternalKeyway"))levels.add(-(PartModel.bore(p,e)/2+p.number("KeyDepth")))
            for(n in p.list("ExtraHoles")){val h=n.asJsonObject;if(h.text("ElementId")==e.text("Id")){val center=-h.number("Radius")*cos(h.number("Angle")*PI/180);val tr=Machining.tool(h,"Size");levels.add(center-tr);levels.add(center+tr)}}
            for(n in p.list("Recesses")){val c=n.asJsonObject;for(key in listOf("EntranceDiameter","BottomDiameter")){levels.add(c.number(key)/2);levels.add(-c.number(key)/2)}}
            min(a,b)>=l-.001&&max(a,b)<=r+.001&&levels.none{abs(y-it)<.001}
        }
        return rows.map{path->var x=0.0;var y=0.0;var sx=0.0;var sy=0.0;val out=StringBuilder()
            for(node in PathParser.createNodesFromPathData(path).orEmpty()){val kind=node.type;val a=node.params.map{it.toDouble()};val count=when(kind){'M','L'->2;'C'->6;'Q'->4;else->0}
                if(count>0){for(group in a.chunked(count)){val nx=group[count-2];val ny=group[count-1];val horizontal=kind!='M'&&abs(y-ny)<1e-5&&(kind=='L'||group.filterIndexed{i,_->i%2==1}.all{abs(it-y)<1e-5});if(horizontal&&omit(x,nx,y))out.append("M $nx $ny ")else out.append(kind).append(' ').append(group.joinToString(" ")).append(' ');x=nx;y=ny;if(kind=='M'){sx=x;sy=y}}}
                else {if(kind=='Z'&&abs(y-sy)<1e-5&&omit(x,sx,y))out.append("M $sx $sy ")else out.append(kind).append(' ').append(a.joinToString(" ")).append(' ');if(kind=='A'&&a.size>=7){x=a[a.size-2];y=a.last()};if(kind=='Z'){x=sx;y=sy}}
            };out.toString()
        }
    }
    fun draw(canvas:Canvas,p:JsonObject,view:String,data:JsonObject,target:RectF,hidden:Boolean=true,ink:Int=Color.BLACK):Frame {
        val f=frame(view,data,target);val paint=Paint(Paint.ANTI_ALIAS_FLAG).apply{color=ink;style=Paint.Style.STROKE;strokeWidth=.65f/f.scale}
        canvas.save();canvas.translate(f.tx,f.ty);canvas.scale(f.scale,f.scale)
        if(hidden){paint.strokeWidth=.38f/f.scale;paint.pathEffect=DashPathEffect(floatArrayOf(3f/f.scale,2f/f.scale),0f);paths(p,view,data,true).forEach{PathParser.createPathFromPathData(it)?.let{path->canvas.drawPath(path,paint)}}}
        paint.pathEffect=null;paint.strokeWidth=.65f/f.scale;paths(p,view,data,false).forEach{PathParser.createPathFromPathData(it)?.let{path->canvas.drawPath(path,paint)}}
        canvas.restore();return f
    }
    fun world(view:String,x:Double,y:Double,z:Double)=when(view){"left"->Pair(y,-z);"right"->Pair(-y,-z);"side"->Pair(x,-z);else->Pair((x+y)/sqrt(2.0),(x-y-2*z)/sqrt(6.0))}
}
