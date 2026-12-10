# Intercambio local de catálogos — CEP-CATALOG versión 1

Archivo `.cecatalogo`: ZIP UTF-8, sin rutas absolutas, ejecutables, sincronización ni servicios externos.

## Contenido

- `manifest.json`: `Format="CEP-CATALOG"`, `Version=1`, `DocumentSchemaVersion=7`, `Units="mm"`, `Origin="Windows"|"Android"`, fecha UTC, versión de aplicación, SHA-256 de `catalog.json`, `Photos` y `ReservedNumbers`.
- `catalog.json`: `CatalogEnvelope` esquema 7 con documentos completos. Los modelos son los mismos que guarda `documents.json`: orden axial, dimensiones, agujeros, acabados, ranuras, roscas, chaveteros, mecanizados, ficha y referencias de fotografías.
- `photos/<sha256>.<extensión>`: fotografías verificadas por contenido, referenciadas por `photo:<sha256>.<extensión>` en los documentos. Extensiones JPG/JPEG/PNG/BMP.

Todas las medidas se expresan en milímetros. Las coordenadas axiales derivadas no se almacenan. Los identificadores de elementos y sus asociaciones se preservan. Fechas ISO 8601 UTC; números JSON con punto decimal. GUID persistente por documento: identidad independiente de su código visible.

## Numeración y plataformas

Windows crea P-/E-; Android creará PM-/EM-. La importación conserva el código original. Duplicar o conservar ambas crea una identidad nueva y un código de la plataforma receptora. Los prefijos no garantizan unicidad entre dos ordenadores ni entre dos móviles: siempre se revisan identidad y código.

`ReservedNumbers` contiene máximos ya reservados para cada prefijo P, E, PM, EM, incluidos números borrados. Los campos heredados `LastSprocketNumber` y `LastShaftNumber` de `catalog.json` son **exclusivamente máximos P y E**, no PM/EM. Un lector Android debe mantener aparte sus contadores PM/EM y conservar los originales P/E al reexportar. Nunca usar fechas como autoridad para sobrescribir.

## Revisión y seguridad

Validar todo el archivo antes de ofrecer su importación. Identidades y códigos únicos dentro del paquete. Versiones posteriores incompatibles: rechazar, no abrir con valores por defecto. Archivo/total descomprimido máximo 512 MB, catálogo 32 MB, fotografía 32 MB/40 megapíxeles, hasta 10.000 documentos.

El lector comprueba hashes, nombres de entradas, referencias, modelo paramétrico y enlaces de mecanizados. No extrae rutas del ZIP. Los hashes detectan daños: **no constituyen firma ni autentican al proveedor**.

Conflictos de identidad/contenido y de código se presentan antes de escribir. Si identidad y código colisionan con dos piezas locales distintas, solo se ofrece conservar local o conservar ambas. Se exige elección explícita. Importación atómica del catálogo bajo bloqueo y comprobación del estado revisado. Copia `documents-antes-importar-*` fuera de la retención automática. Las fotografías nuevas son inmutables por hash: si falla la escritura del catálogo pueden quedar fotos no referenciadas, pero nunca se sustituyen fotos existentes ni se importa parcialmente una pieza.

No se propagan eliminaciones. Importar no sustituye globalmente el catálogo. Puede exportarse una selección o el catálogo completo. Restaurar una copia sigue siendo una operación separada en Configuración.

El código CEP/QR del plano sigue siendo geometría solamente, independiente de este archivo de catálogo. El modelo JSON sigue siendo completamente serializable y apto para incrustarlo en PDF.

Android aún no está implementado en esta entrega: se ha preparado y probado el contrato y los códigos PM/EM, no una aplicación móvil.
