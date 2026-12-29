# Returns the key that lets the packaged widget talk to the companion. Made once and kept in build\widget-key.txt.
$file = Join-Path (Split-Path $PSScriptRoot -Parent) 'build\widget-key.txt'
if (-not (Test-Path $file)) {
  New-Item -ItemType Directory -Path (Split-Path $file) -Force | Out-Null
  [IO.File]::WriteAllText($file, [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N'))
}
[IO.File]::ReadAllText($file).Trim()
