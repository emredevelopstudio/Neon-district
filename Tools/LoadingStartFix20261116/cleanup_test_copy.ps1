$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath.TrimEnd('\')
$proof = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Final-Verification.json') -Raw | ConvertFrom-Json
if (-not $proof.passed) { throw 'Installed real-menu regression must pass first.' }
$packagePath = Join-Path $PSScriptRoot 'Package.json'
$package = Get-Content -LiteralPath $packagePath -Raw | ConvertFrom-Json
$expected = Join-Path $project 'Builds\LoadingStartFixWindows'
$target = (Resolve-Path -LiteralPath $expected).ProviderPath.TrimEnd('\')
if (-not $target.Equals($expected, [StringComparison]::OrdinalIgnoreCase) -or
    -not $target.Equals((Split-Path -Parent $package.newPlayer), [StringComparison]::OrdinalIgnoreCase) -or
    -not $target.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Temporary target does not match the exact workspace path and package evidence.' }
if ((Get-Item -LiteralPath $target -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Target is a link.' }
if (@(Get-ChildItem -LiteralPath $target -Recurse -Force -Attributes ReparsePoint).Count) { throw 'Target contains links.' }
foreach ($process in @(Get-CimInstance Win32_Process -Filter "Name='NeonDistrictOpenWorld.exe' OR Name='Unity.exe'")) {
    if (([string]$process.CommandLine).Replace('/', '\').IndexOf($target, [StringComparison]::OrdinalIgnoreCase) -ge 0) { throw 'Test copy is still running.' }
}
$files = @(Get-ChildItem -LiteralPath $target -File -Recurse -Force)
if ($files.Count -ne @($package.files).Count -or [long](($files | Measure-Object -Property Length -Sum).Sum) -ne [long](($package.files | Measure-Object -Property bytes -Sum).Sum)) { throw 'Temporary test inventory changed.' }
Remove-Item -LiteralPath $target -Recurse -Force
if (Test-Path -LiteralPath $target) { throw 'Temporary copy was not completely removed.' }
$package | Add-Member -NotePropertyName temporaryCopyRemovedAfterInstalledPass -NotePropertyValue $true -Force
$package | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $packagePath -Encoding utf8
[pscustomobject]@{ RemovedTemporaryCopy = $target; MainGameRetained = $true; OriginalCodeBackupRetained = $true; Utc = [DateTime]::UtcNow.ToString('o') } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'Cleanup.json') -Encoding utf8
Write-Output 'Temporary test player removed; installed game and original DLL retained.'
