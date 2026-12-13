param([string]$Name,[string]$Extra='',[int]$Sekunden=540)
$N='C:\Users\Student\AppData\Local\Temp\claude\85905d4f1564988a\d35532f4-ec0f-48a6-a6ab-90cc7eee1606\scratchpad'
$bis=(Get-Date).AddMinutes(25); $ruhig=0
while($ruhig -lt 3 -and (Get-Date) -lt $bis){ $g=@(Get-Process NeonDistrictOpenWorld -ErrorAction SilentlyContinue).Count; $frei=(Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory/1MB; if($g -eq 0 -and $frei -gt 5.5){$ruhig++}else{$ruhig=0}; Start-Sleep -Seconds 4 }
if($ruhig -lt 3){ "kein Platz: Spiele=$g frei=$frei GB"; exit 3 }
Add-Type @"
using System;using System.Runtime.InteropServices;
public static class W4{[DllImport("kernel32.dll")]public static extern uint SetThreadExecutionState(uint f);[DllImport("user32.dll")]public static extern void mouse_event(uint f,int x,int y,int d,IntPtr e);}
"@
[W4]::SetThreadExecutionState(2147483651) | Out-Null
[W4]::mouse_event(1,3,0,0,[IntPtr]::Zero); Start-Sleep -Seconds 3; [W4]::mouse_event(1,-3,0,0,[IntPtr]::Zero)
$out="$N\$Name"; if(Test-Path $out){ Remove-Item -Recurse -Force $out -Confirm:$false }; New-Item -ItemType Directory $out | Out-Null
$a=@('-neon-skip-menu','-neon-mute-audio','-neon-plan-map-shots',('"'+$out+'"'),'-screen-fullscreen','0','-screen-width','1920','-screen-height','1080','-logFile',('"'+$out+'\Player.log"')); if($Extra){ $a+=$Extra }
$p=Start-Process -FilePath "$N\Test\NeonDistrictOpenWorld.exe" -WorkingDirectory "$N\Test" -ArgumentList $a -PassThru
$ende=(Get-Date).AddSeconds($Sekunden); while(-not $p.HasExited -and (Get-Date) -lt $ende){ [W4]::mouse_event(1,1,0,0,[IntPtr]::Zero); Start-Sleep -Seconds 4; [W4]::mouse_event(1,-1,0,0,[IntPtr]::Zero) }
if(-not $p.HasExited){ $p.Kill(); 'abgebrochen' } else { "exit $($p.ExitCode)" }
[W4]::SetThreadExecutionState(2147483648) | Out-Null
foreach($f in 'Reisen.txt','Plan-Map-QA.txt'){ Get-Content "$out\$f" -ErrorAction SilentlyContinue -Encoding UTF8 | Where-Object { $_ -match '^REISE|^FAIL|^ROUTE|GPS route|Fast travel|highlight' } }
Select-String -Path "$out\Player.log" -Pattern 'REISEDIAG|FAST TRAVEL' | ForEach-Object { $_.Line }
