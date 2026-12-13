param([ValidateSet('Online','Single','Boards')][string]$Mode='Online',[string]$Output='',[ValidateRange(1,2)][int[]]$Clients=@(1,2),[string]$LocalProfile='',[switch]$Design)
$ErrorActionPreference='Stop'
$taskRoot=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$taskExe=Join-Path $taskRoot 'Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe'
$taskEvidence=Join-Path $taskRoot 'Projektmaterial/Rundenwertung'
if($Output -eq ''){$Output=$Mode+'-Abnahme'}
$taskAssembly=Join-Path $taskRoot 'Builds/OpenWorldWindows/NeonDistrictOpenWorld_Data/Managed/Assembly-CSharp.dll'
$taskHashBefore=(Get-FileHash -LiteralPath $taskAssembly -Algorithm SHA256).Hash
$taskStarted=[DateTime]::UtcNow.ToString('o')
$env:NEON_FIREBASE_AUTH_EMULATOR='0'
$env:NEON_RANKED_QA_BOARD_ONLY=if($Mode -eq 'Boards' -or $LocalProfile -ne ''){'1'}else{'0'}
$env:NEON_RANKED_QA_LOCAL_PROFILE=$LocalProfile
if($LocalProfile -ne '' -and ($Mode -ne 'Single' -or !(Test-Path -LiteralPath $LocalProfile))){throw 'A valid measured profile requires Single mode'}
$env:NEON_RANKED_QA_SINGLE=if($Mode -eq 'Single'){'1'}else{'0'}
$taskAccounts=if($Mode -eq 'Single'){@([pscustomobject]@{username='Lokales_Testprofil'})}else{@(Get-Content -LiteralPath (Join-Path $taskEvidence 'qa-public-accounts.json') -Raw|ConvertFrom-Json)}
$taskProcesses=@()
for($taskIndex=0;$taskIndex -lt $taskAccounts.Count;$taskIndex++){
    if($Mode -ne 'Single' -and ($taskIndex+1) -notin $Clients){continue}
    $taskAccount=$taskAccounts[$taskIndex]
    if($Mode -ne 'Single'){
        $taskSecret=$taskAccount.passwordProtected|ConvertTo-SecureString
        $taskPointer=[Runtime.InteropServices.Marshal]::SecureStringToBSTR($taskSecret)
        try{$env:NEON_RANKED_QA_PASSWORD=[Runtime.InteropServices.Marshal]::PtrToStringBSTR($taskPointer)}
        finally{[Runtime.InteropServices.Marshal]::ZeroFreeBSTR($taskPointer)}
    }
    $env:NEON_RANKED_QA_USER=$taskAccount.username
    $env:NEON_RANKED_QA_START_DELAY=if($Mode -eq 'Online'){[string]($taskIndex*45)}else{'0'}
    $env:NEON_RANKED_QA_OUTPUT=Join-Path $taskEvidence ($Output+'-'+($taskIndex+1))
    New-Item -ItemType Directory -Path $env:NEON_RANKED_QA_OUTPUT -Force|Out-Null
    $taskLog=Join-Path $env:NEON_RANKED_QA_OUTPUT 'Player.log'
    $taskArgs=@('-neon-ranked-qa','-neon-suzuka-recovery-driver','-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-logFile',('"'+$taskLog+'"'))
    if($Design){$taskArgs+='-neon-ranked-ui-qa';$taskArgs+='-muteaudio'}
    $taskProcess=Start-Process -FilePath $taskExe -ArgumentList $taskArgs -PassThru
    $taskProcesses+=$taskProcess
    Write-Output "$Mode client $($taskIndex+1): PID $($taskProcess.Id)"
    $env:NEON_RANKED_QA_PASSWORD=''
}
foreach($taskProcess in $taskProcesses){$taskProcess.WaitForExit();Write-Output "Client $($taskProcess.Id) exited $($taskProcess.ExitCode)"}
$taskHashAfter=(Get-FileHash -LiteralPath $taskAssembly -Algorithm SHA256).Hash
@{mode=$Mode;startedUtc=$taskStarted;finishedUtc=[DateTime]::UtcNow.ToString('o');sha256Before=$taskHashBefore;sha256After=$taskHashAfter;sameBuild=($taskHashBefore -eq $taskHashAfter)}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $taskEvidence ($Output+'-Buildnachweis.json')) -Encoding utf8
