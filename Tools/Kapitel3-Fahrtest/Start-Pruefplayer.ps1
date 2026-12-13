param([Parameter(Mandatory)][string]$Exe,[Parameter(Mandatory)][string]$Argumente)
$ErrorActionPreference='Stop'
$gate=[Threading.Mutex]::new($false,'Local\NeonDistrict-Windows-Pruefplaetze')
try {
    while($true) {
        try {$null=$gate.WaitOne()} catch [Threading.AbandonedMutexException] {}
        try {
            if(@(Get-Process -Name NeonDistrictOpenWorld -ErrorAction SilentlyContinue).Count -lt 2) {
                return Start-Process -FilePath $Exe -ArgumentList $Argumente -WindowStyle Normal -PassThru
            }
        } finally {$gate.ReleaseMutex()}
        Start-Sleep -Seconds 2
    }
} finally {$gate.Dispose()}
