$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath.TrimEnd('\')
$proof = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Final-Verification.json') -Raw | ConvertFrom-Json
if (-not $proof.passed) { throw 'The installed game must pass before temporary copies are removed.' }
$clone = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Build01\Clone.json') -Raw | ConvertFrom-Json
$package = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Player-Package.json') -Raw | ConvertFrom-Json
$targets = @(
    [pscustomobject]@{ Path = Join-Path $project '_LoadTest'; EvidencePath = $clone.isolatedProject; Files = $clone.fileCount; Bytes = $clone.bytes },
    [pscustomobject]@{ Path = Join-Path $project 'Builds\LoadingOptimizedWindows'; EvidencePath = Split-Path -Parent $package.newPlayer; Files = @($package.files).Count; Bytes = [long](($package.files | Measure-Object -Property bytes -Sum).Sum) }
)
$running = @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe' OR Name='NeonDistrictOpenWorld.exe'")
$rows = @()
foreach ($target in $targets) {
    $resolved = (Resolve-Path -LiteralPath $target.Path).ProviderPath.TrimEnd('\')
    if (-not $resolved.Equals($target.Path, [StringComparison]::OrdinalIgnoreCase) -or
        -not $resolved.Equals($target.EvidencePath, [StringComparison]::OrdinalIgnoreCase) -or
        -not $resolved.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Temporary target escaped the exact evidenced workspace path.' }
    if ((Get-Item -LiteralPath $resolved -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Temporary target is a link.' }
    if (@(Get-ChildItem -LiteralPath $resolved -Recurse -Force -Attributes ReparsePoint).Count) { throw 'Temporary target contains links.' }
    foreach ($process in $running) {
        $line = [string]$process.CommandLine
        if ($line.Replace('/', '\').IndexOf($resolved, [StringComparison]::OrdinalIgnoreCase) -ge 0) { throw 'Temporary copy is still in use.' }
    }
    $files = @(Get-ChildItem -LiteralPath $resolved -Recurse -Force -File)
    $bytes = [long](($files | Measure-Object -Property Length -Sum).Sum)
    if ($files.Count -ne $target.Files -or $bytes -ne $target.Bytes) { throw 'Temporary copy inventory changed; leave it for review.' }
    $rows += [pscustomobject]@{ Path = $resolved; Files = $files.Count; Bytes = $bytes; Removed = $false }
}
# All paths, ownership evidence, independent-file inventories and live users are
# checked before the first deletion. Only these two task-created copies qualify.
foreach ($row in $rows) {
    Remove-Item -LiteralPath $row.Path -Recurse -Force
    if (Test-Path -LiteralPath $row.Path) { throw 'Temporary copy was not removed completely.' }
    $row.Removed = $true
    Write-Output ('Removed temporary copy: ' + $row.Path)
}
$record = [pscustomobject]@{ Utc = [DateTime]::UtcNow.ToString('o'); TemporaryCopies = $rows; OriginalBackupRetained = $true; MainGameRetained = $true }
$record | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'Cleanup.json') -Encoding utf8
