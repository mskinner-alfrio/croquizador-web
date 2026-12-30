package com.kolopenco.croquizador

import android.content.Context
import android.graphics.*
import android.graphics.pdf.PdfDocument
import com.google.gson.JsonObject
import com.kolopenco.croquizador.core.*
import com.google.zxing.qrcode.QRCodeWriter
import com.google.zxing.BarcodeFormat
import com.google.zxing.EncodeHintType
import com.google.zxing.qrcode.decoder.ErrorCorrectionLevel
import com.tom_roush.pdfbox.android.PDFBoxResourceLoader
import com.tom_roush.pdfbox.pdmodel.PDDocument
import com.tom_roush.pdfbox.pdmodel.PDDocumentNameDictionary
import com.tom_roush.pdfbox.pdmodel.PDEmbeddedFilesNameTreeNode
import com.tom_roush.pdfbox.pdmodel.common.filespecification.PDComplexFileSpecification
import com.tom_roush.pdfbox.pdmodel.common.filespecification.PDEmbeddedFile
import java.io.*
import java.time.LocalDate
import java.time.format.DateTimeFormatter
import kotlin.math.*

/** Vector paths from the same OCCT solid; dimensions/callouts composed outside its bounds. */
object PlanPdf {
    data class Note(val text:String,val point:PointF,val preferredLeft:Boolean=true)
    fun generate(context:Context,p:JsonObject,cad:JsonObject,target:File){
        require(PartModel.validate(p)==null){PartModel.validate(p)?:"Modelo no válido"};require(cad.getAsJsonObject("info").flag("valid")){"No hay sólido CAD válido"}
        val code=PartWireCodec.encode(p);val views=cad.getAsJsonObject("views");val pdf=PdfDocument();val page=pdf.startPage(PdfDocument.PageInfo.Builder(842,595,1).create());val c=page.canvas
        val ink=Paint(Paint.ANTI_ALIAS_FLAG).apply{color=Color.BLACK;style=Paint.Style.STROKE;strokeWidth=.55f};val text=Paint(Paint.ANTI_ALIAS_FLAG).apply{color=CadDrawing.TEXT;textSize=8f;typeface=Typeface.create("sans-serif",Typeface.NORMAL)}
        fun txt(s:String,x:Float,y:Float,size:Float=8f,bold:Boolean=false,color:Int=CadDrawing.TEXT){text.textSize=size;text.typeface=Typeface.create("sans-serif",if(bold)Typeface.BOLD else Typeface.NORMAL);text.color=color;c.drawText(s,x,y,text)}
        ink.color=CadDrawing.TEXT;c.drawRect(9f,9f,833f,586f,ink);val fill=Paint().apply{color=CadDrawing.TEXT};c.drawRect(9f,9f,833f,36f,fill);txt("CROQUIZADOR DE EJES Y PIÑONES",19f,27f,12f,true,Color.WHITE);txt("Android ${BuildConfig.VERSION_NAME}  ·  Creado por Kolopenco",592f,26f,8f,false,Color.WHITE)
        val cells=listOf(RectF(16f,44f,414f,239f),RectF(428f,44f,826f,239f),RectF(16f,247f,414f,445f),RectF(428f,247f,826f,445f));val names=listOf("left","right","side","iso");val titles=listOf("VISTA FRONTAL IZQUIERDA","VISTA FRONTAL DERECHA","VISTA LATERAL · CONTORNOS OCULTOS","VISTA ISOMÉTRICA")
        for(i in names.indices){val cell=cells[i];ink.color=0xFFAFC8DA.toInt();c.drawRect(cell,ink);fill.color=0xFFEEF5FA.toInt();c.drawRect(cell.left,cell.top,cell.right,cell.top+17,fill);txt(titles[i],cell.left+7,cell.top+12,7.6f,true);val v=names[i];val data=views.getAsJsonObject(v)
            val hasNotes=p.list("SetScrews").size()+p.list("ExtraHoles").size()+p.list("ShaftKeyways").size()+p.list("Edges").size()+p.list("Grooves").size()>0
            val multi=multi(p);val loose=multi&&!positioned(p)
            val geometry=if(v=="iso")RectF(cell.left+36,cell.top+32,cell.right-36,cell.bottom-20)else if(v=="side")RectF(cell.left+85,cell.top+if(multi)93 else 69,cell.right-85,cell.bottom-if(loose)42 else 80)else RectF(cell.left+if(hasNotes)104 else 73,cell.top+45,cell.right-if(hasNotes)104 else 73,cell.bottom-39)
            val f=CadDrawing.draw(c,p,v,data,geometry,v!="iso")
            if(v!="iso")dimensions(c,p,v,f,cell,text,ink)
            if(v=="iso")txt("Proyección ortográfica del sólido CAD",cell.left+8,cell.bottom-8,6.5f)
        }
        val foot=RectF(16f,454f,826f,579f);ink.color=0xFFAFC8DA.toInt();c.drawRect(foot,ink);c.drawLine(395f,454f,395f,579f,ink);c.drawLine(666f,454f,666f,579f,ink)
        txt(p.text("Name").ifBlank{if(p.text("DocumentType")=="shaft")"Eje sin nombre"else"Piñón sin nombre"}.take(65),24f,471f,11f,true)
        val fields=listOf("Código" to p.text("Code"),"Máquina" to p.text("Machine"),"Posición" to p.text("Position"),"Material" to p.text("Material"),"Observaciones" to p.text("Notes"))
        var y=487f;for((label,value) in fields){val rows=wrap("$label: ${value.ifBlank{"—"}}",text.apply{textSize=7.5f},360f);for(row in rows.take(if(label=="Observaciones")3 else 1)){if(y>573)break;txt(row,24f,y,7.5f);y+=11}}
        val crowns=p.list("Elements").filter{it.asJsonObject.text("Type")=="crown"};if(crowns.isNotEmpty()){txt("Coronas en esta pieza · izquierda → derecha",405f,471f,8f,true);val totalH=min(78f,crowns.size*13f);var cy=484f+(78f-totalH)/2;crowns.take(6).forEachIndexed{i,n->val e=n.asJsonObject;val family=when(e.text("Family")){"gear"->"Módulo ${PartModel.fmt(e.number("Module"))}";"mesh"->"Banda ${PartModel.fmt(e.number("Pitch"))} × ${PartModel.fmt(e.number("MeshWire"))}";else->"Cadena ${e.text("ChainCode")}"};val q=PartModel.strands(e);txt("C${i+1} · $family · Z${e.number("Teeth").toInt()}"+(if(q==null)""else" · ${q.count} filas de ${two(q.width)} cada ${two(q.step)}"),405f,cy,8f);cy+=13};if(crowns.size>6)error("Más de seis coronas: el cajetín requiere otra hoja; no se ha guardado un plano incompleto")}
        txt("Fecha creación del plano: ${LocalDate.now().format(DateTimeFormatter.ofPattern("dd/MM/yyyy"))}",405f,572f,7f)
        txt("RECUPERAR GEOMETRÍA",674f,466f,7f,true)
        try{val matrix=QRCodeWriter().encode(code,BarcodeFormat.QR_CODE,1,1,mapOf(EncodeHintType.ERROR_CORRECTION to ErrorCorrectionLevel.L,EncodeHintType.MARGIN to 4,EncodeHintType.CHARACTER_SET to "UTF-8"));val q=73f;val dot=q/matrix.width;fill.color=Color.BLACK;for(yy in 0 until matrix.height)for(xx in 0 until matrix.width)if(matrix[xx,yy])c.drawRect(675+xx*dot,471+yy*dot,675+(xx+1)*dot,471+(yy+1)*dot,fill)
        }catch(e:Exception){error("El código supera la capacidad del QR; no se ha generado un plano con un código incompleto")}
        txt("CEP · solo pieza",753f,482f,6f);txt("Sin ficha ni fotos",753f,492f,6f);val rows=wrap(code,text.apply{textSize=4.8f},142f,true)
        if(rows.size<=6)rows.forEachIndexed{i,row->txt(row,674f,549f+i*4.8f,4.8f)}else txt("Código completo en página 2",674f,559f,6.4f)
        pdf.finishPage(page)
        if(rows.size>6){text.textSize=9f;val lines=wrap(code,text,740f,true);for((index,chunk) in lines.chunked(46).withIndex()){val extra=pdf.startPage(PdfDocument.PageInfo.Builder(842,595,index+2).create());val ec=extra.canvas;text.color=CadDrawing.TEXT;text.textSize=14f;ec.drawText("Código de recuperación · ${p.text("Code")}",35f,42f,text);text.textSize=9f;ec.drawText("Copia el código completo, sin el título. El modelo completo también está adjunto al PDF.",35f,62f,text);chunk.forEachIndexed{i,line->ec.drawText(line,35f,87f+i*10f,text)};pdf.finishPage(extra)}}
        val raw=ByteArrayOutputStream();pdf.writeTo(raw);pdf.close()
        PDFBoxResourceLoader.init(context);PDDocument.load(raw.toByteArray()).use{doc->val namesTree=PDDocumentNameDictionary(doc.documentCatalog);val files=PDEmbeddedFilesNameTreeNode();val spec=PDComplexFileSpecification();spec.file="document.json";spec.fileUnicode="document.json";val bytes=JsonIO.bytes(p);val embedded=PDEmbeddedFile(doc,ByteArrayInputStream(bytes));embedded.subtype="application/json";embedded.size=bytes.size;spec.embeddedFile=embedded;spec.embeddedFileUnicode=embedded;files.names=mapOf("document.json" to spec);namesTree.embeddedFiles=files;doc.documentCatalog.names=namesTree;doc.documentInformation.title=p.text("Name").ifBlank{p.text("Code")};doc.documentInformation.author="Kolopenco";doc.save(target)}
    }
    private fun multi(p:JsonObject)=p.list("Elements").any{PartModel.strands(it.asJsonObject)!=null}
    /** Hay cotas de posición debajo de la vista lateral. */
    private fun positioned(p:JsonObject)=listOf("SetScrews","ExtraHoles","Grooves","ShaftKeyways","Recesses").any{p.list(it).size()>0}
    private fun two(v:Double)=PartModel.fmt(round(v*100)/100)
    private fun wrap(s:String,paint:Paint,width:Float,chars:Boolean=false):List<String>{val result=mutableListOf<String>();var row="";for(word in if(chars)s.map{it.toString()}else s.replace('\n',' ').split(' ')){val next=if(chars)row+word else if(row.isEmpty())word else "$row $word";if(paint.measureText(next)>width&&row.isNotEmpty()){result.add(row);row=word}else row=next};if(row.isNotEmpty())result.add(row);return result}
    private fun dimensions(c:Canvas,p:JsonObject,view:String,f:CadDrawing.Frame,cell:RectF,text:Paint,ink:Paint){
        val blue=CadDrawing.DIM;ink.color=blue;ink.strokeWidth=.5f;text.color=CadDrawing.TEXT;text.textSize=8f;text.typeface=Typeface.create("sans-serif",Typeface.NORMAL)
        fun label(s:String,x:Float,y:Float,center:Boolean=true,size:Float=8f){text.textSize=size;val w=text.measureText(s);val rect=RectF(if(center)x-w/2-1 else x-1,y-size,if(center)x+w/2+1 else x+w+1,y+2);c.drawRect(rect,Paint().apply{color=Color.WHITE});c.drawText(s,if(center)x-w/2 else x,y,text)}
        fun arrow(x:Float,y:Float,dx:Float,dy:Float){c.drawLine(x,y,x+dx*3-dy*1.25f,y+dy*3+dx*1.25f,ink);c.drawLine(x,y,x+dx*3+dy*1.25f,y+dy*3-dx*1.25f,ink)}
        fun hdim(a:Float,b:Float,y:Float,base:Float,s:String,below:Boolean=false){for(x in listOf(a,b))c.drawLine(x,base,x,y+2,ink);c.drawLine(a,y,b,y,ink);if(b-a<8f){c.drawLine(a-7,y,a,y,ink);c.drawLine(b,y,b+7,y,ink);arrow(a,y,-1f,0f);arrow(b,y,1f,0f)}else{arrow(a,y,1f,0f);arrow(b,y,-1f,0f)};label(s,(a+b)/2,if(below)y+11 else y-4)}
        val notes=mutableListOf<Note>();val es=p.list("Elements").map{it.asJsonObject};val total=PartModel.total(p);val maxD=es.maxOf{PartModel.outer(it)}
        fun world(x:Double,y:Double,z:Double):PointF{val q=CadDrawing.world(view,x,y,z);return f.point(q.first,q.second)}
        fun visibleFrom(id:String,angle:Double,radius:Double,from:String):Boolean {val i=es.indexOfFirst{it.text("Id")==id};val closer=if(from=="left")es.take(i)else es.drop(i+1);return closer.none{e->val at=Machining.start(p,e.text("Id"));Machining.sectionContains(e,angle,radius,0.0)&&radius>Machining.inner(p,at+PartModel.length(e)/2)+.001}}
        if(view=="side"){
            var at=0.0;val lanes=Array(6){mutableListOf<Pair<Float,Float>>()};for(e in es){val a=world(at,0.0,0.0).x;val b=world(at+PartModel.length(e),0.0,0.0).x;val s=PartModel.fmt(PartModel.length(e));val w=text.measureText(s)+8;val mid=(a+b)/2;val lane=lanes.indexOfFirst{it.none{q->mid-w/2<q.second&&mid+w/2>q.first}}.coerceAtLeast(0);lanes[lane].add(mid-w/2 to mid+w/2);val yy=cell.top+32+lane*12;hdim(a,b,yy,f.ty-maxD.toFloat()*f.scale/2-2,s);at+=PartModel.length(e)}
            // Coronas dobles y triples: ancho de una fila y distancia entre centros, debajo de las longitudes.
            val used=lanes.count{it.isNotEmpty()};val near=Array(2){mutableListOf<Pair<Float,Float>>()};val seen=mutableSetOf<String>();at=0.0
            for(e in es){val q=PartModel.strands(e);if(q!=null&&seen.add("${e.text("ChainCode")} ${e.number("Width")}"))for((m,n) in listOf(at to q.width,at+q.width/2 to q.step)){val a=world(m,0.0,0.0).x;val b=world(m+n,0.0,0.0).x;val s=two(n);val w=text.measureText(s)+8;val mid=(a+b)/2;val lane=near.indexOfFirst{it.none{r->mid-w/2<r.second&&mid+w/2>r.first}};if(lane<0||used+lane>4)continue;near[lane].add(mid-w/2 to mid+w/2);hdim(a,b,cell.top+34+used*12+lane*14,f.ty-maxD.toFloat()*f.scale/2-2,s)};at+=PartModel.length(e)}
            val x0=world(0.0,0.0,0.0).x;val x1=world(total,0.0,0.0).x;hdim(x0,x1,cell.bottom-20,f.ty+maxD.toFloat()*f.scale/2+2,"LONGITUD TOTAL ${PartModel.fmt(total)}",true)
            var ci=0;at=0.0;for(e in es){if(e.text("Type")=="crown"){ci++;val x=world(at+PartModel.length(e)/2,0.0,0.0).x;val yy=cell.bottom-if(multi(p)&&!positioned(p))30 else 68;c.drawLine(x,f.ty+PartModel.outer(e).toFloat()*f.scale/2+2,x,yy-8,ink);label("C$ci",x,yy, true,7f)};at+=PartModel.length(e)}
            val positions=mutableListOf<Triple<Double,Double,String>>()
            for((i,n) in p.list("SetScrews").withIndex()){val o=n.asJsonObject;val start=Machining.start(p,o.text("ElementId"));positions.add(Triple(start,start+o.number("LocalAxial"),"S${i+1} · ${PartModel.fmt(o.number("LocalAxial"))}"))}
            for((i,n) in p.list("ExtraHoles").withIndex()){val o=n.asJsonObject;if(o.text("Direction")==Machining.RADIAL){val start=Machining.start(p,o.text("ElementId"));positions.add(Triple(start,start+o.number("LocalAxial"),"T${i+1} · ${PartModel.fmt(o.number("LocalAxial"))}"))}}
            for((i,n) in p.list("Grooves").withIndex()){val o=n.asJsonObject;val start=Machining.start(p,o.text("ElementId"));positions.add(Triple(start,start+o.number("LocalAxial"),"G${i+1} · ${PartModel.fmt(o.number("LocalAxial"))}"));notes.add(Note("G${i+1} · Ranura ${if(o.text("Target")=="Interior")"int."else"ext."} ${PartModel.fmt(o.number("Width"))} × ${PartModel.fmt(o.number("Depth"))}",world(start+o.number("LocalAxial"),0.0,Machining.root(Machining.element(p,o.text("ElementId"))))))}
            for((i,n) in p.list("ShaftKeyways").withIndex()){val k=n.asJsonObject;val e=Machining.element(p,k.text("ElementId"));val start=Machining.start(p,e.text("Id"));val x=start+k.number("LocalAxial");if(k.number("LocalAxial")>0)positions.add(Triple(start,x,"K${i+1} · ${PartModel.fmt(k.number("LocalAxial"))}"));notes.add(Note("K${i+1} · Chav. ${PartModel.fmt(k.number("Width"))} · L${PartModel.fmt(k.number("Length"))}",world(x+k.number("Length")/2,0.0,e.number("Diameter")/2),x<total/2))}
            for((i,n) in p.list("Recesses").withIndex()){val o=n.asJsonObject;val left=o.text("Side")=="Izquierda";val x=if(left)0.0 else total;positions.add(Triple(if(left)0.0 else total-o.number("Depth"),if(left)o.number("Depth")else total,"R${i+1} · ${PartModel.fmt(o.number("Depth"))}"));notes.add(Note("R${i+1} · Cajeado Ø${PartModel.fmt(o.number("EntranceDiameter"))}"+(if(abs(o.number("EntranceDiameter")-o.number("BottomDiameter"))>.001)" / Ø${PartModel.fmt(o.number("BottomDiameter"))}"else""),world(x,0.0,o.number("EntranceDiameter")/2),left))}
            val bottomLanes=Array(3){mutableListOf<Pair<Float,Float>>()};for((start,end,s) in positions){val a=world(start,0.0,0.0).x;val b=world(end,0.0,0.0).x;val w=text.measureText(s)+9;val mid=(a+b)/2;val lane=bottomLanes.indexOfFirst{it.none{q->mid-w/2<q.second&&mid+w/2>q.first}};require(lane>=0){"Demasiadas cotas de posición: se necesita una hoja de detalle"};bottomLanes[lane].add(mid-w/2 to mid+w/2);hdim(a,b,cell.bottom-54+lane*11,f.ty+maxD.toFloat()*f.scale/2+2,s)}
            for(n in p.list("Edges")){val o=n.asJsonObject;val e=Machining.element(p,o.text("ElementId"));val x=Machining.start(p,e.text("Id"))+if(o.text("Side")=="Derecha")PartModel.length(e)else 0.0;notes.add(Note((if(o.text("Target")=="Interior")"Boca · "else"")+(if(o.text("Kind")=="Radio")"R${PartModel.fmt(o.number("Size"))}"else"${PartModel.fmt(o.number("Size"))} × 45°"),world(x,0.0,PartModel.outer(e)/2),x<total/2))}
            for(e in es.filter{it.flag("ExternalThread")}){val at=Machining.start(p,e.text("Id"));notes.add(Note("M${PartModel.fmt(e.number("Diameter"))} × ${PartModel.fmt(e.number("ThreadPitch"))}${if(e.flag("ThreadLeftHand"))" LH"else""}",world(at+PartModel.length(e)/2,0.0,e.number("Diameter")/2),at<total/2));val a=world(at,0.0,0.0).x;val b=world(at+PartModel.length(e),0.0,0.0).x;val top=f.ty-e.number("Diameter").toFloat()*f.scale/2;val bottom=f.ty+e.number("Diameter").toFloat()*f.scale/2;val count=((b-a)/5).toInt().coerceIn(3,36);ink.color=Color.BLACK;ink.strokeWidth=.35f;for(j in 1 until count){val x=a+(b-a)*j/count;c.drawLine(x,top+2,x-2,top+7,ink);c.drawLine(x,bottom-2,x+2,bottom-7,ink)};ink.color=blue;ink.strokeWidth=.5f}
        }else{
            val nearest=if(view=="left")es.first()else es.last();val diameter=PartModel.outer(nearest);val a=f.point(-maxD/2,0.0).x;val b=f.point(maxD/2,0.0).x;if(view=="left")hdim(a,b,cell.top+34,f.ty-maxD.toFloat()*f.scale/2,(if(es.maxBy{PartModel.outer(it)}.text("Section")=="square")"□"else"Ø")+PartModel.fmt(maxD))
            val bore=Machining.inner(p,if(view=="left").000001 else total-.000001)*2;val otherBore=Machining.inner(p,.000001)*2;if(bore>0&&(view=="left"||abs(bore-otherBore)>.001))hdim(f.point(-bore/2,0.0).x,f.point(bore/2,0.0).x,cell.bottom-16,f.ty+bore.toFloat()*f.scale/2,"Ø${PartModel.fmt(bore)}",true)
            if(abs(diameter-maxD)>.001)notes.add(Note((if(nearest.text("Section")=="square")"□"else"Ø")+PartModel.fmt(diameter),world(if(view=="left")0.0 else total,0.0,diameter/2),view=="left"))
            for((i,n) in p.list("SetScrews").withIndex()){val o=n.asJsonObject;val e=Machining.element(p,o.text("ElementId"));val radius=Machining.outer(e,o.number("Angle"));if(!visibleFrom(e.text("Id"),o.number("Angle"),radius,view)||view=="right"&&visibleFrom(e.text("Id"),o.number("Angle"),radius,"left"))continue;val angle=o.number("Angle")*PI/180;notes.add(Note("S${i+1} · Prisionero ${o.text("Thread")} · ${PartModel.fmt(o.number("Angle"))}°",world(Machining.start(p,e.text("Id"))+o.number("LocalAxial"),sin(angle)*radius,cos(angle)*radius),sin(angle)*(if(view=="right")-1 else 1)<0))}
            for((i,n) in p.list("ExtraHoles").withIndex()){val o=n.asJsonObject;val direction=o.text("Direction");if(direction!=Machining.RADIAL&&(direction=="Cara izquierda")!=(view=="left"))continue;val e=Machining.element(p,o.text("ElementId"));val a=o.number("Angle")*PI/180;val radius=if(direction==Machining.RADIAL)Machining.outer(e,o.number("Angle"))else o.number("Radius");val size=if(o.text("Kind")=="Rosca")"M${o.text("Size").trimStart('M','m','Ø')} × ${PartModel.fmt(o.number("ThreadPitch").let{if(it==0.0)MetricThreads.pitch(MetricThreads.nominal(o.text("Size")),"Paso normal")?:0.0 else it})}${if(o.flag("ThreadLeftHand"))" LH"else""} · rosca L${PartModel.fmt(o.number("ThreadLength").let{if(it==0.0)o.number("Depth")else it})}"else"${o.text("Kind")} Ø${o.text("Size").trimStart('Ø')}";notes.add(Note("T${i+1} · $size"+(if(o.text("Kind") in setOf("Ciego","Rosca"))" · prof. ${PartModel.fmt(o.number("Depth"))}"else""),world(0.0,sin(a)*radius,cos(a)*radius),sin(a)*(if(view=="right")-1 else 1)<0))}
        }
        // Text lanes outside the complete projected envelope; nearest side first, no crossed global sort.
        for(left in listOf(true,false)){val ns=notes.filter{it.preferredLeft==left}.sortedBy{it.point.y};var nextY=cell.top+51;for(note in ns){val labelWidth=80f;val lines=wrap(note.text,text.apply{textSize=7f},labelWidth);val h=lines.size*8f+5;val yy=max(nextY,note.point.y-h/2).coerceAtMost(cell.bottom-30-h);require(yy>=nextY-1){"Las llamadas no caben sin solaparse: reduce mecanizados o prepara una hoja de detalle"};val x=if(left)cell.left+7 else cell.right-labelWidth-7;val endX=if(left)x+labelWidth+2 else x-2;val elbowX=if(left)min(note.point.x-6,endX+8)else max(note.point.x+6,endX-8);val lineY=yy+4;c.drawLine(note.point.x,note.point.y,elbowX,lineY,ink);c.drawLine(elbowX,lineY,endX,lineY,ink);val dx=elbowX-note.point.x;val dy=lineY-note.point.y;val mag=hypot(dx,dy).coerceAtLeast(.001f);arrow(note.point.x,note.point.y,dx/mag,dy/mag);lines.forEachIndexed{i,s->label(s,x,yy+i*8,false,7f)};nextY=yy+h}}
    }
}
