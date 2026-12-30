package com.kolopenco.croquizador

import android.accounts.Account
import android.app.Application
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.IntentSenderRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.google.android.gms.auth.api.identity.*
import com.google.android.gms.common.ConnectionResult
import com.google.android.gms.common.GoogleApiAvailability
import com.google.android.gms.common.api.ApiException
import com.google.android.gms.common.api.CommonStatusCodes
import com.google.android.gms.common.api.Scope
import com.google.android.gms.tasks.Task
import com.google.android.gms.tasks.Tasks
import com.kolopenco.croquizador.core.*
import kotlinx.coroutines.*
import java.io.File
import java.time.LocalTime
import java.time.format.DateTimeFormatter
import java.util.concurrent.ExecutionException
import java.util.concurrent.TimeUnit
import java.util.concurrent.TimeoutException

/**
 * Conexión opcional con Google Drive. Sin conectar, la aplicación funciona igual y no usa la red.
 * El inicio de sesión lo hace Google en su propia pantalla; aquí solo llega un permiso temporal para drive.file
 * (los archivos que crea la aplicación) y nunca una contraseña.
 */
class DriveLink(private val vm:AppState) {
    private val app=vm.getApplication<Application>()
    private val settings=app.getSharedPreferences("google-drive",Context.MODE_PRIVATE)
    private val client by lazy{Identity.getAuthorizationClient(app)}
    private val stateFile=File(vm.repository.folder,"google-drive-sincronizacion.json")
    // Vive más que la pantalla: al salir de la aplicación termina lo que estaba enviando.
    private val scope=CoroutineScope(SupervisorJob()+Dispatchers.Main)
    private var timer:Job?=null;private var pending=false;private var late=false;private var lastTry=0L
    @Volatile private var access:String?=null

    var email by mutableStateOf(settings.getString("email","")?:"");private set
    var sessionLost by mutableStateOf(settings.getBoolean("lost",false));private set
    var status by mutableStateOf("");private set
    var syncing by mutableStateOf(false);private set
    var connecting by mutableStateOf(false);private set
    /** Archivos de Drive que esta versión no entiende: se dejan como están, pero hay que decirlo. */
    var unreadable by mutableStateOf<List<String>>(emptyList());private set
    var dialog by mutableStateOf(false)
    /** Pantalla de Google que hay que abrir para conceder el permiso. */
    var consent by mutableStateOf<PendingIntent?>(null)
    val connected get()=email.isNotEmpty()&&!sessionLost
    val available get()=GoogleApiAvailability.getInstance().isGooglePlayServicesAvailable(app)==ConnectionResult.SUCCESS
    val short get()=if(email.isEmpty())"Google Drive · sin conectar" else if(sessionLost)"Google Drive · vuelve a conectar" else "Google Drive · ${status.substringBefore(" (").ifBlank{"conectado"}}"

    private fun request(prompt:Boolean)=AuthorizationRequest.builder().setRequestedScopes(listOf(Scope(SCOPE))).also{if(prompt)it.setPrompt(AuthorizationRequest.Prompt.SELECT_ACCOUNT)else it.setAccount(Account(email,"com.google"))}.build()
    private fun <T> Task<T>.await():T=try{Tasks.await(this,60,TimeUnit.SECONDS)}catch(e:TimeoutException){throw DriveException("Google no ha respondido.",false,e)}catch(e:ExecutionException){throw explain(e.cause?:e)}
    private fun explain(e:Throwable):Exception=when((e as? ApiException)?.statusCode){
        CommonStatusCodes.NETWORK_ERROR,CommonStatusCodes.TIMEOUT->DriveException("Sin conexión con Google.",false,e)
        CommonStatusCodes.CANCELED->DriveException("Has cancelado el inicio de sesión.",false,e)
        CommonStatusCodes.DEVELOPER_ERROR->DriveException("Google todavía no reconoce esta aplicación. Si acabas de dar de alta el cliente de Android, puede tardar unas horas en activarse. Si sigue igual, revisa allí el paquete y la huella SHA-1.",false,e)
        CommonStatusCodes.SIGN_IN_REQUIRED,CommonStatusCodes.INVALID_ACCOUNT->DriveException("La sesión de Google ya no es válida.",true,e)
        null->e as? Exception?:Exception(e)
        else->DriveException("Google no ha concedido el acceso (${(e as ApiException).statusCode}).",false,e)
    }
    /** Se llama desde el hilo de la sincronización. Google guarda y renueva el permiso; aquí no se escribe en disco. */
    private fun token(renew:Boolean):String {
        if(renew)access?.let{old->client.clearToken(ClearTokenRequest.builder().setToken(old).build()).await()}
        val r=client.authorize(request(false)).await();if(r.hasResolution())throw DriveException("La sesión de Google ya no es válida.",true)
        return (r.accessToken?:throw DriveException("Google no ha devuelto el permiso de acceso.")).also{access=it}
    }

    fun connect() {
        if(connecting)return;connecting=true
        scope.launch{try{val r=withContext(Dispatchers.IO){client.authorize(request(true)).await()};if(r.hasResolution())consent=r.pendingIntent else accept(r)}catch(e:Exception){failed(e)}}
    }
    fun consentAnswer(data:Intent?) {
        scope.launch{try{if(data==null)throw DriveException("Has cancelado el inicio de sesión.");accept(client.getAuthorizationResultFromIntent(data))}catch(e:Exception){failed(explain(e))}}
    }
    private suspend fun accept(r:AuthorizationResult) {
        if(SCOPE !in r.grantedScopes)throw DriveException("No has marcado el permiso para guardar archivos en Drive. Vuelve a conectar y acéptalo.")
        val t=r.accessToken?:throw DriveException("Google no ha devuelto el permiso de acceso.")
        val who=withContext(Dispatchers.IO){GoogleDrive({t}).email()};if(who.isBlank())throw DriveException("Google no ha indicado la cuenta.")
        email=who;sessionLost=false;settings.edit().putString("email",who).putBoolean("lost",false).apply();connecting=false;status="conectado";sync()
    }
    private fun failed(e:Exception){if(e is CancellationException)throw e;connecting=false;vm.notice="No se ha conectado" to "${e.message}\n\nLa aplicación sigue funcionando en el móvil."}
    /** Solo se olvida aquí: no se retira el permiso en Google, para no desconectar también los ordenadores. */
    fun disconnect(){unreadable=emptyList();timer?.cancel();pending=false;email="";sessionLost=false;status="";access=null;settings.edit().clear().apply();scope.launch(Dispatchers.IO){synchronized(GATE){stateFile.delete()}}}

    /** Unos segundos después del último cambio, para juntar varios seguidos. */
    fun changed(){scope.launch{if(!connected)return@launch;pending=true;timer?.cancel();timer=launch{delay(3000);sync()}}}
    fun resumed(){if(connected&&System.currentTimeMillis()-lastTry>60000)sync()}
    fun left(){if(connected&&pending)sync()}
    fun editorClosed(){if(connected&&pending)sync()}

    fun sync() {
        if(!connected)return;if(syncing){pending=true;late=true;return}
        timer?.cancel();pending=false;late=false;syncing=true;status="sincronizando…";lastTry=System.currentTimeMillis();val account=email
        scope.launch {
            try {
                val report=withContext(Dispatchers.IO){synchronized(GATE){
                    val repo=vm.repository;var state=SyncState.load(stateFile)
                    // Otra cuenta, o catálogo recuperado de una copia: se compara todo de nuevo en vez de suponer borrados.
                    if(!state.account.equals(account,true)||repo.recovered)state=SyncState().also{it.account=account}
                    if(state.lastSync==null)repo.saveRestorePoint()
                    try{CatalogSync(repo,GoogleDrive(::token),state,vm::openIds).run()}finally{if(email==account)state.save(stateFile)}
                }}
                status="sincronizado ${LocalTime.now().format(DateTimeFormatter.ofPattern("HH:mm"))} (${report.summary()})"
                if(report.waiting.isNotEmpty())pending=true
                if(report.localChanged)vm.synced();unreadable=report.unreadable.toList()
                if(report.notices.isNotEmpty()&&vm.notice==null)vm.notice="Google Drive" to report.notices.joinToString("\n\n")
            } catch(e:CancellationException){throw e} catch(e:Exception) {
                val lost=(e as? DriveException)?.sessionLost==true;if(lost&&email==account){sessionLost=true;settings.edit().putBoolean("lost",true).apply()}
                pending=true;status=if(e is DriveException)"sin sincronizar (${e.message})" else "error (${e.message})"
            } finally{syncing=false;if(late&&connected){late=false;changed()}} // lo guardado mientras se enviaba sale en otra pasada
        }
    }
    val restorePoint get()=vm.repository.restorePoint()
    fun exportRestorePoint(uri:Uri)=vm.runIO({
        val f=File(app.cacheDir,"antes-${PartModel.id()}.cecatalogo");try{vm.repository.exportRestorePoint(f);app.contentResolver.openOutputStream(uri,"wt").use{out->requireNotNull(out);f.inputStream().use{it.copyTo(out)}}}finally{f.delete()}
    }){vm.notice="Copia guardada" to "Es el catálogo tal como estaba en este móvil antes de mezclarlo con Drive. Se recupera con «Importar catálogo»."}

    companion object{const val SCOPE="https://www.googleapis.com/auth/drive.file";private val GATE=Any()}
}

@Composable fun DriveDialogs(vm:AppState) {
    val d=vm.drive
    val ask=rememberLauncherForActivityResult(ActivityResultContracts.StartIntentSenderForResult()){d.consentAnswer(it.data)}
    val saveCopy=rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/octet-stream")){if(it!=null)d.exportRestorePoint(it)}
    LaunchedEffect(d.consent){d.consent?.let{d.consent=null;ask.launch(IntentSenderRequest.Builder(it.intentSender).build())}}
    var leaving by remember{mutableStateOf(false)}
    if(d.dialog)Ask("Google Drive",{d.dialog=false},{if(d.email.isNotEmpty())Btn("Desconectar",look=Look.Danger,enabled=!d.syncing){leaving=true};Btn("Cerrar"){d.dialog=false}}){Column(Modifier.heightIn(max=440.dp).verticalScroll(rememberScrollState()),verticalArrangement=Arrangement.spacedBy(11.dp)){
        Text("Opcional. Con tu cuenta, las piezas, los conjuntos y sus fotos se guardan en la carpeta «${GoogleDrive.FOLDER}» de tu Drive, la misma que usa Windows. Se sincroniza al abrir y al guardar.",fontSize=14.sp)
        if(!d.available)Text("Este móvil no tiene los servicios de Google, así que no se puede conectar.",fontWeight=FontWeight.SemiBold,modifier=Modifier.testTag("drive-state"))
        else if(d.email.isEmpty())Text(if(d.connecting)"Esperando a Google…" else "Sin conectar.",fontWeight=FontWeight.SemiBold,modifier=Modifier.testTag("drive-state"))
        else Text("${d.email}\n${if(d.sessionLost)"La sesión ha caducado. Vuelve a conectar." else d.status.ifBlank{"conectado"}.replaceFirstChar{it.uppercase()}}",fontWeight=FontWeight.SemiBold,modifier=Modifier.testTag("drive-state"))
        if(d.unreadable.isNotEmpty())Text("No se puede leer aquí: ${d.unreadable.joinToString(", ")}. Siguen intactos en Drive. Actualiza la aplicación o vuelve a guardarlos en el otro dispositivo.",fontSize=13.sp,color=Danger)
        if(d.email.isEmpty())Text("La aplicación solo ve los archivos que ella misma crea; el resto de tu Drive, no.",fontSize=13.sp,color=Navy.copy(alpha=.75f))
        if(d.syncing||d.connecting)LinearProgressIndicator(Modifier.fillMaxWidth())
        if(d.connected)Btn("Sincronizar ahora",Ico.sync,Modifier.fillMaxWidth(),Look.Primary,!d.syncing){d.sync()}
        else if(d.available)Btn(if(d.sessionLost)"Volver a conectar" else "Conectar con Google",Ico.cloud,Modifier.fillMaxWidth().testTag("drive-connect"),Look.Primary,!d.connecting){d.connect()}
        if(d.email.isNotEmpty()&&d.restorePoint!=null)Btn("Guardar la copia anterior",Ico.down,Modifier.fillMaxWidth(),enabled=!vm.busy){saveCopy.launch("Croquizador-antes-de-Drive.cecatalogo")}
    }}
    if(leaving)Ask("Desconectar Google Drive",{leaving=false},{Btn("Cancelar"){leaving=false};Btn("Desconectar",look=Look.Danger){leaving=false;d.disconnect()}}){Say("Tu catálogo se queda en el móvil y lo que ya está en Drive no se toca. Solo se deja de sincronizar.")}
}
