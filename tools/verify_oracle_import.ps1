param(
    [string]$Disassembly = (Join-Path $PSScriptRoot '..\external\oracles-disasm'),
    [string]$Rom,
    [ValidateRange(1, 2)][int]$Workers = 2,
    [ValidateRange(0, 86400)][int]$TimeoutSeconds = 600,
    [switch]$RequireParallel
)

$ErrorActionPreference = 'Stop'
if ($RequireParallel -and [Environment]::Version.Major -lt 10) {
    throw "Parallel verification requires PowerShell running on .NET 10 or later. This shell runs on .NET $([Environment]::Version)."
}
$project = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'Resolve-OracleRom.ps1')
$Rom = Resolve-OracleRom -Rom $Rom
$testsProject = Join-Path $PSScriptRoot `
    'OracleImporter.Tests\OracleImporter.Tests.csproj'
$importScript = Join-Path $PSScriptRoot 'import_oracles.ps1'
$workerScript = Join-Path $PSScriptRoot 'Invoke-ImportWorkers.ps1'
$assetRoot = Join-Path $project 'assets\oracle'
$ownershipAudit = Join-Path $PSScriptRoot 'verify_source_ownership.ps1'
$temporary = Join-Path ([IO.Path]::GetTempPath()) `
    "ooa-import-parity-$([Guid]::NewGuid().ToString('N'))"
[void][IO.Directory]::CreateDirectory($temporary)
$timer = [Diagnostics.Stopwatch]::StartNew()
$succeeded = $false

try {
    & $ownershipAudit -Project $project
    & (Join-Path $PSScriptRoot 'OracleImporter.Tests\Test-SourceOwnership.ps1')

    # the test project builds its importer reference once, before any workers.
    & dotnet build $testsProject -t:Rebuild -p:Optimize=true --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "OracleImporter test build exited with code $LASTEXITCODE."
    }
    & dotnet run --project $testsProject --configuration Debug --no-build
    if ($LASTEXITCODE -ne 0) {
        throw "OracleImporter unit tests exited with code $LASTEXITCODE."
    }
    & (Join-Path $PSScriptRoot 'OracleImporter.Tests\Test-ImportWorkers.ps1')
    & (Join-Path $PSScriptRoot 'OracleImporter.Tests\Test-ImportStages.ps1')
    & (Join-Path $PSScriptRoot 'OracleImporter.Tests\Test-ImportSourceCache.ps1')
    & (Join-Path $PSScriptRoot 'OracleImporter.Tests\Test-GeneratedTables.ps1')
    & (Join-Path $PSScriptRoot 'OracleImporter.Tests\Test-CompiledRomSymbols.ps1')
    & (Join-Path $PSScriptRoot 'OracleImporter.Tests\Test-AnimationLoops.ps1')
    & (Join-Path $PSScriptRoot 'OracleImporter.Tests\Test-CompanionAnimations.ps1')
    & (Join-Path $PSScriptRoot 'OracleImporter.Tests\Test-CutsceneNormalization.ps1')
    & (Join-Path $PSScriptRoot 'OracleImporter.Tests\Test-DialogueReferences.ps1')
    & (Join-Path $PSScriptRoot 'OracleImporter.Tests\Test-OracleRom.ps1')

    $Disassembly = (Resolve-Path -LiteralPath $Disassembly).Path
    $Rom = (Resolve-Path -LiteralPath $Rom).Path
    $importerHostPath = Join-Path $PSScriptRoot `
        'OracleImporter\bin\Debug\net10.0\Oracles.Importer.dll'
    $firstManifest = Join-Path $temporary 'first.tsv'
    $secondManifest = Join-Path $temporary 'second.tsv'
    $workerParameters = @{
        ImportScript = $importScript
        Disassembly = $Disassembly
        Rom = $Rom
        TimeoutSeconds = $TimeoutSeconds
        RequireParallel = $RequireParallel
    }
    Write-Host "Running import verification with $Workers worker(s). Logs: $temporary"
    $secondRoot = Join-Path $temporary 'assets'
    if ($Workers -eq 2) {
        & $workerScript @workerParameters -SerialReference -OutputDirectories @($assetRoot, $secondRoot) `
            -LogDirectory (Join-Path $temporary 'parallel')
    }
    else {
        & $workerScript @workerParameters -OutputDirectories @($assetRoot) `
            -LogDirectory (Join-Path $temporary 'first')
    }

    # several stages publish this sheet. A deterministic overwrite can still
    # replace the Seasons Ore Chunk with the left half of an Ages rupee.
    foreach ($game in @('ages', 'seasons')) {
        $sourceSheet = Join-Path $Disassembly "gfx_compressible/$game/spr_common_items.png"
        $importedSheet = Join-Path $assetRoot "$game/gfx/spr_common_items.png"
        if ((Get-FileHash -LiteralPath $sourceSheet).Hash -ne (Get-FileHash -LiteralPath $importedSheet).Hash) {
            throw "$game/gfx/spr_common_items.png differs from its game's source sheet."
        }
    }

    & dotnet $importerHostPath manifest $assetRoot $firstManifest
    if ($LASTEXITCODE -ne 0) {
        throw "First generated-asset manifest exited with code $LASTEXITCODE."
    }

    if ($Workers -eq 1) {
        & $workerScript @workerParameters -SerialReference -OutputDirectories @($secondRoot) `
            -LogDirectory (Join-Path $temporary 'second')
    }
    & dotnet $importerHostPath manifest $secondRoot $secondManifest
    if ($LASTEXITCODE -ne 0) {
        throw "Second generated-asset manifest exited with code $LASTEXITCODE."
    }

    $firstHash = (Get-FileHash -LiteralPath $firstManifest -Algorithm SHA256).Hash
    $secondHash = (Get-FileHash -LiteralPath $secondManifest -Algorithm SHA256).Hash
    if ($firstHash -ne $secondHash) {
        $difference = Compare-Object `
            ([IO.File]::ReadAllLines($firstManifest)) `
            ([IO.File]::ReadAllLines($secondManifest))
        throw "Two imports produced different assets:`n$($difference | Out-String)"
    }

    $seasons = Resolve-OracleRom -Game seasons -RequireSymbols
    $agesSymbols = [IO.Path]::ChangeExtension((Resolve-OracleRom -Game ages -RequireSymbols), '.sym')
    $seasonsSymbols = [IO.Path]::ChangeExtension($seasons, '.sym')
    & dotnet $importerHostPath offline $secondRoot $Rom $seasons (Join-Path $temporary 'second.contract') `
        $Disassembly $agesSymbols $seasonsSymbols
    if ($LASTEXITCODE -ne 0) { throw 'Second offline compilation failed.' }
    $first = Join-Path $project 'assets/offline.contract'
    $second = Join-Path $temporary 'second.contract'
    if ((Get-FileHash -LiteralPath $first).Hash -ne (Get-FileHash -LiteralPath $second).Hash) {
        throw 'Offline contract differs between the two runs.'
    }

    # exercise refusal on a new format in the disposable reference tree.
    $unsupported = Join-Path $secondRoot 'common/unsupported-test.bin'
    [IO.File]::WriteAllBytes($unsupported, [byte[]]@(1))
    $strict = Join-Path $temporary 'release.contract'
    $report = & dotnet $importerHostPath offline $secondRoot $Rom $seasons $strict `
        $Disassembly $agesSymbols $seasonsSymbols 2>&1 | Out-String
    if ($LASTEXITCODE -ne 1 -or $report -notmatch 'no native ROM reader for common/unsupported-test.bin' -or
        [IO.File]::Exists($strict) -or [IO.File]::Exists([IO.Path]::ChangeExtension($strict, '.recipe'))) {
        throw "An unsupported file must block publication without emitting files. $report"
    }
    Write-Host 'Verified release refusal for incomplete native extraction.'
    $global:LASTEXITCODE = 0

    $assetCount = @([IO.File]::ReadAllLines($firstManifest) |
        Where-Object { -not $_.StartsWith('#') -and $_ -ne '' }).Count
    Write-Host (
        "Deterministic import verified for $assetCount generated assets " +
        "(manifest SHA-256 $($firstHash.ToLowerInvariant())) " +
        "in $($timer.Elapsed.TotalSeconds.ToString('F2'))s with $Workers worker(s).")
    $succeeded = $true
}
finally {
    $resolvedTemporary = [IO.Path]::GetFullPath($temporary)
    $resolvedTempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/') +
        [IO.Path]::DirectorySeparatorChar
    if (-not $resolvedTemporary.StartsWith(
            $resolvedTempRoot,
            [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to remove non-temporary parity path: $resolvedTemporary"
    }
    if ($succeeded -and [IO.Directory]::Exists($resolvedTemporary)) {
        [IO.Directory]::Delete($resolvedTemporary, $true)
    }
    elseif (-not $succeeded) {
        Write-Host "Import verification failed; diagnostics retained at $resolvedTemporary"
    }
}
