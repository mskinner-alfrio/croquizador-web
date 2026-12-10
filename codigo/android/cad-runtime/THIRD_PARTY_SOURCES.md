# Fuentes del motor offline de Android 0.2

No se instala un motor de pago ni se hace una llamada a un servidor CAD.
Los archivos de assets/cad/vendor se cargan localmente y no se han modificado:

- Replicad 1.2.0, MIT. Fuente: https://github.com/sgenoud/replicad/tree/6ef8ae10f7cb708ec34c74b37f3be255c3c2dbc8
- replicad-opencascadejs 1.1.0, LGPL-2.1-only. Fuente/configuración exacta:
  https://github.com/sgenoud/replicad/tree/e4b05f67dc4e2393a876ce8c5064a9c93db05bf1/packages/replicad-opencascadejs
- Generador OpenCascade.js, commit ebd263f15337b440b391492af073662707e86482.
- Open CASCADE Technology V8_0_1, commit b8f597c677811d1f9f4d8a97f5ae2825c0353a42,
  LGPL 2.1 con excepción OCCT. Copia completa del código en corresponding-source/.
- FreeType 2.13.0, commit de8b92dd7ec634e9e2b25ef534c54a3537555c11, FTL.
- RapidJSON, commit 24b5e7a8b27f42fa16b96fc70aade9106cf7102f, MIT.

El directorio corresponding-source incluye archivos originales del kernel, del generador,
de la configuración de Replicad y de las dependencias C++ fijadas en DEPS.json del generador.
vendor conserva los paquetes npm originales, sus declaraciones y archivos de distribución.
Se verificó SHA-512 contra el campo integrity publicado por npm al descargarlos.

## Sustituir o reconstruir la biblioteca

La aplicación no restringe la modificación, depuración o sustitución permitida por LGPL.
El motor no está enlazado estáticamente con el código Kotlin: se carga desde tres recursos
separados de assets/cad/vendor/ (occt.js, occt.wasm y replicad.js).
Para sustituirlo, reemplazar esos recursos por una compilación compatible y recompilar
el APK con el wrapper Gradle incluido. No requiere cambiar los documentos del catálogo.
Conservar la clave de firma local si se necesita actualizar la misma instalación.

Para recompilar el motor desde código, extraer las fuentes suministradas y seguir los
scripts buildSingle/generateConfig del package.json de replicad-opencascadejs.
Estos fijan el generador single-threaded canary-ebd263f1. Su DEPS.json fija la versión
exacta de OCCT y de las dependencias. Requiere herramientas externas de compilación
(Docker/Emscripten/ytt); no se han instalado para construir esta app ni hacen falta al usuario.
No usar la compilación multihilo: la integración Android utiliza el worker single-threaded.

solid-engine.js, worker.js, host.html y viewer.js son la integración de esta aplicación,
no modificaciones de las bibliotecas anteriores. La parte de cotas se compone en Kotlin.

Otras bibliotecas: AndroidX, Kotlin, Gson, ZXing y PDFBox Android, Apache 2.0;
Bouncy Castle, MIT. Los avisos se incluyen en assets/licenses y los originales de los paquetes.
