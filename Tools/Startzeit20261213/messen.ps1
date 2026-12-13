param([string]$Out, [string]$Exe = 'C:\Users\Emre\Desktop\auto game\Unity-Umstieg\NeonDistrictUnity\Builds\OpenWorldWindows\NeonDistrictOpenWorld.exe')
$ErrorActionPreference = 'Stop'
$save = Join-Path $env:USERPROFILE 'AppData\LocalLow\DefaultCompany\NeonDistrictUnity'
$bak = Join-Path (Split-Path $Out) 'save-backup'
New-Item -ItemType Directory -Force $Out | Out-Null
if (-not (Test-Path $bak)) {
  New-Item -ItemType Directory -Force $bak | Out-Null
  Get-ChildItem $save -Force | Where-Object { $_.Name -notmatch '^Player(-prev)?\.log$' -and $_.Name -ne 'Unity' } | Copy-Item -Destination $bak -Recurse -Force
  reg export 'HKCU\Software\DefaultCompany\NeonDistrictUnity' (Join-Path $bak 'prefs.reg') /y | Out-Null
}
$log = Join-Path $Out 'Player.log'
$sw = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath $Exe -ArgumentList @('-loading-start-proof', $Out, '-loading-startup-chunk-profile', '-logFile', $log) -PassThru
$stamped = New-Object System.Collections.Generic.List[string]
$pos = 0
while (-not $p.HasExited -and $sw.Elapsed.TotalSeconds -lt 400) {
  Start-Sleep -Milliseconds 100
  if (Test-Path $log) {
    try {
      $fs = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite')
      $fs.Seek($pos, 'Begin') | Out-Null
      $sr = New-Object IO.StreamReader($fs)
      $txt = $sr.ReadToEnd(); $pos = $fs.Position; $sr.Close()
      $t = '{0,7:F2}' -f $sw.Elapsed.TotalSeconds
      foreach ($l in ($txt -split "`n")) { if ($l.Trim()) { $stamped.Add("$t $l") } }
    } catch {}
  }
}
if (-not $p.HasExited) { $p.Kill(); 'TIMEOUT' }
$sw.Stop()
$stamped | Set-Content (Join-Path $Out 'zeitlinie.txt') -Encoding UTF8
Get-ChildItem $bak -Force | Where-Object { $_.Name -ne 'prefs.reg' } | Copy-Item -Destination $save -Recurse -Force
cmd /c "reg import `"$(Join-Path $bak prefs.reg)`" 2>nul"
"wallSeconds=$([math]::Round($sw.Elapsed.TotalSeconds,2)) exit=$($p.ExitCode)"
Get-Content (Join-Path $Out 'Real-Menu-Start.txt') -ErrorAction SilentlyContinue
