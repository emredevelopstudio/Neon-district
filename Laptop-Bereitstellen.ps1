# Kopiert den aktuellen Windows-Build in den freigegebenen Ordner, den der Laptop ueber Tailscale abholt.
# Grosse Dateien mit unveraendertem Inhalt werden NICHT neu kopiert, damit der Laptop sie nicht erneut herunterlaedt.
$ErrorActionPreference = 'Stop'

$src    = Join-Path $PSScriptRoot 'Builds\OpenWorldWindows'
$share  = 'C:\NeonDistrict-Builds'
$dst    = Join-Path $share 'OpenWorldWindows'
$backup = 'NeonDistrictOpenWorld_BackUpThisFolder_ButDontShipItWithYourGame'

if (-not (Test-Path (Join-Path $src 'NeonDistrictOpenWorld.exe'))) {
    Write-Error "Kein Build gefunden: $src\NeonDistrictOpenWorld.exe"
    exit 1
}
New-Item -ItemType Directory -Force $dst | Out-Null

# Grosse Dateien (>50 MB) mit identischem Inhalt ueberspringen, damit ihr Zeitstempel im Share gleich bleibt.
$skip = @()
Get-ChildItem $src -Recurse -File | Where-Object { $_.Length -gt 50MB -and $_.FullName -notmatch [regex]::Escape($backup) } | ForEach-Object {
    $rel    = $_.FullName.Substring($src.Length).TrimStart('\')
    $target = Join-Path $dst $rel
    if ((Test-Path $target) -and ((Get-Item $target).Length -eq $_.Length)) {
        if ((Get-FileHash $_.FullName -Algorithm MD5).Hash -eq (Get-FileHash $target -Algorithm MD5).Hash) {
            Write-Host "Unveraendert, wird uebersprungen: $rel"
            $skip += $_.Name
        }
    }
}

$rcArgs = @($src, $dst, '/MIR', '/XD', $backup, '/R:2', '/W:2', '/MT:8', '/NP', '/NFL', '/NDL')
if ($skip.Count -gt 0) { $rcArgs += '/XF'; $rcArgs += $skip }
& robocopy @rcArgs
if ($LASTEXITCODE -ge 8) {
    Write-Error "Kopieren fehlgeschlagen (robocopy-Code $LASTEXITCODE)"
    exit 1
}

$stand = "Stand: $(Get-Date -Format 'dd.MM.yyyy HH:mm') Uhr"
Set-Content -Path (Join-Path $share 'Stand.txt') -Value $stand -Encoding UTF8
Write-Host "LAPTOP-BEREITSTELLUNG OK - $stand"
exit 0
