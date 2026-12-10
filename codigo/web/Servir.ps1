# Servidor minimo para probar la web en este PC (solo accesible desde el propio PC).
param([Parameter(Mandatory)][string]$Carpeta, [int]$Puerto = 8123)
$root = (Resolve-Path -LiteralPath $Carpeta).ProviderPath.TrimEnd('\') + '\'
$types = @{ '.html' = 'text/html; charset=utf-8'; '.js' = 'text/javascript; charset=utf-8'; '.css' = 'text/css; charset=utf-8'; '.wasm' = 'application/wasm'; '.png' = 'image/png'; '.webmanifest' = 'application/manifest+json'; '.txt' = 'text/plain; charset=utf-8' }
$http = New-Object Net.HttpListener; $http.Prefixes.Add("http://localhost:$Puerto/"); $http.Start(); "Abierto en http://localhost:$Puerto/"
while ($http.IsListening) {
  $c = $http.GetContext()
  try {
    $rel = [Uri]::UnescapeDataString($c.Request.Url.AbsolutePath).TrimStart('/'); if (-not $rel) { $rel = 'index.html' }
    $file = [IO.Path]::GetFullPath([IO.Path]::Combine($root, $rel))
    if ($file.StartsWith($root) -and [IO.File]::Exists($file)) { $b = [IO.File]::ReadAllBytes($file); $c.Response.ContentType = $types[[IO.Path]::GetExtension($file)]; $c.Response.Headers['Cache-Control'] = 'no-cache'; $c.Response.ContentLength64 = $b.Length; $c.Response.OutputStream.Write($b, 0, $b.Length) } else { $c.Response.StatusCode = 404 }
  } catch {} finally { try { $c.Response.Close() } catch {} }
}
