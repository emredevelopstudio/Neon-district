param(
    [Parameter(Mandatory)][string]$Herkunft,
    [Parameter(Mandatory)][string]$Startstand,
    [Parameter(Mandatory)][string]$Ausgabe,
    [ValidateSet('Gesamt','Werkshof','Fortsetzung','Golf','Disponent','Kreuzung','KreuzungVorher')][string]$Abschnitt='Gesamt'
)
$ErrorActionPreference = 'Stop'
$receipt = Get-Content -Raw -LiteralPath $Herkunft | ConvertFrom-Json
if($receipt.qaNachher.className -ne 'NeonKonvoiPruefung'){throw 'Die Prüfregistrierung gehört zu einem anderen Test.'}
$exe = (Resolve-Path -LiteralPath $receipt.testExe).Path
$data = Join-Path (Split-Path -Parent $exe) 'NeonDistrictOpenWorld_Data/Managed/Assembly-CSharp.dll'
if((Get-FileHash -LiteralPath $data).Hash -ne $receipt.assemblyCSharpSha256){throw 'Spielassembly unterscheidet sich von ihrer Herkunft.'}
$fixture = (Resolve-Path -LiteralPath $Startstand).Path
$out = [IO.Path]::GetFullPath($Ausgabe)
if((Test-Path -LiteralPath $out) -and @(Get-ChildItem -Force -LiteralPath $out).Count -gt 0){throw "Belegordner belegt: $out"}
[IO.Directory]::CreateDirectory($out) | Out-Null
Copy-Item -LiteralPath $Herkunft -Destination (Join-Path $out 'Herkunft.json')
[pscustomobject]@{quelle=$fixture;startstandSha256=(Get-FileHash -LiteralPath $fixture).Hash;buildGuid=$receipt.buildGuid;assemblyCSharp=$receipt.assemblyCSharpSha256} |
    ConvertTo-Json | Set-Content (Join-Path $out 'Fahrgrundlage.json') -Encoding utf8
$flags = '-career-chapter3-check "' + $out + '" -chapter3-road-assistance -chapter3-fixture "' + $fixture +
    '" -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 -force-d3d11 -logFile "' + $out + '/Player.log"'
if($Abschnitt -eq 'Werkshof'){$flags+=' -chapter3-yard-check'}
if($Abschnitt -eq 'Fortsetzung'){$flags+=' -chapter3-final-resume'}
if($Abschnitt -eq 'Golf'){$flags+=' -chapter3-golf-check'}
if($Abschnitt -eq 'Disponent'){$flags+=' -chapter3-freigabe-werkshof'}
if($Abschnitt -in @('Kreuzung','KreuzungVorher')){$flags+=' -chapter3-freigabe-kreuzung'}
if($Abschnitt -eq 'KreuzungVorher'){$flags+=' -chapter3-kreuzung-vorher'}
if($Abschnitt -eq 'Gesamt' -and (Split-Path -Leaf (Split-Path -Parent $receipt.original)) -in @('NeonDistrict-Fontanelles','NeonDistrict-Wohnwagen','NeonDistrict','NeonDistrict-Nachtfahrt-Finale','NeonDistrict-Nachtfahrt-Freigabe')){$flags+=' -chapter3-freigabespur'}
$process = & (Join-Path $PSScriptRoot 'Start-Pruefplayer.ps1') -Exe $exe -Argumente $flags
if(!$process.WaitForExit(4500000)){
    [void]$process.CloseMainWindow()
    if(!$process.WaitForExit(5000)){$process.Kill();$process.WaitForExit()}
    throw 'Die 75-minütige Fahrprüfung hat ihr Zeitlimit erreicht.'
}
[pscustomobject]@{exitCode=$process.ExitCode;endUtc=[datetime]::UtcNow.ToString('o');qaAssembly=$receipt.qaNachher.className} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'Prozess.json') -Encoding utf8
$record=Get-Content -LiteralPath (Join-Path $out 'Ergebnis.txt') -TotalCount 1
if($record -ne 'PASS' -or $process.ExitCode -ne 0){throw "Zusatzfahrt $record"}
$record
