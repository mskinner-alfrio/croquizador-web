using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CroquizadorWpf;

// Conexión opcional con Google Drive. Sin sesión la app funciona igual en local.
// Permiso drive.file: la app solo ve los archivos que ella misma crea en el Drive de quien inicia
// sesión. Cada persona entra con su propia cuenta y sus datos van a su propio Drive.

/// <summary>Credencial de la app (proyecto de Google Cloud, tipo «Aplicación de escritorio»). No identifica a ningún usuario.</summary>
public sealed record GoogleOAuthClient(string ClientId,string ClientSecret)
{
    public const string ResourceName="Croquizador.GoogleOAuth.json";
    /// <summary>Incrustada al publicar o, para pruebas, google-oauth.json en la carpeta de configuración.
    /// Acepta tal cual el JSON que descarga la consola de Google ({"installed":{...}}).</summary>
    public static GoogleOAuthClient? Load()
    {
        try
        {
            string? json=null;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))if(stream is not null)json=new StreamReader(stream).ReadToEnd();
            string file=Path.Combine(GoogleDriveAccount.ConfigFolder,"google-oauth.json");if(json is null&&File.Exists(file))json=File.ReadAllText(file);
            if(json is null)return null;var node=JsonNode.Parse(json)!;var inner=node["installed"]??node;
            string? id=inner["client_id"]?.GetValue<string>(),secret=inner["client_secret"]?.GetValue<string>();
            return string.IsNullOrWhiteSpace(id)?null:new(id,secret??"");
        }
        catch(Exception ex)when(ex is JsonException or IOException or InvalidOperationException){return null;}
    }
}

public sealed class GoogleDriveException(string message,bool sessionLost=false,Exception? inner=null):Exception(message,inner)
{
    public bool SessionLost { get; }=sessionLost;
}

public sealed class GoogleDriveAccount
{
    const string Scope="https://www.googleapis.com/auth/drive.file";
    static readonly HttpClient Http=new(){Timeout=TimeSpan.FromSeconds(60)};
    public static string ConfigFolder=>TestMode.Active?TestMode.ConfigFolder:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CroquizadorEjesYPinones");
    static string SessionFile=>Path.Combine(ConfigFolder,"google-drive-sesion.dat");
    public static string StateFile=>Path.Combine(ConfigFolder,"google-drive-sincronizacion.json");
    /// <summary>En modo prueba se usa otra carpeta de Drive para no mezclar con el catálogo real.</summary>
    public static string FolderName=>TestMode.Active?"Croquizador de Ejes y Piñones (prueba)":"Croquizador de Ejes y Piñones";
    public static string FolderTag=>TestMode.Active?"catalogo-prueba":"catalogo";

    readonly GoogleOAuthClient client;string? refreshToken,accessToken;DateTime accessExpiry;
    public string Email { get; private set; }="";
    GoogleDriveAccount(GoogleOAuthClient client)=>this.client=client;

    sealed class Session{public string RefreshToken{get;set;}="";public string Email{get;set;}="";}

    /// <summary>Sesión guardada (cifrada con la cuenta de Windows) o null si no se ha conectado.</summary>
    public static GoogleDriveAccount? Restore()
    {
        var client=GoogleOAuthClient.Load();if(client is null||!File.Exists(SessionFile))return null;
        try
        {
            var bytes=ProtectedData.Unprotect(File.ReadAllBytes(SessionFile),null,DataProtectionScope.CurrentUser);
            var s=JsonSerializer.Deserialize<Session>(bytes);if(s is null||s.RefreshToken.Length==0)return null;
            return new(client){refreshToken=s.RefreshToken,Email=s.Email};
        }
        catch(Exception ex)when(ex is CryptographicException or JsonException or IOException){return null;}
    }
    void SaveSession()
    {
        var bytes=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(new Session{RefreshToken=refreshToken!,Email=Email}),null,DataProtectionScope.CurrentUser);
        AtomicFile.Write(SessionFile,s=>s.Write(bytes));
    }

    /// <summary>Abre el navegador para iniciar sesión (OAuth para apps de escritorio: redirección local + PKCE).</summary>
    public static async Task<GoogleDriveAccount> SignInAsync(CancellationToken ct)
    {
        var client=GoogleOAuthClient.Load()??throw new GoogleDriveException("Esta versión no tiene configurado el acceso a Google Drive.");
        var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        try
        {
            int port=((IPEndPoint)listener.LocalEndpoint).Port;string redirect=$"http://127.0.0.1:{port}/";
            string verifier=Base64Url(RandomNumberGenerator.GetBytes(32)),challenge=Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),state=Base64Url(RandomNumberGenerator.GetBytes(16));
            string url="https://accounts.google.com/o/oauth2/v2/auth?"+Query(new(){["client_id"]=client.ClientId,["redirect_uri"]=redirect,["response_type"]="code",["scope"]=Scope,
                ["code_challenge"]=challenge,["code_challenge_method"]="S256",["state"]=state,["access_type"]="offline",["prompt"]="select_account consent"});
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});
            while(true)
            {
                using var tcp=await listener.AcceptTcpClientAsync(ct);using var stream=tcp.GetStream();
                var buffer=new byte[8192];int read=await stream.ReadAsync(buffer,ct);string request=Encoding.ASCII.GetString(buffer,0,read);
                string line=request.Split("\r\n")[0];var parts=line.Split(' ');if(parts.Length<2||!parts[1].StartsWith("/?")){await Respond(stream,"");continue;}
                var query=parts[1][2..].Split('&').Select(p=>p.Split('=',2)).Where(p=>p.Length==2).ToDictionary(p=>p[0],p=>Uri.UnescapeDataString(p[1].Replace('+',' ')));
                if(query.GetValueOrDefault("state")!=state){await Respond(stream,"Solicitud no válida. Vuelve a Croquizador e inténtalo de nuevo.");continue;}
                if(query.TryGetValue("error",out var error)){await Respond(stream,"No se ha concedido el acceso. Puedes cerrar esta pestaña.");throw new GoogleDriveException(error=="access_denied"?"Has cancelado el inicio de sesión. La app sigue funcionando en local.":"Google no ha concedido el acceso: "+error);}
                if(!query.TryGetValue("code",out var code)){await Respond(stream,"");continue;}
                await Respond(stream,"Listo. Ya puedes cerrar esta pestaña y volver a Croquizador.");
                var token=await PostToken(client,new(){["code"]=code,["client_id"]=client.ClientId,["client_secret"]=client.ClientSecret,["redirect_uri"]=redirect,["grant_type"]="authorization_code",["code_verifier"]=verifier},ct);
                var account=new GoogleDriveAccount(client){refreshToken=token["refresh_token"]?.GetValue<string>()??throw new GoogleDriveException("Google no ha devuelto una sesión duradera. Vuelve a intentarlo."),accessToken=token["access_token"]!.GetValue<string>(),accessExpiry=DateTime.UtcNow.AddSeconds(token["expires_in"]?.GetValue<int>()??3000)-TimeSpan.FromMinutes(2)};
                var about=await account.GetJson("https://www.googleapis.com/drive/v3/about?fields=user(emailAddress)",ct);account.Email=about["user"]?["emailAddress"]?.GetValue<string>()??"";
                account.SaveSession();return account;
            }
        }
        finally{listener.Stop();}
        static async Task Respond(NetworkStream stream,string text)
        {
            string html=$"<!doctype html><meta charset=\"utf-8\"><title>Croquizador</title><body style=\"font-family:Segoe UI,sans-serif;color:#164E7A;padding:40px\"><h2>Croquizador de Ejes y Piñones</h2><p>{WebUtility.HtmlEncode(text)}</p></body>";
            byte[] body=Encoding.UTF8.GetBytes(html),head=Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(head);await stream.WriteAsync(body);
        }
    }

    /// <summary>Cierra la sesión: borra la sesión y el registro de este PC. No retira el permiso en Google, porque es de toda la
    /// aplicación y podría desconectar también el móvil, la web y otros PC. El catálogo no se toca.</summary>
    public static void Forget(){foreach(var f in new[]{SessionFile,StateFile})if(File.Exists(f))File.Delete(f);}

    async Task<string> AccessToken(CancellationToken ct)
    {
        if(accessToken is not null&&DateTime.UtcNow<accessExpiry)return accessToken;
        var token=await PostToken(client,new(){["client_id"]=client.ClientId,["client_secret"]=client.ClientSecret,["refresh_token"]=refreshToken!,["grant_type"]="refresh_token"},ct);
        accessToken=token["access_token"]!.GetValue<string>();accessExpiry=DateTime.UtcNow.AddSeconds(token["expires_in"]?.GetValue<int>()??3000)-TimeSpan.FromMinutes(2);return accessToken;
    }
    static async Task<JsonNode> PostToken(GoogleOAuthClient client,Dictionary<string,string> form,CancellationToken ct)
    {
        HttpResponseMessage response;
        try{response=await Http.PostAsync("https://oauth2.googleapis.com/token",new FormUrlEncodedContent(form),ct);}
        catch(HttpRequestException ex){throw new GoogleDriveException("Sin conexión con Google.",false,ex);}
        using(response)
        {
            string text=await response.Content.ReadAsStringAsync(ct);
            if(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized&&text.Contains("invalid_grant"))throw new GoogleDriveException("La sesión de Google ya no es válida. Vuelve a conectar desde Configuración.",true);
            if(!response.IsSuccessStatusCode)throw new GoogleDriveException($"Google ha rechazado la sesión ({(int)response.StatusCode}).");
            return JsonNode.Parse(text)!;
        }
    }

    internal async Task<HttpResponseMessage> Send(Func<HttpRequestMessage> build,CancellationToken ct)
    {
        for(int attempt=0;;attempt++)
        {
            var request=build();request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",await AccessToken(ct));
            HttpResponseMessage response;
            try{response=await Http.SendAsync(request,ct);}catch(HttpRequestException ex){throw new GoogleDriveException("Sin conexión con Google Drive.",false,ex);}
            if(response.StatusCode==HttpStatusCode.Unauthorized&&attempt==0){response.Dispose();accessToken=null;continue;}
            if(((int)response.StatusCode==429||(int)response.StatusCode>=500)&&attempt<3){response.Dispose();await Task.Delay(1000*(attempt+1),ct);continue;}
            if(!response.IsSuccessStatusCode){string text=await response.Content.ReadAsStringAsync(ct);response.Dispose();throw new GoogleDriveException($"Google Drive ha respondido con un error ({(int)response.StatusCode}). {Truncate(text)}",response.StatusCode==HttpStatusCode.Unauthorized);}
            return response;
        }
    }
    internal async Task<JsonNode> GetJson(string url,CancellationToken ct){using var r=await Send(()=>new HttpRequestMessage(HttpMethod.Get,url),ct);return JsonNode.Parse(await r.Content.ReadAsStringAsync(ct))!;}

    static string Truncate(string s)=>s.Length>300?s[..300]+"…":s;
    static string Base64Url(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
    static string Query(Dictionary<string,string> values)=>string.Join("&",values.Select(v=>v.Key+"="+Uri.EscapeDataString(v.Value)));
    internal static string Escape(string value)=>value.Replace("\\","\\\\").Replace("'","\\'");
}

/// <summary>Carpeta de la app en el Drive del usuario, vista como <see cref="IDriveRemote"/>.</summary>
public sealed class GoogleDriveRemote(GoogleDriveAccount account):IDriveRemote
{
    const string Api="https://www.googleapis.com/drive/v3/files",Upload="https://www.googleapis.com/upload/drive/v3/files";
    string? folderId;

    async Task<string> Folder(CancellationToken ct)
    {
        if(folderId is not null)return folderId;
        string q=$"mimeType='application/vnd.google-apps.folder' and trashed=false and appProperties has {{ key='croquizador' and value='{GoogleDriveAccount.FolderTag}' }}";
        var found=await account.GetJson($"{Api}?q={Uri.EscapeDataString(q)}&orderBy=createdTime&fields=files(id)&spaces=drive",ct);
        if(found["files"]?.AsArray().FirstOrDefault()?["id"]?.GetValue<string>() is string id)return folderId=id;
        var meta=new JsonObject{["name"]=GoogleDriveAccount.FolderName,["mimeType"]="application/vnd.google-apps.folder",["appProperties"]=new JsonObject{["croquizador"]=GoogleDriveAccount.FolderTag}};
        using var r=await account.Send(()=>new HttpRequestMessage(HttpMethod.Post,$"{Api}?fields=id"){Content=new StringContent(meta.ToJsonString(),Encoding.UTF8,"application/json")},ct);
        return folderId=JsonNode.Parse(await r.Content.ReadAsStringAsync(ct))!["id"]!.GetValue<string>();
    }

    public async Task<List<RemoteFile>> ListAsync(CancellationToken ct)
    {
        string folder=await Folder(ct);var list=new List<RemoteFile>();string? page=null;
        string q=$"'{GoogleDriveAccount.Escape(folder)}' in parents and trashed=false";
        do
        {
            var node=await account.GetJson($"{Api}?q={Uri.EscapeDataString(q)}&pageSize=1000&fields=nextPageToken,files(id,name,md5Checksum,appProperties)"+(page is null?"":"&pageToken="+Uri.EscapeDataString(page)),ct);
            foreach(var f in node["files"]?.AsArray()??[])
            {
                var props=f!["appProperties"];string? kind=props?["croquizadorTipo"]?.GetValue<string>(),key=props?["croquizadorClave"]?.GetValue<string>();
                if(kind is null||key is null)continue;// archivos que no son de la app: se ignoran
                list.Add(new(f["id"]!.GetValue<string>(),f["name"]?.GetValue<string>()??"",kind,key,f["md5Checksum"]?.GetValue<string>()));
            }
            page=node["nextPageToken"]?.GetValue<string>();
        }while(page is not null);
        return list;
    }

    public async Task<byte[]> DownloadAsync(string id,CancellationToken ct)
    {
        using var r=await account.Send(()=>new HttpRequestMessage(HttpMethod.Get,$"{Api}/{Uri.EscapeDataString(id)}?alt=media"),ct);return await r.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<RemoteFile> UploadAsync(string? existingId,string name,string kind,string key,byte[] content,string mime,CancellationToken ct)
    {
        string folder=await Folder(ct);
        var meta=new JsonObject{["name"]=name,["appProperties"]=new JsonObject{["croquizadorTipo"]=kind,["croquizadorClave"]=key}};
        if(existingId is null)meta["parents"]=new JsonArray(folder);
        HttpRequestMessage Build()
        {
            var body=new MultipartContent("related");body.Add(new StringContent(meta.ToJsonString(),Encoding.UTF8,"application/json"));
            var media=new ByteArrayContent(content);media.Headers.ContentType=new MediaTypeHeaderValue(mime);body.Add(media);
            string url=existingId is null?$"{Upload}?uploadType=multipart&fields=id,name,md5Checksum":$"{Upload}/{Uri.EscapeDataString(existingId)}?uploadType=multipart&fields=id,name,md5Checksum";
            return new HttpRequestMessage(existingId is null?HttpMethod.Post:HttpMethod.Patch,url){Content=body};
        }
        using var r=await account.Send(Build,ct);var node=JsonNode.Parse(await r.Content.ReadAsStringAsync(ct))!;
        return new(node["id"]!.GetValue<string>(),node["name"]?.GetValue<string>()??name,kind,key,node["md5Checksum"]?.GetValue<string>());
    }
}

/// <summary>Coordina las sincronizaciones de la app: una a la vez, sin avisos si falla la red.</summary>
public sealed class DriveSyncService
{
    readonly SemaphoreSlim gate=new(1,1);
    public GoogleDriveAccount? Account { get; private set; }=GoogleDriveAccount.Restore();
    public bool Available=>GoogleOAuthClient.Load() is not null;
    public bool Connected=>Account is not null;
    public string Status { get; private set; }="";
    public event Action? StatusChanged;
    public DriveSyncService(){Status=Connected?$"Google Drive · {Account!.Email}":"Google Drive · sin conectar";}
    void SetStatus(string text){Status=text;StatusChanged?.Invoke();}

    public void Attach(GoogleDriveAccount account){Account=account;SetStatus($"Google Drive · {account.Email}");}
    /// <summary>Archivos de Drive que esta versión no entiende: se dejan como están, pero hay que decirlo.</summary>
    public IReadOnlyList<string> Unreadable { get; private set; }=[];
    public void Disconnect(){GoogleDriveAccount.Forget();Account=null;Unreadable=[];SetStatus("Google Drive · sin conectar");}

    /// <summary>Sincroniza si hay sesión. Devuelve null si no hay sesión o ya había otra en curso.</summary>
    public async Task<SyncReport?> SyncAsync(CatalogStore store,PhotoStorage photos,AssemblyStore? assemblies=null,Func<IReadOnlySet<string>>? open=null,CancellationToken ct=default)
    {
        if(Account is null||!await gate.WaitAsync(0,ct))return null;
        try
        {
            SetStatus("Google Drive · sincronizando…");
            var account=Account;var state=SyncState.Load(GoogleDriveAccount.StateFile);
            if(!string.Equals(state.Account,account.Email,StringComparison.OrdinalIgnoreCase)){state=new(){Account=account.Email};}
            if(state.LastSyncUtc is null)await Task.Run(store.SaveRestorePoint,ct);// copia antes de la primera mezcla con Drive
            SyncReport report;
            // Aunque se corte a medias, lo ya enviado queda anotado: si no, la próxima vez parecería un cambio de otro dispositivo.
            try{report=await Task.Run(()=>CatalogSync.RunAsync(store,photos,new GoogleDriveRemote(account),state,ct,assemblies,open),ct);}
            finally{if(ReferenceEquals(Account,account))state.Save(GoogleDriveAccount.StateFile);}
            Unreadable=report.Unreadable.ToList();
            SetStatus($"Google Drive · sincronizado {DateTime.Now:HH:mm} ({report.Summary()})");return report;
        }
        catch(GoogleDriveException ex)when(ex.SessionLost){Account=null;GoogleDriveAccount.Forget();SetStatus("Google Drive · sesión caducada, vuelve a conectar");return null;}
        catch(GoogleDriveException){SetStatus("Google Drive · sin conexión, se reintentará");return null;}
        catch(OperationCanceledException){SetStatus("Google Drive · sincronización cancelada");return null;}
        catch(Exception ex){SetStatus("Google Drive · error: "+ex.Message);return null;}
        finally{gate.Release();}
    }
}
