param([string]$Ziel='OpenWorldWindows')   # Standard: Hauptbuild (Verknuepfung 'Neon District spielen')
# Windows-Build. Ohne -Ziel wird direkt der Hauptbuild Builds\OpenWorldWindows gebaut.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$unity='C:\Program Files\Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe'
$log=Join-Path $root ('Projektmaterial\GrafikPerformance-20261110\Build-'+$Ziel+'.log')
New-Item -ItemType Directory -Force -Path (Split-Path $log) | Out-Null
$quiet=0; $deadline=(Get-Date).AddMinutes(90)
while($quiet -lt 4){
    if((Get-Date) -gt $deadline){throw 'Unity-Projekt wurde nicht frei.'}
    $busy=@(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^(Unity|NeonDistrictOpenWorld)$' })
    if($busy.Count -gt 0 -or (Test-Path (Join-Path $root 'Temp\UnityLockfile'))){$quiet=0}else{$quiet++}
    Start-Sleep -Seconds 5
}
$target=Join-Path $root ('Builds\'+$Ziel)
# Der Hauptbuild wird ueberschrieben (Unity ersetzt die Dateien), nicht vorab geloescht.
if($Ziel -ne 'OpenWorldWindows' -and (Test-Path -LiteralPath $target)){Remove-Item -LiteralPath $target -Recurse -Force}
$started=Get-Date
$p=Start-Process -FilePath $unity -ArgumentList @('-batchmode','-quit','-projectPath',('"'+$root+'"'),'-executeMethod','NeonGrafikBuild.Run','-neon-build-output',('Builds/'+$Ziel),'-logFile',('"'+$log+'"')) -PassThru -WindowStyle Hidden
$p.WaitForExit()
$min=[math]::Round(((Get-Date)-$started).TotalMinutes,1)
Select-String -Path $log -Pattern 'GRAFIK WINDOWS BUILD|error CS' | Select-Object -First 8 | ForEach-Object { $_.Line }
"Exit=$($p.ExitCode) Dauer=${min}min"
if($p.ExitCode -ne 0 -or -not(Test-Path (Join-Path $target 'NeonDistrictOpenWorld.exe'))){throw 'Build fehlgeschlagen'}
