param([string]$Out, [switch]$Svj, [string]$Exe = 'C:\Users\Emre\Desktop\auto game\Unity-Umstieg\NeonDistrictUnity\Builds\OpenWorldWindows\NeonDistrictOpenWorld.exe')
$save = Join-Path $env:USERPROFILE 'AppData\LocalLow\DefaultCompany\NeonDistrictUnity'
$bak = Join-Path (Split-Path $Out) 'save-backup'
if (-not (Test-Path $bak)) {
  New-Item -ItemType Directory -Force $bak | Out-Null
  Get-ChildItem $save -Force | Where-Object { $_.Name -notmatch '^Player(-prev)?\.log$' -and $_.Name -ne 'Unity' } | Copy-Item -Destination $bak -Recurse -Force
  reg export 'HKCU\Software\DefaultCompany\NeonDistrictUnity' (Join-Path $bak 'prefs.reg') /y | Out-Null
}
if ($Svj) { Set-ItemProperty -Path 'HKCU:\Software\DefaultCompany\NeonDistrictUnity' -Name 'NeonDistrict.Garage.ActiveVehicle.v1_h456202755' -Value ([Text.Encoding]::UTF8.GetBytes("lamborghini_svj") + [byte]0) -Type Binary }
& (Join-Path $PSScriptRoot 'sampler\out\sampler.exe') $Out $Exe -loading-start-proof $Out -loading-startup-chunk-profile
Get-ChildItem $bak -Force | Where-Object { $_.Name -ne 'prefs.reg' } | Copy-Item -Destination $save -Recurse -Force
cmd /c "reg import `"$bak\prefs.reg`" 2>nul"
Get-Content (Join-Path $Out 'Real-Menu-Start.txt') -ErrorAction SilentlyContinue
