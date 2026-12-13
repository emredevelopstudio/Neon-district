param(
    [string]$Build='OpenWorldWindows',
    [Parameter(Mandatory=$true)][string]$Modus,
    [Parameter(Mandatory=$true)][string]$Label,
    [switch]$Alt,
    [int]$Versuche=3
)
# Wiederholt eine Messung, wenn waehrend des Laufs fremde Unity-Prozesse liefen
# (andere Sitzungen bauen im selben Projekt). Nur ein sauberer Lauf zaehlt.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
for($i=1;$i -le $Versuche;$i++){
    "=== $Label $Modus Versuch $i"
    & (Join-Path $PSScriptRoot 'Messen.ps1') -Build $Build -Modus $Modus -Label $Label -Alt:$Alt
    $cond=Join-Path $root ('Projektmaterial\GrafikPerformance-20261110\'+$Label+'-'+$Modus+'\Messbedingungen.txt')
    if((Test-Path $cond) -and -not (Select-String -Path $cond -Pattern 'VERFAELSCHT' -Quiet)){ "sauber"; return }
    "verfaelscht - wiederhole"
}
"WARNUNG: kein sauberer Lauf nach $Versuche Versuchen"
