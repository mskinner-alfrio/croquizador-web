# Compilar

Todas las órdenes se ejecutan en PowerShell, dentro de la carpeta `codigo`. Usa una ruta sin eñes ni acentos: con ellos falla la compilación de Android.

## Windows

Hace falta el SDK de .NET 8 y Python 3.12 de 64 bits (para construir el motor 3D; solo la primera vez).

```powershell
py -3.12 -m venv .venv-cad
./.venv-cad/Scripts/python.exe -m pip install -r ./wpf_stage/cad_engine/requirements-build.txt
./.venv-cad/Scripts/python.exe -m PyInstaller --noconfirm --distpath ./cad-dist --workpath ./cad-build ./wpf_stage/cad_engine/build_worker.spec
./wpf_stage/BuildStandalone.ps1 -EngineDirectory "$PWD/cad-dist/CroquizadorCad" -LicenseDirectory "$PWD/licenses" -OutputDirectory "$PWD/salida"
```

El programa queda en `salida/app`. `BuildStandalone.ps1` necesita PowerShell 7.

## Android

Hace falta Android Studio con el SDK 36. Desde `codigo/android`:

```powershell
./gradlew.bat -Ppublica :app:assembleRelease
```

Con `-Ppublica` sale la versión sin Google Drive y sin permiso de Internet. Sin ella (`:app:assembleDebug`), la que admite Drive.
Se firma con la clave de depuración de tu equipo: para actualizar sin desinstalar, compila siempre con la misma.

## Web

No se compila. Este script junta los archivos con el motor 3D en una carpeta lista para publicar:

```powershell
./web/Preparar.ps1 -Destino ./salida-web
```

Para abrirla en tu ordenador: `./web/Servir.ps1 -Carpeta ./salida-web` y entra en <http://localhost:8123>.
