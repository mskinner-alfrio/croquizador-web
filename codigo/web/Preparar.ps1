# Reune la web completa en una carpeta lista para publicar: estos archivos mas el motor 3D de Android, sin duplicarlo en las fuentes.
param([Parameter(Mandatory)][string]$Destino)
$ErrorActionPreference = 'Stop'
$web = $PSScriptRoot; $assets = Join-Path $web '..\android\app\src\main\assets'
if (Test-Path -LiteralPath $Destino) {
  $old = Get-ChildItem -LiteralPath $Destino -Force
  if ($old -and -not (Test-Path -LiteralPath (Join-Path $Destino 'visor.html'))) { throw "La carpeta $Destino tiene otras cosas; no se toca." }
  $old | Where-Object Name -ne '.git' | Remove-Item -Recurse -Force
}
foreach ($d in 'cad\vendor', 'licencias') { New-Item -ItemType Directory -Force -Path (Join-Path $Destino $d) | Out-Null }
foreach ($f in 'index.html', 'app.css', 'visor.html', 'manifest.webmanifest', 'js', 'icons') { Copy-Item -LiteralPath (Join-Path $web $f) -Destination $Destino -Recurse }
foreach ($f in 'worker.js', 'solid-engine.js', 'viewer.js') { Copy-Item -LiteralPath (Join-Path $assets "cad\$f") -Destination (Join-Path $Destino 'cad') }
foreach ($f in 'occt.wasm', 'occt.js', 'replicad.js') { Copy-Item -LiteralPath (Join-Path $assets "cad\vendor\$f") -Destination (Join-Path $Destino 'cad\vendor') }
foreach ($f in 'pinon', 'eje') { Copy-Item -LiteralPath (Join-Path $web "..\android\app\src\main\res\drawable-nodpi\${f}_preview.png") -Destination (Join-Path $Destino "icons\$f.png") }
foreach ($f in 'Replicad-MIT.txt', 'OpenCascadeJS-LGPL-2.1.txt', 'OCCT-Exception.txt', 'FreeType-FTL.txt', 'RapidJSON-MIT.txt') { Copy-Item -LiteralPath (Join-Path $assets "licenses\$f") -Destination (Join-Path $Destino 'licencias') }
Copy-Item -LiteralPath (Join-Path $web 'AVISO.txt') -Destination (Join-Path $Destino 'licencias')
[IO.File]::WriteAllText((Join-Path $Destino '.nojekyll'), '')
$root = (Resolve-Path -LiteralPath $Destino).ProviderPath.TrimEnd('\') + '\'
$files = Get-ChildItem -LiteralPath $Destino -Recurse -File | Where-Object { $_.Name -ne '.nojekyll' } | Sort-Object FullName
$mark = ($files | ForEach-Object { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }) -join ''
$sha = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::ASCII.GetBytes($mark))).Replace('-', '').Substring(0, 12).ToLower()
$list = @("'./'") + ($files | ForEach-Object { "'" + $_.FullName.Substring($root.Length).Replace('\', '/') + "'" })
$sw = [IO.File]::ReadAllText((Join-Path $web 'sw.js')).Replace('@VERSION@', "croquizador-$sha").Replace('/*@FILES@*/', ($list -join ', '))
[IO.File]::WriteAllText((Join-Path $Destino 'sw.js'), $sw)
"Web lista: $($files.Count + 1) archivos, marca $sha"
