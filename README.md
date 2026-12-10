# Croquizador de Ejes y Piñones

Dibuja piñones, ejes y conjuntos de piñones con sus medidas, míralos en 3D y saca el plano en PDF para el tornero.
Gratis y de código abierto. Creado por Kolopenco.

![Conjunto de piñones en Windows](capturas/windows-conjunto.png)

## Descargas y uso

| | Qué hacer | Qué incluye |
|---|---|---|
| **Windows** 10 u 11 | [Descargar el programa](https://github.com/mskinner-alfrio/croquizador-web/releases) (un solo archivo `.exe`, sin instalación) | Todo: piñones, ejes, mecanizados, conjuntos con cadenas, fotos y planos |
| **Android** 8 o posterior | [Descargar la aplicación](https://github.com/mskinner-alfrio/croquizador-web/releases) (archivo `.apk`) | Piñones, ejes, mecanizados y conjuntos, adaptado al móvil |
| **iPhone y cualquier navegador** | [Abrir la versión web](https://mskinner-alfrio.github.io/croquizador-web/) | Lo mismo que Android, en el navegador y también sin Internet. Todavía sin probar en un iPhone real |

- **Windows** puede avisar de que no conoce el programa: «Más información» → «Ejecutar de todas formas».
- **Android** pide permiso para instalar aplicaciones que no vienen de la tienda.
- **iPhone**: abre la web en Safari y usa Compartir → «Añadir a pantalla de inicio». Necesita iOS 16 o posterior.

<img src="capturas/android-pinon.png" width="260" alt="Editor de piñones en Android">

## Tus datos

Las piezas se quedan en tu equipo o en tu navegador. Para pasarlas de uno a otro,
usa «Exportar catálogo» e «Importar catálogo».

La versión web puede, si tú quieres, guardar el catálogo en tu Google Drive: solo ve los archivos que ella misma crea, y nada pasa por otros servidores.
Para añadirlo a tu propia copia de Windows o Android: [cómo conectar Google Drive](GOOGLE_DRIVE.md).

## Aviso

Se entrega sin ninguna garantía. **Comprueba siempre las medidas antes de fabricar una pieza.**

## Código fuente y licencias

El código está en [`codigo/`](codigo) y se publica con [licencia MIT](LICENSE). Cómo compilarlo: [COMPILAR.md](COMPILAR.md).
El motor 3D es Open CASCADE (LGPL 2.1 con excepción) y lo usan Replicad (MIT) y OCP (Apache 2.0). Los textos completos están en
[`codigo/licenses`](codigo/licenses) y [`licencias`](licencias).
