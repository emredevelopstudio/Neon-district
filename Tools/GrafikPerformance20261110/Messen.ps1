param(
    [Parameter(Mandatory=$true)][string]$Build,          # Ordner unter Builds\, z. B. GrafikVorher-20261110
    [ValidateSet('Welt','Fahrt','Nacht','Villa','Profil','AA','Grafik','Garage','Schatten','Innen','Ridge')][string]$Modus='Welt',
    [string]$Label='Vorher',
    [int]$Quality=5,
    [switch]$Alt   # Nachher-Build mit -neon-grafik-alt: exakt das alte Ultra-Profil als Referenz
)
# Feste Mess-Routen fuer Grafik/Performance, gleicher Ablauf fuer Vorher und Nachher.
# Welt : Autobahn 220 km/h, Bergpass, Neon-Ring, Suzuka, Ridge, Innenstadt Nacht+Regen,
#        Villa Sa Cala (Wohnen), Stadtblick-Garage, Hauptmenue (kinematische Kamerafahrt)
# Fahrt: physische Fahrten mit Originalregler: Innenstadt 55, Autobahn 120, Werkstatt 35 (Tag)
# Nacht: wie Fahrt, aber Nacht
# Villa: Villa Sa Cala Wohnbereich + Garage, Standbild und Gehen (CharacterController)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$exe=Join-Path $root ('Builds\'+$Build+'\NeonDistrictOpenWorld.exe')
if(-not(Test-Path -LiteralPath $exe)){throw "Build fehlt: $exe"}
function Busy { @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^(Unity|NeonDistrictOpenWorld|UnityShaderCompiler)$' }) }
# Auf ein ruhiges System warten (keine fremden Unity-Builds/Spieler), max. 90 min.
$quiet=0; $deadline=(Get-Date).AddMinutes(90)
while($quiet -lt 6){
    if((Get-Date) -gt $deadline){throw 'System wurde nicht ruhig (fremde Unity-Prozesse).'}
    if((Busy).Count -gt 0){$quiet=0}else{$quiet++}
    Start-Sleep -Seconds 5
}
$out=Join-Path $root ('Projektmaterial\GrafikPerformance-20261110\'+$Label+'-'+$Modus)
if(Test-Path -LiteralPath $out){Remove-Item -LiteralPath $out -Recurse -Force}
New-Item -ItemType Directory -Force -Path $out | Out-Null
$a=@('-screen-width','1920','-screen-height','1080','-screen-fullscreen','0',
     '-neon-skip-menu','-neon-mute-audio','-logFile',('"'+(Join-Path $out 'Player.log')+'"'),
     '-neon-performance-qa',('"'+$out+'"'),'-neon-performance-quality',"$Quality",'-neon-city-timings',
     '-neon-performance-stationary-seconds','8','-neon-performance-motion-seconds','12','-neon-performance-allow-background','-neon-performance-skip-unloadable')
if($Alt){$a+='-neon-grafik-alt'}
switch($Modus){
  'Welt'  { $a+=@('-neon-performance-world-tour','-neon-performance-clean-probe','-neon-performance-forest-revisit') }
  'Fahrt' { $a+=@('-neon-performance-api-comparison','-neon-performance-clean-probe') }
  'Nacht' { $a+=@('-neon-performance-api-comparison','-neon-night','-neon-performance-clean-probe') }
  'Villa' { $a+=@('-neon-performance-api-comparison','-neon-performance-villa-suite') }
  # Feste Kamera Innenstadt, Kategorien einzeln ausgeblendet (Engpass-Analyse)
  'Profil'{ $a+=@('-neon-city-profile-suite') }
  # Feste Kamera Innenstadt: MSAA 4x gegen TAA und SMAA
  'AA'    { $a+=@('-neon-city-profile-suite','-neon-native-aa-experiment') }
  # A/B-Vergleich Look/AO/AA/Schatten an festen Kameras (nur Nachher-Build)
  'Garage'{ $a+=@('-neon-performance-api-comparison','-neon-performance-villa-suite','-neon-villa-gpu-costs') }
  'Grafik'{ $a+=@('-neon-grafik-suite') }
  'Ridge'{ $a+=@('-neon-ridge-suite') }
  'Innen'{ $a+=@('-neon-grafik-suite','-neon-grafik-innen') }
  'Schatten'{ $a+=@('-neon-grafik-suite','-neon-grafik-schatten') }
}
$started=[DateTime]::UtcNow
$p=Start-Process -FilePath $exe -ArgumentList $a -WorkingDirectory $root -WindowStyle Normal -PassThru
Write-Output ("PID="+$p.Id+" Out="+$out)
$foreign=@{}; $limit=(Get-Date).AddMinutes(25)
while(-not $p.HasExited){
    if((Get-Date) -gt $limit){ $p.Kill(); throw 'Zeitlimit 25 min ueberschritten' }
    foreach($x in (Busy)){ if($x.Id -ne $p.Id){ $foreign[$x.ProcessName+':'+$x.Id]=(Get-Date).ToString('HH:mm:ss') } }
    Start-Sleep -Seconds 3
}
$p.WaitForExit()
$contamination=if($foreign.Count){'VERFAELSCHT durch '+(($foreign.GetEnumerator()|ForEach-Object{$_.Key+'@'+$_.Value}) -join ', ')}else{'sauber (keine fremden Unity-Prozesse)'}
Set-Content -LiteralPath (Join-Path $out 'Messbedingungen.txt') -Value ("Start UTC $started; Ende UTC "+[DateTime]::UtcNow+"; $contamination") -Encoding UTF8
"Bedingungen: $contamination"
$r=Join-Path $out 'Performance-QA.json'
if(-not(Test-Path -LiteralPath $r) -or (Get-Item -LiteralPath $r).LastWriteTimeUtc -lt $started){throw ('Kein Bericht, Exit '+$p.ExitCode)}
$j=Get-Content -LiteralPath $r -Raw | ConvertFrom-Json
"passed=$($j.passed) exit=$($p.ExitCode) gpu=$($j.gpu) api=$($j.graphicsApi) quality=$($j.quality) msaa=$($j.msaa) scale=$($j.renderScale) shadows=$($j.shadowDistance)m/$($j.shadowCascades) grass=$($j.grassDetail) trees=$($j.treeDetail)"
"reason: $($j.reason)"
$j.probes | ForEach-Object {
  $f=if($_.focused){''}else{' (Hintergrund)'}
  ('{0,-28} {1,-30} avg {2,6:F1}  1%low {3,6:F1}  p99 {4,6:F1}ms  >33ms {5,4} >50ms {6,4}  cpu {7,5:F1} rt {8,5:F1} gpu {9,5:F1}' -f $_.site,$_.phase,$_.averageFps,$_.onePercentLowFps,$_.p99Ms,$_.framesOver33Ms,$_.framesOver50Ms,$_.cpuMedianMs,$_.renderMedianMs,$_.gpuMedianMs) + $f
}

