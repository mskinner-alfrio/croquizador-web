package com.kolopenco.croquizador

import android.annotation.SuppressLint
import android.webkit.*
import android.content.Context
import androidx.webkit.WebViewAssetLoader
import androidx.compose.runtime.*
import androidx.compose.foundation.layout.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import com.google.gson.JsonObject
import com.kolopenco.croquizador.core.*
import kotlinx.coroutines.delay
import android.os.Handler
import android.os.Looper

@SuppressLint("SetJavaScriptEnabled")
fun offlineWebView(context:Context):WebView {
    val assets=WebViewAssetLoader.Builder().addPathHandler("/assets/",WebViewAssetLoader.AssetsPathHandler(context)).build()
    return WebView(context).apply{
        layoutParams=android.view.ViewGroup.LayoutParams(android.view.ViewGroup.LayoutParams.MATCH_PARENT,android.view.ViewGroup.LayoutParams.MATCH_PARENT)
        settings.javaScriptEnabled=true;settings.allowFileAccess=false;settings.allowContentAccess=false;settings.domStorageEnabled=false;settings.blockNetworkLoads=true
        webViewClient=object:WebViewClient(){override fun shouldInterceptRequest(view:WebView,request:WebResourceRequest):WebResourceResponse?=assets.shouldInterceptRequest(request.url)?:WebResourceResponse("text/plain","UTF-8",403,"Offline only",emptyMap(),"Bloqueado".byteInputStream());override fun shouldOverrideUrlLoading(view:WebView,request:WebResourceRequest)=true}
    }
}
class CadBridge(val readyCallback:()->Unit,val resultCallback:(JsonObject)->Unit){private val main=Handler(Looper.getMainLooper());@JavascriptInterface fun ready(){main.post(readyCallback)};@JavascriptInterface fun message(text:String){if(text.length>40*1024*1024)return;try{val m=JsonIO.parse(text.toByteArray(),40*1024*1024).asJsonObject;main.post{resultCallback(m)}}catch(e:Exception){main.post{resultCallback(PartModel.obj("error" to "Respuesta CAD no válida"))}}}}

/** Motor WASM que se mantiene cargado. Las vistas HLR se calculan en segundo plano tras cada cambio;
 *  la malla 3D (la parte más lenta en piñones) solo cuando se abre el visor. Sin acceso a archivos ni red. */
@Composable fun CadHost(vm:AppState,want3D:Boolean){
    var web by remember{mutableStateOf<WebView?>(null)};var ready by remember{mutableStateOf(false)}
    val doc=vm.document;val key=vm.geometryKey
    AndroidView(modifier=Modifier.size(1.dp).alpha(0f),factory={context->offlineWebView(context).also{v->web=v;v.addJavascriptInterface(CadBridge({ready=true}){msg->vm.cadMessage(msg)},"AndroidCAD");v.loadUrl("https://appassets.androidplatform.net/assets/cad/host.html")}})
    LaunchedEffect(key,ready,want3D,vm.cadKey,vm.meshKey){
        if(!ready)return@LaunchedEffect
        if(key.isEmpty()){web?.evaluateJavascript("window.cancel()",null);vm.cadRequestedKey="";vm.cadRunning=false;vm.cadProgress="";return@LaunchedEffect}
        if(!want3D&&vm.cadMesh!=null&&vm.meshKey!=key){vm.cadMesh=null;vm.meshKey=""}
        val needViews=!(vm.cadKey==key&&vm.cadResult!=null);val needMesh=want3D&&!(vm.meshKey==key&&vm.cadMesh!=null)
        if(!needViews&&!needMesh)return@LaunchedEffect
        val mode=if(needViews&&needMesh)"all" else if(needViews)"views" else "mesh";val id="$key|$mode"
        // Si ya se está calculando esto mismo (o las vistas de esta pieza, a las que seguirá la malla), no se reinicia.
        if(vm.cadRunning&&(vm.cadRequestedKey==id||(mode=="all"&&vm.cadRequestedKey=="$key|views")))return@LaunchedEffect
        web?.evaluateJavascript("window.cancel()",null);vm.cadRunning=false;vm.cadRequestedKey=id;vm.cadError=null;vm.cadProgress="Preparando CAD…"
        if(mode=="views")delay(850)
        vm.cadRunning=true
        web?.evaluateJavascript("window.generate(${JsonIO.gson.toJson(PartModel.obj("key" to id,"document" to doc,"mode" to mode))})",null)
    }
    DisposableEffect(Unit){onDispose{web?.removeJavascriptInterface("AndroidCAD");web?.destroy();web=null;vm.cadRunning=false;vm.cadRequestedKey=""}}
}
@Composable fun SolidViewer(result:JsonObject,modifier:Modifier=Modifier){var web by remember{mutableStateOf<WebView?>(null)}
    AndroidView(modifier=modifier.fillMaxSize(),factory={context->offlineWebView(context).also{v->web=v;v.addJavascriptInterface(CadBridge({v.evaluateJavascript("window.showCAD(${JsonIO.gson.toJson(result)})",null)}){},"AndroidViewer");v.loadUrl("https://appassets.androidplatform.net/assets/cad/viewer.html")}})
    DisposableEffect(Unit){onDispose{web?.removeJavascriptInterface("AndroidViewer");web?.destroy()}}
}
