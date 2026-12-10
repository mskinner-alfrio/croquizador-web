package com.kolopenco.croquizador

import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.graphics.Typeface
import android.graphics.pdf.PdfDocument
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.drawscope.CanvasDrawScope
import androidx.compose.ui.unit.Density
import androidx.compose.ui.unit.LayoutDirection
import com.kolopenco.croquizador.core.*
import java.io.File
import java.time.LocalDate
import java.time.format.DateTimeFormatter
import java.util.ArrayDeque
import kotlin.math.*

/** Hoja A4 del conjunto, con la disposición de la de Windows: croquis a escala, piezas y cadenas a la derecha y cajetín abajo. */
object SetPdf {
    // Las medidas van en unidades de la hoja de Windows (1684 de ancho); el lienzo del PDF se escala a puntos.
    private const val W=1684f;private const val H=1190f;private const val LIST=420f;private const val TITLE=104f;private const val TOP=106f
    private const val NAVY=0xFF164E7A.toInt();private const val DARK=0xFF173B56.toInt();private const val GRAY=0xFF4B657A.toInt();private const val EDGE=0xFFAFC8DA.toInt();private const val SOFT=0xFFEEF5FA.toInt()
    private val Scales=doubleArrayOf(1.0,1.5,2.0,2.5,3.0,3.5,4.0,5.0,6.0,7.0,8.0,10.0,12.0,15.0,18.0,20.0,25.0,30.0,35.0,40.0,50.0,60.0,75.0,100.0,150.0,200.0,300.0,500.0,1000.0)
    private class Row(val title:String,val detail:String,val extra:String="",val mark:Int=0,val color:Int=0){val height get()=if(extra.isEmpty())48f else 68f}

    private class Pen(val c:Canvas) {
        val fill=Paint(Paint.ANTI_ALIAS_FLAG);val line=Paint(Paint.ANTI_ALIAS_FLAG).apply{style=Paint.Style.STROKE};val type=Paint(Paint.ANTI_ALIAS_FLAG)
        fun rect(r:RectF,color:Int?,edge:Int?=null,width:Float=1.5f){if(color!=null){fill.color=color;c.drawRect(r,fill)};if(edge!=null){line.color=edge;line.strokeWidth=width;c.drawRect(r,line)}}
        private fun set(size:Float,bold:Boolean,color:Int){type.textSize=size;type.typeface=Typeface.create("sans-serif",if(bold)Typeface.BOLD else Typeface.NORMAL);type.color=color}
        /** [y] es el borde superior del texto. Lo que no cabe se corta con puntos suspensivos. */
        fun text(s:String,x:Float,y:Float,size:Float,color:Int=DARK,bold:Boolean=false,width:Float=Float.MAX_VALUE,align:Paint.Align=Paint.Align.LEFT) {
            set(size,bold,color);type.textAlign=align;var t=s;if(type.measureText(t)>width){while(t.isNotEmpty()&&type.measureText("$t…")>width)t=t.dropLast(1);t=t.trimEnd()+"…"};c.drawText(t,x,y+size*.93f,type)
        }
        fun wrap(s:String,size:Float,width:Float):List<String>{set(size,false,DARK);val out=mutableListOf<String>();var row="";for(w in s.replace('\n',' ').split(' ').filter{it.isNotBlank()}){val next=if(row.isEmpty())w else "$row $w";if(type.measureText(next)>width&&row.isNotEmpty()){out.add(row);row=w}else row=next};if(row.isNotEmpty())out.add(row);return out}
        fun panel(r:RectF,title:String){rect(r,Color.WHITE,EDGE);rect(RectF(r.left,r.top,r.right,r.top+34),SOFT,EDGE);text(title,r.left+12,r.top+9,15f,NAVY,true,r.width()-24)}
    }

    /** Lo que ocupa el dibujo a una escala, contando marcas y rótulos, que no encogen con ella. */
    private fun extent(a:Assembly,resolve:PartResolver,photo:PhotoBox?,zoom:Float,density:Float):RectF {
        val r=RectF();var any=false;fun add(x0:Double,y0:Double,x1:Double,y1:Double){val q=RectF(x0.toFloat(),y0.toFloat(),x1.toFloat(),y1.toFloat());if(any)r.union(q)else{r.set(q);any=true}}
        for(n in a.nodes){val q=max(AssemblyMath.radius(n,resolve)*zoom+3,34.0*density);add(n.x*zoom-q,n.y*zoom-q,n.x*zoom+q,n.y*zoom+q);val m=markOffset(n,resolve,zoom,17*density);val h=15.0*density;add((n.x+m.x)*zoom-h,(n.y+m.y)*zoom-h,(n.x+m.x)*zoom+h,(n.y+m.y)*zoom+h)}
        photo?.let{add(it.x*zoom,it.y*zoom,(it.x+it.w)*zoom,(it.y+it.h)*zoom)};return r
    }

    fun generate(a:Assembly,resolve:PartResolver,photo:ImageBitmap?,withMotion:Boolean,target:File) {
        require(a.nodes.isNotEmpty()){"El conjunto está vacío"}
        val motion=if(withMotion)AssemblyMotion.solve(a,resolve) else null;val layouts=a.chains.mapNotNull{c->AssemblyMath.layout(c,a,resolve)?.let{c to it}}
        val queue=ArrayDeque<Pair<String,ArrayDeque<Row>>>();queue.add("PIEZAS · MARCAS DEL PLANO" to ArrayDeque(marks(a,resolve,motion)));if(a.chains.isNotEmpty())queue.add("CADENAS" to ArrayDeque(chains(a,layouts)))
        val pdf=PdfDocument()
        try {
            var number=1;fun page(draw:(Pen)->Unit){val p=pdf.startPage(PdfDocument.PageInfo.Builder(842,595,number++).create());p.canvas.scale(842f/W,842f/W);draw(Pen(p.canvas));pdf.finishPage(p)}
            page{pen->
                frame(pen);val titleY=H-48-TITLE;val bottom=titleY-18;val area=RectF(42f,TOP,42+1600-LIST-18,bottom);val shown=a.photo?.takeIf{photo!=null}
                pen.panel(area,if(shown==null)"CONJUNTO DE PIÑONES" else "CONJUNTO DE PIÑONES · SOBRE FOTO DE LA MÁQUINA")
                val inner=RectF(area.left+14,area.top+48,area.right-14,area.bottom-14);val density=1.45f;val aspect=photo?.let{it.height.toDouble()/it.width}?:1.0;val box=shown?.let{visible(it,aspect)}
                var scale=Scales.last();var view=SetView(1f,Offset.Zero)
                for(s in Scales){val z=(W/297/s).toFloat();val e=extent(a,resolve,box,z,density);scale=s;view=SetView(z,Offset(inner.width()/2-e.centerX(),inner.height()/2-e.centerY()));if(e.width()<=inner.width()&&e.height()<=inner.height())break}
                pen.c.save();pen.c.clipRect(inner);pen.c.translate(inner.left,inner.top)
                CanvasDrawScope().draw(Density(density),LayoutDirection.Ltr,androidx.compose.ui.graphics.Canvas(pen.c),Size(inner.width(),inner.height())) {
                    if(shown!=null)drawPhoto(shown,photo!!,aspect,view)
                    drawSet(a,resolve,layouts,view,mutableMapOf(),motion,overPhoto=shown!=null)
                }
                pen.c.restore();column(pen,queue,42+1600-LIST,TOP,LIST,bottom);title(pen,a,scale,titleY)
            }
            // Conjuntos muy grandes: la lista sigue en hojas propias, a tres columnas. Nunca se encoge la letra ni se corta.
            while(queue.isNotEmpty())page{pen->frame(pen);pen.text("${a.code} · ${a.title} · continuación de la lista",44f,102f,20f,NAVY,true,1500f);for(i in 0..2)if(queue.isNotEmpty())column(pen,queue,42+i*539.5f,142f,521f,H-60)}
            target.outputStream().use{pdf.writeTo(it)}
        } finally{pdf.close()}
    }

    private fun frame(p:Pen) {
        p.rect(RectF(0f,0f,W,H),Color.WHITE);p.rect(RectF(24f,24f,W-24,H-24),null,NAVY,2f);p.rect(RectF(24f,24f,W-24,88f),NAVY)
        p.text("CROQUIZADOR DE EJES Y PIÑONES",44f,43f,24f,Color.WHITE,true);p.text("Android ${BuildConfig.VERSION_NAME}   ·   Creado por Kolopenco",W-44,49f,15f,Color.WHITE,true,align=Paint.Align.RIGHT)
    }
    /** Llena una columna con las secciones pendientes; lo que no cabe se queda en la cola. */
    private fun column(p:Pen,queue:ArrayDeque<Pair<String,ArrayDeque<Row>>>,x:Float,top:Float,width:Float,bottom:Float) {
        var y=top
        while(queue.isNotEmpty()) {
            val (title,rows)=queue.first();if(rows.isEmpty()){queue.removeFirst();continue}
            if(y+54+rows.first().height>bottom)return
            var h=44f;val fit=mutableListOf<Row>();while(rows.isNotEmpty()&&y+h+rows.first().height+10<=bottom)rows.removeFirst().let{fit.add(it);h+=it.height};h+=10
            p.panel(RectF(x,y,x+width,y+h),title);var ry=y+44
            for(r in fit) {
                val cx=x+28;val cy=ry+r.height/2
                if(r.mark>0){p.line.color=NAVY;p.line.strokeWidth=1.6f;p.c.drawCircle(cx,cy,15f,p.line);p.text("${r.mark}",cx,cy-8.5f,16f,NAVY,true,align=Paint.Align.CENTER)}else p.rect(RectF(cx-15,cy-3,cx+15,cy+3),r.color)
                p.text(r.title,x+58,ry+4,16f,DARK,true,width-70);p.text(r.detail,x+58,ry+25,13.5f,GRAY,false,width-70);if(r.extra.isNotEmpty())p.text(r.extra,x+58,ry+45,13.5f,0xFF16609A.toInt(),true,width-70);ry+=r.height
            }
            y+=h+18;if(rows.isNotEmpty())return;queue.removeFirst()
        }
    }
    private fun marks(a:Assembly,resolve:PartResolver,motion:Motion?)=a.nodes.sortedBy{it.mark}.map{n->
        val p=if(n.isPart)resolve(n) else null;val on=a.chains.filter{c->c.stops.any{it.nodeId==n.id}}.joinToString(", "){it.name}.let{if(it.isEmpty())"" else " · $it"}
        val title=if(!n.isPart)n.label.ifBlank{"Tensor / rodillo"} else if(p==null)"${n.partCode} · no está en el catálogo" else "${p.text("Code")} · ${p.text("Name").ifBlank{"Sin nombre"}}"
        val detail=if(!n.isPart)"Ø${PartModel.fmt(n.diameter)} mm aprox.${if(n.material.isBlank())"" else " · ${n.material}"}$on" else if(p==null)"Sin ficha" else AssemblyMath.describe(p,n.flipped)+(if(p.number("Bore")>0)" · Ø${PartModel.fmt(p.number("Bore"))}" else "")+on
        val m=motion?.nodes?.get(n.id);val drive=n.id==motion?.driveId
        Row(title,detail,if(m==null)"" else if(n.id in motion.broken)"Giro: no cuadra, se bloquearía" else "${if(drive)"Tracción · " else ""}${if(m.clockwise)"Horario" else "Antihorario"}${if(drive)"" else " · ${m.full} vueltas"}",n.mark)
    }
    private fun chains(a:Assembly,layouts:List<Pair<AsmChain,ChainLayout>>)=a.chains.map{c->val l=layouts.firstOrNull{it.first.id==c.id}?.second
        Row(c.name+(if(l==null||l.standard.isBlank())"" else " · ${l.standard}")+(if(l==null)"" else if(l.links>0)" · ≈ ${l.links} eslabones" else " · ≈ ${l.length.roundToInt()} mm"),"Pasa por "+c.stops.joinToString(" → "){"${a.node(it.nodeId)?.mark?:"?"}"},color=chainColor(c.color).value.let{androidx.compose.ui.graphics.Color(it)}.let{Color.rgb((it.red*255).roundToInt(),(it.green*255).roundToInt(),(it.blue*255).roundToInt())})
    }
    private fun title(p:Pen,a:Assembly,scale:Double,y:Float) {
        val r=RectF(42f,y,W-42,y+TITLE);p.rect(r,Color.WHITE,EDGE);for(x in listOf(690f,1290f)){p.line.color=EDGE;p.line.strokeWidth=1.5f;p.c.drawLine(x,y,x,y+TITLE,p.line)}
        p.text("${a.code} · ${a.title}",58f,y+14,22f,DARK,true,616f);p.text("Máquina: ${a.machine.ifBlank{"—"}}",58f,y+48,15f,GRAY,false,616f);p.text("Fecha del plano: ${LocalDate.now().format(DateTimeFormatter.ofPattern("dd/MM/yyyy"))}",58f,y+72,15f,GRAY)
        p.text("Observaciones",706f,y+12,13f,NAVY,true);val notes=p.wrap(a.notes.ifBlank{"—"},14f,568f);notes.take(3).forEachIndexed{i,t->p.text(if(i==2&&notes.size>3)"$t…" else t,706f,y+32+i*20,14f,DARK,false,568f)}
        p.text("Escala 1:${PartModel.fmt(scale)} en A4",1306f,y+14,17f,DARK,true);p.text("Medidas en mm · croquis orientativo",1306f,y+42,13.5f,GRAY);p.text("La cara delantera es la que se ve.",1306f,y+64,13.5f,GRAY)
    }
}
