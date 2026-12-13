param([Parameter(Mandatory)][string]$Testordner,[Parameter(Mandatory)][string]$Stand,[Parameter(Mandatory)][string]$Bankmarker)
$ErrorActionPreference='Stop'
$bank=(Get-Item -LiteralPath $Bankmarker).LastWriteTimeUtc
$rows=foreach($version in 'Vorher','Nachher'){
    $folder=Join-Path $Testordner "Leistung-$version-$Stand"
    $metrics=Get-Content -LiteralPath (Join-Path $folder 'Leistungswerte.json') -Raw|ConvertFrom-Json
    $build=Get-Content -LiteralPath (Join-Path $folder 'Build-Quelle.json') -Raw|ConvertFrom-Json
    $power=@(Import-Csv -LiteralPath (Join-Path $folder 'Stromversorgung.csv'))
    $others=@(Get-Content -LiteralPath (Join-Path $folder 'Weitere-Unity-Prozesse.txt')|Where-Object {$_})
    $begin=[DateTimeOffset]::Parse($power[0].utc).UtcDateTime
    if($begin -lt $bank -or $others.Count -or $metrics.focusTransitions -ne 0 -or
       $metrics.intervalsWithFocusAtBothEnds -ne $metrics.completeFrameIntervals){throw "Unvergleichbares Messfenster $version"}
    if($power.Count -ne 2 -or @($power|Where-Object {$_.status -notin @('2','3','6','7','8','9','11')}).Count){throw "Netzstromstatus nicht bestätigt: $version"}
    [ordered]@{
        version=$version;buildGuid=$build.buildGuid;startUTC=$power[0].utc;endeBankIO_UTC=$bank.ToString('o')
        sekundenSeitBank=($begin-$bank).TotalSeconds;weitereUnityProzesse=$others.Count
        fokussierteIntervalle=$metrics.intervalsWithFocusAtBothEnds;gemesseneIntervalle=$metrics.completeFrameIntervals
        fps=$metrics.averageFps;onePercentLowFps=$metrics.onePercentLowFps;medianMs=$metrics.medianMs
        p95Ms=$metrics.p95Ms;p99Ms=$metrics.p99Ms;maximumMs=$metrics.maximumMs;hitches45ms=$metrics.intervalsOver45Ms
        workingSetGiB=$metrics.processPeakWorkingSetGiB;privateGiB=$metrics.processPeakPrivateGiB
        netzstrom=$power[0].status;alterStauortMaxMs=$metrics.oldStallLocationMaximumMs
    }
}
$rows|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $Testordner "AC-Messfenster-$Stand.json") -Encoding utf8
