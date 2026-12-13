# Packt den fertigen Windows-Build verlustfrei (7-Zip, LZMA2) fuer GitHub Releases.
# Aus ca. 18 GB werden ca. 6 GB; Teile mit hoechstens 1900 MB, weil GitHub pro Datei maximal 2 GB annimmt.
# Entpacken: Teil .7z.001 mit 7-Zip oeffnen, die anderen Teile muessen daneben liegen.
param(
    [string]$Build = (Join-Path $PSScriptRoot 'Builds\OpenWorldWindows'),
    [string]$Ziel = (Join-Path (Split-Path $PSScriptRoot -Parent) 'Buildkopien\Spielpaket')
)
$ErrorActionPreference = 'Stop'
# niedrige Prioritaet (7-Zip erbt sie), damit laufende Spieltests nicht ruckeln
[System.Diagnostics.Process]::GetCurrentProcess().PriorityClass = 'BelowNormal'
$sieben = 'C:\Program Files\7-Zip\7z.exe'
if (-not (Test-Path $sieben)) { throw "7-Zip fehlt: $sieben" }
if (-not (Test-Path (Join-Path $Build 'NeonDistrictOpenWorld.exe'))) { throw "Kein Build in $Build" }

$name = 'NeonDistrict-Windows-' + (Get-Date -Format 'yyyy-MM-dd')
New-Item -ItemType Directory -Force $Ziel | Out-Null
Get-ChildItem $Ziel -Filter "$name.7z*" | Remove-Item -Force   # alte Teile vom selben Tag, sonst haengt 7-Zip an

# Unity-Sicherungsordner und interne Build-Notizen gehoeren nicht ins Spiel
& $sieben a -t7z -m0=lzma2 -mx=7 -mmt=on -v1900m (Join-Path $Ziel "$name.7z") (Join-Path $Build '*') `
    '-xr!*_BackUpThisFolder_ButDontShipItWithYourGame' '-x!Build-Info.txt'
if ($LASTEXITCODE -ne 0) { throw "7-Zip Fehler $LASTEXITCODE" }

# Pruefen, dass das Archiv vollstaendig und lesbar ist
& $sieben t (Join-Path $Ziel "$name.7z.001") | Select-Object -Last 3
if ($LASTEXITCODE -ne 0) { throw "Archivtest fehlgeschlagen" }

$teile = Get-ChildItem $Ziel -Filter "$name.7z.*" | Sort-Object Name
$teile | Get-FileHash -Algorithm SHA256 | ForEach-Object { '{0}  {1}' -f $_.Hash.ToLower(), (Split-Path $_.Path -Leaf) } |
    Set-Content -Encoding ascii (Join-Path $Ziel "$name-SHA256.txt")
$roh = (Get-ChildItem $Build -Recurse -File | Measure-Object Length -Sum).Sum
$gepackt = ($teile | Measure-Object Length -Sum).Sum
'{0} Teile, {1:N1} GB statt {2:N1} GB -> {3}' -f $teile.Count, ($gepackt / 1GB), ($roh / 1GB), $Ziel
