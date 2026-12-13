# Setzt den aktuellen Supra-Sound in den Hauptbuild ein:
#  - 2JZ-Bank von mboyd5, Variante 7k (vom Projektinhaber gewaehlt)
#  - Turboflattern ("stututu") beim Gaswegnehmen
# Schritte: Bank kopieren, Quellcode als Spender kompilieren (Projekt bleibt
# unveraendert), nur die geaenderten Supra-Methoden in die Build-DLL
# uebertragen, alte DLL sichern, neue einsetzen.
$ErrorActionPreference = 'Stop'
$proj = 'C:\Users\Student\Desktop\auto game\Unity-Umstieg\NeonDistrictUnity'
$sp   = 'C:\Users\Student\AppData\Local\Temp\claude\85905d4f1564988a\d43ccf12-f8fd-407d-a9f7-8b3ec6e80f4f\scratchpad'
$U    = 'C:\Program Files\Unity\Hub\Editor\6000.6.7f1\Editor\Data'
$data = "$proj\Builds\OpenWorldWindows\NeonDistrictOpenWorld_Data"
$m    = "$data\Managed"
$va   = "$proj\Assets\StreamingAssets\VehicleAudio"
$tool = "$sp\cecilpatch\bin\Release\net10.0\cecilpatch.dll"
Set-Location $proj
function Stop-With($text) { Write-Host $text -ForegroundColor Red; Read-Host 'Enter'; exit 1 }
if (Get-Process NeonDistrictOpenWorld -ErrorAction SilentlyContinue) { Stop-With 'Bitte zuerst das Spiel schliessen.' }

Write-Host '1/4 2JZ-Bank (7k) kopieren ...'
$bank = "$sp\x2jz\2JZ 2.3 - 7K, 7.5K, 8K, 8.5K RPM\2jz 7k RPM\2jz 7k.bank"
if (-not (Test-Path $bank)) { Stop-With "7k-Bank nicht gefunden: $bank" }
Copy-Item $bank "$va\Toyota-Supra-2JZ-mboyd5-7000.bank" -Force
Copy-Item "$va\Toyota-Supra-2JZ-mboyd5-7000.bank", "$va\Toyota-Supra-2JZ-mboyd5-7000-Credits.txt" "$data\StreamingAssets\VehicleAudio\" -Force

Write-Host '2/4 Quellcode kompilieren ...'
& py -3.12 -I "$sp\fix_rsp.py" "$sp\player\e.rsp" | Out-Null
& "$U\DotNetSdk\dotnet.exe" exec "$U\DotNetSdk\sdk\8.0.318\Roslyn\bincore\csc.dll" -nologo "@$sp\player\e.rsp" | Select-String ' error ' | ForEach-Object { Write-Host $_ -ForegroundColor Red }
if ($LASTEXITCODE -ne 0) { Stop-With 'Kompilieren fehlgeschlagen - Build bleibt unveraendert.' }

Write-Host '3/4 Supra-Methoden in die Build-DLL uebertragen ...'
Copy-Item "$m\Assembly-CSharp.dll" "$sp\player\build-vor-supra.dll" -Force
& dotnet $tool "$sp\player\build-vor-supra.dll" "$sp\player\donor-e.dll" "$sp\player\step-engine.dll" $m Supra900FmodEngine Initialize BankRpm BankPitch
if ($LASTEXITCODE -ne 0) { Stop-With 'Uebertragen (Motor) fehlgeschlagen - Build bleibt unveraendert.' }
& dotnet $tool "$sp\player\step-engine.dll" "$sp\player\donor-e.dll" "$sp\player\build-mit-supra.dll" $m Supra900Effects .ctor Update PlayBlowOff UpdateBlowOffEnvelope BuildFlutterClip Gauss BandPass
if ($LASTEXITCODE -ne 0) { Stop-With 'Uebertragen (Effekte) fehlgeschlagen - Build bleibt unveraendert.' }

Write-Host '4/4 Einsetzen ...'
New-Item -ItemType Directory -Force "$proj\Projektmaterial\ToyotaSupraA80" | Out-Null
Copy-Item "$m\Assembly-CSharp.dll" "$proj\Projektmaterial\ToyotaSupraA80\Assembly-CSharp.vor-Supra-7k-Flattern.dll" -Force
Copy-Item "$sp\player\build-mit-supra.dll" "$m\Assembly-CSharp.dll" -Force
Write-Host 'Fertig: Supra mit 7k-Bank und Turboflattern ist im Hauptbuild.' -ForegroundColor Green
Read-Host 'Enter zum Schliessen'
