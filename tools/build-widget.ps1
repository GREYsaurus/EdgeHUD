# Puts the iCUE widget together in build\widget from the companion's own HUD page, so there is one copy
# of the HUD. Makes the .icuewidget file too when Corsair's icuewidget tool is installed.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$page = Join-Path $root 'companion\src\EdgeHud.Companion\wwwroot'
$out = Join-Path $root 'build\widget'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $out 'resources') -Force | Out-Null
Copy-Item (Join-Path $root 'widget\manifest.json'), (Join-Path $page 'hud.css') $out
Copy-Item (Join-Path $page 'resources\icon.svg') (Join-Path $out 'resources')
$key = & (Join-Path $PSScriptRoot 'widget-key.ps1')
$script = [IO.File]::ReadAllText((Join-Path $page 'hud.js')).Replace('WIDGET_KEY = ""', "WIDGET_KEY = `"$key`"")
[IO.File]::WriteAllText((Join-Path $out 'hud.js'), $script)
# iCUE evaluates the title as a script expression, so there it needs quotes.
$html = [IO.File]::ReadAllText((Join-Path $page 'index.html')).Replace('<title>EdgeHUD</title>', "<title>'EdgeHUD'</title>")
[IO.File]::WriteAllText((Join-Path $out 'index.html'), $html)
Write-Host "Widget folder: $out"
if (Get-Command icuewidget -ErrorAction SilentlyContinue) {
  icuewidget validate $out
  if ($LASTEXITCODE -eq 0) { icuewidget package $out }
} else {
  Write-Host 'To make the .icuewidget file, install the tool with: npm install -g icuewidget-cli'
}
