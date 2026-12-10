param(
    [Parameter(Mandatory=$true)][string]$EngineDirectory,
    [Parameter(Mandatory=$true)][string]$LicenseDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression
$taskOutput=[IO.Path]::GetFullPath($OutputDirectory)
[IO.Directory]::CreateDirectory($taskOutput) | Out-Null
$taskZip=Join-Path $taskOutput 'cad-payload.zip'
$taskManifest=Join-Path $taskOutput 'cad-manifest.json'
if([IO.File]::Exists($taskZip)){throw 'El paquete ya existe. Usa una carpeta de compilación nueva.'}
$taskSpecs=[Collections.Generic.List[object]]::new()
$taskStream=[IO.File]::Open($taskZip,[IO.FileMode]::CreateNew)
$taskArchive=[IO.Compression.ZipArchive]::new($taskStream,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach($taskSource in @(@{Root=$EngineDirectory;Prefix='cad_engine'},@{Root=$LicenseDirectory;Prefix='licenses'})) {
        $taskRoot=[IO.Path]::GetFullPath($taskSource.Root)
        foreach($taskFile in Get-ChildItem -LiteralPath $taskRoot -File -Recurse | Sort-Object FullName) {
            $taskRelative=$taskSource.Prefix+'/'+[IO.Path]::GetRelativePath($taskRoot,$taskFile.FullName).Replace('\','/')
            $taskHash=(Get-FileHash -LiteralPath $taskFile.FullName -Algorithm SHA256).Hash
            $taskSpecs.Add(@{Path=$taskRelative;Length=$taskFile.Length;Sha256=$taskHash})
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($taskArchive,$taskFile.FullName,$taskRelative,[IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    }
} finally {$taskArchive.Dispose();$taskStream.Dispose()}
[IO.File]::WriteAllText($taskManifest,($taskSpecs.ToArray() | ConvertTo-Json -Depth 5 -Compress),[Text.UTF8Encoding]::new($false))
dotnet publish (Join-Path $PSScriptRoot 'CroquizadorWpf.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=embedded -p:DebugSymbols=false "-p:CadPayloadPath=$taskZip" "-p:CadManifestPath=$taskManifest" -o (Join-Path $taskOutput 'app')
if($LASTEXITCODE -ne 0){throw 'No se ha podido publicar el EXE integrado.'}
