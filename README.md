<p align="center"><img src="capturas/portada.png" alt="Croquizador de Ejes y Piñones en Windows y en el móvil, con un plano impreso"></p>

<h3 align="center">Mides la pieza, la dibujas en un momento y el tornero recibe un plano claro.</h3>

<p align="center">Gratis, en español y de código abierto. Sin cuentas, sin cuotas y sin publicidad.</p>

<p align="center">
  <a href="https://github.com/mskinner-alfrio/croquizador-web/releases/latest"><img src="capturas/boton-windows.svg" width="250" alt="Descargar para Windows"></a>
  <a href="https://github.com/mskinner-alfrio/croquizador-web/releases/latest"><img src="capturas/boton-android.svg" width="250" alt="Descargar para Android"></a>
  <a href="https://mskinner-alfrio.github.io/croquizador-web/"><img src="capturas/boton-web.svg" width="250" alt="Abrir la versión web"></a>
</p>

## ¿Para qué sirve?

Se rompe un piñón o un eje y no hay plano. Con Croquizador tomas las medidas, montas la pieza tramo a tramo y tienes sus vistas con cotas,
el 3D y un PDF para encargarla. La pieza queda guardada: la próxima vez solo hay que buscarla.

<table>
  <tr>
    <td width="50%" align="center"><img src="capturas/giro-pinon.gif" alt="Piñón doble girando en 3D"><br><b>Piñones</b><br>de cadena, de módulo y para banda metálica, con una o varias coronas</td>
    <td width="50%" align="center"><img src="capturas/giro-eje.gif" alt="Eje mecanizado girando en 3D"><br><b>Ejes</b><br>con chaveteros, roscas, ranuras para circlip, planos y chaflanes</td>
  </tr>
</table>

## Un plano que se entiende

Vista lateral, las dos frontales y la isométrica, con sus cotas y los datos de la pieza, en una hoja A4. Las líneas son vectoriales: se amplían sin
perder nitidez. El código QR guarda la geometría, así que **desde el propio papel se puede recuperar la pieza** para modificarla.

<p align="center"><img src="capturas/plano-eje.png" alt="Plano en PDF de un eje con cotas, isométrica y código QR"></p>

## Dibuja la pieza por tramos

Añades cuerpos y coronas, los ordenas arrastrando y escribes las medidas. Las cadenas normalizadas y las roscas métricas ya vienen dentro, y la
aplicación avisa si un taladro o un chavetero no cabe.

<p align="center"><img src="capturas/windows-pinon.png" alt="Editor de piñones en Windows"></p>

## Monta la máquina entera

Coloca los piñones como van en la máquina, pasa las cadenas y marca cuál lleva el motor. Croquizador calcula **los eslabones aproximados de cada cadena,
hacia dónde gira cada eje y a qué velocidad**. También puedes poner de fondo una foto de la máquina, a escala.

<p align="center"><img src="capturas/plano-conjunto.png" alt="Hoja de un conjunto de piñones con cadenas, giro y velocidades"></p>

## También en el móvil

A pie de máquina, con el móvil en la mano. En la imagen, la versión web; la de Android hace lo mismo.

<p align="center"><img src="capturas/movil.png" alt="Inicio, editor, vista 3D y conjunto de piñones en el móvil"></p>

## Qué incluye

| | |
|---|---|
| **Piezas** | Piñones de cadena y de módulo, bandas metálicas y ejes de sección redonda o cuadrada |
| **Mecanizados** | Chaveteros, prisioneros, taladros, roscas, cajeados, ranuras para circlip, chaflanes y radios |
| **Conjuntos** | Cadenas, tensores, engranes, sentido de giro, velocidades y foto de fondo |
| **Catálogo** | Buscador, foto y ficha de cada pieza, y en qué conjuntos está montada |
| **Compartir** | El mismo catálogo se abre en Windows, en Android y en la web |

## Cómo empezar

- **Windows 10 u 11:** [descarga el `.exe`](https://github.com/mskinner-alfrio/croquizador-web/releases/latest) y ábrelo; es un solo archivo. Si Windows avisa de que no lo conoce: «Más información» → «Ejecutar de todas formas».
- **Android 8 o posterior:** [descarga el `.apk`](https://github.com/mskinner-alfrio/croquizador-web/releases/latest) y ábrelo. El móvil pedirá permiso para instalar aplicaciones que no vienen de la tienda.
- **iPhone:** abre [la versión web](https://mskinner-alfrio.github.io/croquizador-web/) en Safari y usa Compartir → «Añadir a pantalla de inicio». Necesita iOS 16 o posterior. Todavía no está probada en un iPhone real: si algo falla, [cuéntalo aquí](https://github.com/mskinner-alfrio/croquizador-web/issues).

Las tres funcionan sin Internet; la web, después de abrirla la primera vez.

## Tus piezas son tuyas

Se guardan en tu equipo o en tu navegador, y se pasan de uno a otro con «Exportar catálogo» e «Importar catálogo».

La versión web puede además, si tú quieres, guardarlas en tu Google Drive: solo ve los archivos que crea Croquizador, y no pasan por ningún otro
servidor. Para añadirlo a tu propia copia de Windows o Android: [cómo conectar Google Drive](GOOGLE_DRIVE.md).

## Aviso

Se entrega sin ninguna garantía. **Comprueba siempre las medidas antes de fabricar una pieza.**

## Código y licencias

El código está en [`codigo/`](codigo), con [licencia MIT](LICENSE). Cómo compilarlo: [COMPILAR.md](COMPILAR.md).
El motor 3D es Open CASCADE (LGPL 2.1 con excepción), a través de Replicad (MIT) y OCP (Apache 2.0). Los textos completos están en
[`codigo/licenses`](codigo/licenses) y [`licencias`](licencias).

<p align="center"><sub>Creado por <b>Kolopenco</b></sub></p>
