# Builds the companion into dist\EdgeHUD. Run dist\EdgeHUD\EdgeHUD.exe afterwards.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
dotnet publish (Join-Path $root 'companion\src\EdgeHud.Companion') -c Release -o (Join-Path $root 'dist\EdgeHUD') --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
# Optional leveling guides, kept out of the repository. See the README.
foreach ($name in 'guides.json', 'professions.json', 'dungeons.json') {
	$guides = Join-Path $root "guides\$name"
	if (Test-Path $guides) { Copy-Item $guides (Join-Path $root 'dist\EdgeHUD') }
}
$maps = Join-Path $root 'guides\maps'
if (Test-Path $maps) { Copy-Item $maps (Join-Path $root 'dist\EdgeHUD') -Recurse -Force }
$key = & (Join-Path $PSScriptRoot 'widget-key.ps1')
[IO.File]::WriteAllText((Join-Path $root 'dist\EdgeHUD\widget-key.txt'), $key)
