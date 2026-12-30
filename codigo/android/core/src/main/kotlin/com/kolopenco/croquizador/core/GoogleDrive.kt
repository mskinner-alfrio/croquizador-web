package com.kolopenco.croquizador.core

import com.google.gson.JsonObject
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

class DriveException(message:String,val sessionLost:Boolean=false,cause:Throwable?=null):Exception(message,cause)

/**
 * Carpeta de la aplicación en el Drive de quien inicia sesión; la misma que crea y busca Windows (GoogleDrive.cs).
 * Con el permiso drive.file solo se ven los archivos creados por la aplicación.
 * [token] da un permiso de acceso vigente; con true, descarta el anterior y pide otro.
 */
class GoogleDrive(private val token:(Boolean)->String,private val host:String="https://www.googleapis.com",private val retryMs:Long=1000):DriveRemote {
    private var folderId:String?=null
    private val files="$host/drive/v3/files"

    fun email():String=json("GET","$host/drive/v3/about?fields=user(emailAddress)").getAsJsonObject("user")?.text("emailAddress")?:""

    private fun folder():String {
        folderId?.let{return it}
        val q="mimeType='application/vnd.google-apps.folder' and trashed=false and appProperties has { key='croquizador' and value='$TAG' }"
        val found=json("GET","$files?q=${enc(q)}&orderBy=createdTime&fields=files(id)&spaces=drive").list("files").firstOrNull()?.asJsonObject?.text("id")
        val id=found?:json("POST","$files?fields=id",JsonIO.bytes(PartModel.obj("name" to FOLDER,"mimeType" to "application/vnd.google-apps.folder","appProperties" to mapOf("croquizador" to TAG))),"application/json; charset=utf-8").text("id")
        folderId=id;return id
    }
    override fun list():List<RemoteFile> {
        val out=mutableListOf<RemoteFile>();var page="";val q="'${folder()}' in parents and trashed=false"
        do {
            val node=json("GET","$files?q=${enc(q)}&pageSize=1000&fields=${enc("nextPageToken,files(id,name,md5Checksum,appProperties)")}"+if(page.isEmpty())"" else "&pageToken=${enc(page)}")
            for(f in node.list("files").map{it.asJsonObject}) {
                val props=f.getAsJsonObject("appProperties")?:continue;val kind=props.text("croquizadorTipo");val key=props.text("croquizadorClave")
                if(kind.isNotEmpty()&&key.isNotEmpty())out.add(RemoteFile(f.text("id"),f.text("name"),kind,key,f.text("md5Checksum").ifEmpty{null})) // lo que no es de la aplicación se ignora
            }
            page=node.text("nextPageToken")
        } while(page.isNotEmpty())
        return out
    }
    override fun download(id:String)=send("GET","$files/${enc(id)}?alt=media")
    override fun upload(existingId:String?,name:String,kind:String,key:String,bytes:ByteArray,mime:String):RemoteFile {
        val meta=PartModel.obj("name" to name,"appProperties" to mapOf("croquizadorTipo" to kind,"croquizadorClave" to key));if(existingId==null)meta.add("parents",PartModel.arr(folder()))
        val edge="croquizador-${PartModel.id()}";val body=ByteArrayOutputStream()
        body.write("--$edge\r\nContent-Type: application/json; charset=utf-8\r\n\r\n".toByteArray());body.write(JsonIO.bytes(meta))
        body.write("\r\n--$edge\r\nContent-Type: $mime\r\n\r\n".toByteArray());body.write(bytes);body.write("\r\n--$edge--\r\n".toByteArray())
        val url="$host/upload/drive/v3/files"+(if(existingId==null)"" else "/${enc(existingId)}")+"?uploadType=multipart&fields=id,name,md5Checksum"
        val f=json(if(existingId==null)"POST" else "PATCH",url,body.toByteArray(),"multipart/related; boundary=$edge")
        return RemoteFile(f.text("id"),f.text("name",name),kind,key,f.text("md5Checksum").ifEmpty{null})
    }

    private fun json(method:String,url:String,body:ByteArray?=null,type:String=""):JsonObject=JsonIO.parse(send(method,url,body,type)).asJsonObject
    private fun send(method:String,url:String,body:ByteArray?=null,type:String=""):ByteArray {
        var attempt=0;var renew=false
        while(true) {
            val access=token(renew);renew=false;val code:Int;val answer:ByteArray
            try {
                val c=URL(url).openConnection() as HttpURLConnection
                try {
                    c.connectTimeout=20000;c.readTimeout=60000;c.instanceFollowRedirects=false;c.setRequestProperty("Authorization","Bearer $access");c.setRequestProperty("Accept-Charset","utf-8")
                    // HttpURLConnection no admite PATCH en todas partes; Google acepta esta cabecera en su lugar.
                    c.requestMethod=if(method=="PATCH")"POST" else method;if(method=="PATCH")c.setRequestProperty("X-HTTP-Method-Override","PATCH")
                    if(body!=null){c.doOutput=true;c.setRequestProperty("Content-Type",type);c.setFixedLengthStreamingMode(body.size);c.outputStream.use{it.write(body)}}
                    code=c.responseCode;answer=(if(code<400)c.inputStream else c.errorStream)?.use{read(it)}?:ByteArray(0)
                } finally{c.disconnect()}
            } catch(e:IOException){throw DriveException("Sin conexión con Google Drive.",false,e)}
            if(code in 200..299)return answer
            val text=String(answer,Charsets.UTF_8)
            if(code==401&&attempt==0){attempt++;renew=true;continue}
            if((code==429||code>=500||code==403&&text.contains("ateLimitExceeded"))&&attempt<4){attempt++;Thread.sleep(retryMs*attempt);continue}
            throw DriveException(if(code==403&&text.contains("storageQuotaExceeded"))"No queda espacio en tu Google Drive." else "Google Drive ha respondido con un error ($code). ${text.take(200)}",code==401)
        }
    }
    private fun read(input:java.io.InputStream):ByteArray{val out=ByteArrayOutputStream();val b=ByteArray(65536);while(true){val n=input.read(b);if(n<0)return out.toByteArray();if(out.size().toLong()+n>64L*1024*1024)throw IOException("Archivo demasiado grande");out.write(b,0,n)}}
    private fun enc(s:String)=URLEncoder.encode(s,"UTF-8").replace("+","%20")
    companion object { const val TAG="catalogo";const val FOLDER="Croquizador de Ejes y Piñones" }
}
