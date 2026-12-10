# Conectar Google Drive (opcional)

Las descargas públicas no llevan Google Drive. El código sí está preparado: solo falta que pongas **tu propio** permiso de Google, que es gratuito.

## Cómo funciona

- Cada persona entra con su cuenta. Las piezas, los conjuntos y las fotos se guardan en una carpeta de su Drive llamada «Croquizador de Ejes y Piñones».
- La aplicación solo ve los archivos que ella misma crea. El resto del Drive, no.
- Cada equipo conserva su copia y se puede trabajar sin conexión. Si una pieza se cambia en dos sitios a la vez, queda la más reciente y la otra se guarda como copia.
- Para que dos equipos compartan catálogo tienen que usar la misma cuenta de Google y permisos del mismo proyecto (el del paso 1).

## 1. Crear el proyecto en Google

1. Entra en <https://console.cloud.google.com> y crea un proyecto.
2. En «APIs y servicios» → «Biblioteca», busca **Google Drive API** y pulsa Habilitar.
3. En «Google Auth Platform», pulsa Empezar. Pon un nombre, tu correo y público **Externo**.
4. En «Acceso a datos», añade el permiso `https://www.googleapis.com/auth/drive.file`. No añadas ningún otro.
5. En «Público» puedes dejarlo en **Prueba** y apuntar los correos que podrán entrar (hasta 100), pero Google pedirá iniciar sesión cada 7 días.
   Con **Publicar app** deja de caducar; Google pide entonces una página web y una política de privacidad.

Ahora, en «Clientes», crea el que necesites de los siguientes.

## 2. Windows (no hace falta compilar)

1. Crea un cliente de tipo **Aplicación de escritorio** y descarga su archivo JSON.
2. Cámbiale el nombre a `google-oauth.json`.
3. Pulsa Windows + R, escribe `%LOCALAPPDATA%\CroquizadorEjesYPinones` y copia ahí el archivo.
4. Abre el programa: aparece el botón «Google Drive». Púlsalo y entra con tu cuenta.

No publiques ese archivo ni lo envíes a desconocidos.

## 3. Android (hay que compilarla)

Google reconoce la aplicación por su nombre interno y por la firma de quien la compila, así que la descarga pública no sirve para esto.

1. Compila la versión normal como explica [COMPILAR.md](COMPILAR.md), sin `-Ppublica`.
2. Averigua la huella de tu firma:
   `keytool -list -v -keystore "%USERPROFILE%\.android\debug.keystore" -alias androiddebugkey -storepass android`
3. Crea un cliente de tipo **Android** con el paquete `com.kolopenco.croquizador` y la huella **SHA-1** del paso anterior.
4. Instala tu APK y pulsa «Google Drive». Un cliente recién creado puede tardar unas horas en funcionar.

## 4. Web

1. Publica tu copia de la web en una dirección `https`.
2. Crea un cliente de tipo **Aplicación web**. En «Orígenes autorizados de JavaScript» pon el dominio (`https://ejemplo.github.io`) y en
   «URI de redireccionamiento autorizados» la dirección completa, con la barra final (`https://ejemplo.github.io/croquizador/`).
3. Copia el **ID de cliente** en `js/config.js`. No es secreto. El «secreto de cliente» no se usa: no lo copies en ningún sitio.

En la web, el permiso dura una hora. Después, «Sincronizar» pasa un momento por Google y vuelve.
