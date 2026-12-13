param([switch]$Rebased, [switch]$ChunkStartup)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).ProviderPath
$copyName = if ($ChunkStartup) { 'StartupChunksTestWindows' } else { 'StartupFastTestWindows' }
$planned = Join-Path (Join-Path $root 'Builds') $copyName
$target = (Resolve-Path -LiteralPath $planned).ProviderPath
$proof = if ($Rebased) { Join-Path $PSScriptRoot 'Rebased' } else { $PSScriptRoot }
if ($ChunkStartup) { $proof = Join-Path (Split-Path -Parent $PSScriptRoot) 'StartupChunks20261119' }
$installation = Get-Content -LiteralPath (Join-Path $proof 'Installation.json') -Raw | ConvertFrom-Json
if (-not $installation.passed -or $target -ne $planned -or -not $target.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Expected verified installation and exact temporary path.'
}
if ((Get-Item -LiteralPath $target).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Temporary directory is linked.' }
if (@(Get-ChildItem -LiteralPath $target -Recurse -Force -Attributes ReparsePoint).Count) { throw 'Temporary directory contains links.' }
if (Get-Process NeonDistrictOpenWorld -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$target\*" }) { throw 'Temporary game still running.' }
$ledger = Get-Content -LiteralPath (Join-Path $proof 'Package.json') -Raw | ConvertFrom-Json -AsHashtable
$paths = @(Get-ChildItem -LiteralPath $target -Recurse -Force -File)
if ($paths.Count -ne $ledger.Count) { throw 'Unexpected temporary file count.' }
foreach ($path in $paths) {
    $relative = [IO.Path]::GetRelativePath($target, $path.FullName).Replace('\', '/')
    if (-not $ledger.Contains($relative)) { throw "Unexpected temporary file: $relative" }
}
Remove-Item -LiteralPath $target -Recurse -Force
if (Test-Path -LiteralPath $target) { throw 'Temporary copy remained after cleanup.' }
Write-Output 'Removed the temporary player copy. The installed game and rollback files remain.'
