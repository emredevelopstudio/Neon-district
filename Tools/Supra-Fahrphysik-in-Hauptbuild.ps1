# Setzt die Supra-Fahrphysik (F82-/Fable-Abstimmung) in den Hauptbuild ein.
# Wartet, bis das Spiel geschlossen ist, sichert die alte DLL und setzt die
# vorbereitete ein (nur Supra-Werte, F82-Handling-Pfad fuer den Supra).
$ErrorActionPreference = 'Stop'
$proj = 'C:\Users\Student\Desktop\auto game\Unity-Umstieg\NeonDistrictUnity'
$sp   = 'C:\Users\Student\AppData\Local\Temp\claude\85905d4f1564988a\d43ccf12-f8fd-407d-a9f7-8b3ec6e80f4f\scratchpad'
$m    = "$proj\Builds\OpenWorldWindows\NeonDistrictOpenWorld_Data\Managed"
$neu  = "$sp\player\build-fable.dll"
$vor  = "$sp\player\build-vor-fable.dll"
while (Get-Process NeonDistrictOpenWorld -ErrorAction SilentlyContinue) { Start-Sleep -Seconds 3 }
if ((Get-FileHash "$m\Assembly-CSharp.dll").Hash -ne (Get-FileHash $vor).Hash) {
    Write-Host 'Build-DLL hat sich inzwischen geaendert - nichts eingesetzt.'; exit 2
}
Copy-Item "$m\Assembly-CSharp.dll" "$proj\Projektmaterial\ToyotaSupraA80\Assembly-CSharp.vor-Supra-Fahrphysik.dll" -Force
Copy-Item $neu "$m\Assembly-CSharp.dll" -Force
Write-Host 'Fertig: Supra-Fahrphysik ist im Hauptbuild.'
