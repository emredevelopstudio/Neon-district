# Kopiert den eigenen Quellcode von Neon District in ein sauberes GitHub-Repo (eigener Ordner, eigene Historie)
# und committet/pusht die Aenderungen. Beliebig oft ausfuehrbar.
# shortcut: nur Code + Einstellungen (keine Modelle/Texturen/Sounds, ~14 GB waeren zu gross fuer kostenloses Git LFS);
#           Assets erst aufnehmen, wenn Lizenzen geklaert und LFS-Speicher gebucht ist.
param(
    [string]$Ziel = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\NeonDistrict-GitHub'),
    [string]$Nachricht = ("Stand " + (Get-Date -Format 'yyyy-MM-dd HH:mm')),
    [switch]$OhnePush
)
$ErrorActionPreference = 'Stop'
$Quelle = $PSScriptRoot
$Ziel = [IO.Path]::GetFullPath($Ziel)
New-Item -ItemType Directory -Force $Ziel | Out-Null

$code = '*.cs','*.shader','*.hlsl','*.cginc','*.compute','*.asmdef','*.asmref','*.uss','*.uxml','*.inputactions'
$codeMeta = $code | ForEach-Object { "$_.meta" }
$skripte = '*.ps1','*.py','*.js','*.cs','*.md','*.tsv','*.cmd','*.yaml'  # keine *.json: dort liegen nur Mess-Berichte
# Fremdcode, Geheimnisse, Laufzeitkram
$ohneOrdner = 'FMOD','ThirdParty','node_modules','python','site-packages','_deps312','__pycache__','.firebase','Library','Temp','Logs'
$ohneDateien = '*.dpapi','*.log','*.pyc','*.dll','*.exe'
$max = 5MB  # GitHub warnt ab 50 MB, blockt ab 100 MB

function Spiegeln($von, $nach, $muster) {
    $a = @((Join-Path $Quelle $von), (Join-Path $Ziel $nach)) + $muster + @('/MIR','/MAX:' + $max,'/XD') + $ohneOrdner + @('/XF') + $ohneDateien + @('/NFL','/NDL','/NJH','/NJS','/NP','/R:1','/W:1')
    robocopy @a | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy $von fehlgeschlagen ($LASTEXITCODE)" }
}

Spiegeln 'Assets' 'Assets' ($code + $codeMeta)
Spiegeln 'Packages' 'Packages' @('*.*')
Spiegeln 'ProjectSettings' 'ProjectSettings' @('*.*')
Spiegeln 'Firebase' 'Firebase' @('*.*')
Spiegeln 'Tools' 'Tools' $skripte
foreach ($d in 'README.md','CREDITS.md','LICENSE','render.yaml','Laptop-Bereitstellen.ps1','Spielpaket-packen.ps1','GitHub-Export.ps1','.vsconfig') {
    if (Test-Path (Join-Path $Quelle $d)) { Copy-Item (Join-Path $Quelle $d) $Ziel -Force }
}
if (-not (Test-Path (Join-Path $Ziel '.gitignore'))) {
    "Library/`nTemp/`nObj/`nLogs/`nUserSettings/`nBuilds/`n*.csproj`n*.sln`n*.slnx`nnode_modules/`n*.log`n*.dpapi`n" | Set-Content (Join-Path $Ziel '.gitignore') -Encoding utf8
}

Push-Location $Ziel
try {
    if (-not (Test-Path .git)) { git init -b main | Out-Null; git config core.autocrlf false }
    git add -A
    if (git status --porcelain) {
        git commit -q -m $Nachricht
        Write-Host "Commit erstellt: $Nachricht"
    } else { Write-Host 'Keine Aenderungen.' }
    if (-not $OhnePush -and (git remote)) { git push -u origin main }
    elseif (-not (git remote)) { Write-Host 'Noch kein GitHub-Remote: git remote add origin <URL>' }
} finally { Pop-Location }
