param(
    [Parameter(Mandatory)][string]$ResultsDirectory,
    [Parameter(Mandatory)][ValidateRange(1, 64)][int]$PartitionCount,
    [Parameter(Mandatory)][ValidateRange(1, 64)][int]$WorkersPerPartition,
    [string]$TimingProfile = (Join-Path $PSScriptRoot '../.godot/validation-timings.tsv')
)

$ErrorActionPreference = 'Stop'
$files = @(Get-ChildItem -LiteralPath $ResultsDirectory -File -Filter '*.json')
if ($files.Count -ne $PartitionCount) { throw "Expected $PartitionCount partition reports, found $($files.Count)." }
$partitions = [Collections.Generic.HashSet[int]]::new()
$workers = [Collections.Generic.HashSet[int]]::new()
$names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$timings = [Collections.Generic.Dictionary[string, double]]::new([StringComparer]::Ordinal)
$startupTimings = [Collections.Generic.Dictionary[string, double]]::new([StringComparer]::Ordinal)
$matrixCases = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
$registered = $null
$profileHash = $null
$totalWorkers = $PartitionCount * $WorkersPerPartition
$longest = 0.0
foreach ($file in $files) {
    $report = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    if ($report.SchemaVersion -ne 2 -or $report.PartitionCount -ne $PartitionCount -or
        $report.WorkersPerPartition -ne $WorkersPerPartition -or $report.TotalWorkers -ne $totalWorkers -or
        $report.PartitionIndex -lt 1 -or $report.PartitionIndex -gt $PartitionCount -or
        -not $partitions.Add($report.PartitionIndex)) {
        throw "Invalid or duplicate partition metadata: $($file.Name)"
    }
    if ($report.Registered -lt 1 -or ($null -ne $registered -and $registered -ne $report.Registered)) {
        throw 'Partitions disagree on the registered scenario count.'
    }
    $registered = $report.Registered
    if (-not $report.ProfileHash -or ($null -ne $profileHash -and $profileHash -cne $report.ProfileHash)) {
        throw 'Partitions used different scheduling profiles.'
    }
    $profileHash = $report.ProfileHash
    if (@($report.Workers).Count -ne $WorkersPerPartition) { throw 'Incomplete worker list.' }
    $partitionExecuted = 0
    $partitionNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($worker in $report.Workers) {
        if ($worker.Index -lt 1 -or $worker.Index -gt $totalWorkers -or
            ($worker.Index - 1) % $PartitionCount + 1 -ne $report.PartitionIndex -or
            -not $workers.Add($worker.Index) -or $worker.Skipped -ne 0 -or $worker.Failed -ne 0 -or
            $null -eq $worker.Executed -or $worker.Executed -lt 0 -or
            @($worker.ScenarioNames).Count -ne $worker.Executed) {
            throw 'Invalid worker, incomplete scenario list, skip, or failure.'
        }
        foreach ($name in $worker.ScenarioNames) {
            if ($name -cnotmatch '^Validate[A-Za-z0-9_]+$' -or -not $names.Add($name)) {
                throw "Invalid or duplicate scenario: $name"
            }
            [void]$partitionNames.Add($name)
        }
        $partitionExecuted += $worker.Executed
    }
    if (@($report.Timings).Count -ne $partitionExecuted) { throw 'Incomplete partition timings.' }
    foreach ($timing in $report.Timings) {
        $milliseconds = [double]$timing.Milliseconds
        $startup = if ($timing.PSObject.Properties['StartupMilliseconds']) {
            if ($null -eq $timing.StartupMilliseconds) { throw 'Missing startup timing.' }
            [double]$timing.StartupMilliseconds
        } else { 0.0 }
        if (-not $names.Contains($timing.Name) -or $null -eq $timing.Milliseconds -or
            [double]::IsNaN($milliseconds) -or [double]::IsInfinity($milliseconds) -or $milliseconds -lt 0 -or
            -not [double]::IsFinite($startup) -or $startup -lt 0 -or $startup -gt $milliseconds -or
            $timings.ContainsKey($timing.Name)) { throw "Invalid or duplicate scenario timing: $($timing.Name)" }
        $timings.Add($timing.Name, $milliseconds)
        $startupTimings.Add($timing.Name, $startup)
    }
    # a named matrix range must publish its own independently counted cases.
    foreach ($range in @($report.MatrixCases)) {
        $name = [string]$range.Name
        if (-not $partitionNames.Contains($name) -or $matrixCases.ContainsKey($name) -or
            $range.First -lt 0 -or $range.Count -lt 1 -or $range.Domain -lt 1 -or $range.Cases -lt 1 -or
            $range.First + $range.Count -gt $range.Domain -or
            $name -cne ('{0}Range{1:D2}To{2:D2}' -f $range.Family, [int]$range.First, [int]($range.First + $range.Count - 1))) {
            throw "Invalid, duplicate, or foreign matrix range: $name"
        }
        $matrixCases.Add($name, $range)
    }
    foreach ($name in $partitionNames) {
        if ($name -cmatch '^Validate[A-Za-z0-9_]+Range[0-9]+To[0-9]+$' -and -not $matrixCases.ContainsKey($name)) {
            throw "Missing matrix case report: $name"
        }
    }
    $longest = [math]::Max($longest, $report.ElapsedSeconds)
}
if ($workers.Count -ne $totalWorkers -or $names.Count -ne $registered -or $timings.Count -ne $registered) {
    throw "Incomplete distributed validation: $($names.Count) unique scenarios, $registered registered; $($workers.Count)/$totalWorkers workers."
}
# all partitions must cover each original matrix domain exactly once, not
# merely agree on the total number of registered scenario names.
foreach ($family in ($matrixCases.Values | Group-Object Family | Sort-Object Name)) {
    $ranges = @($family.Group | Sort-Object First)
    $domain = $ranges[0].Domain
    $next = 0
    $cases = 0
    foreach ($range in $ranges) {
        if ($range.Domain -ne $domain -or $range.First -ne $next) {
            throw "Matrix $($family.Name) has a missing or overlapping range at $next."
        }
        $next += $range.Count
        $cases += $range.Cases
    }
    if ($next -ne $domain) { throw "Matrix $($family.Name) covered $next of $domain domain values." }
    Write-Host ("Matrix {0}: {1} cases, {2} ranges, complete domain {3}." -f $family.Name, $cases, $ranges.Count, $domain)
}
$lines = [Collections.Generic.List[string]]::new()
$lines.Add("name`ttotal_ms`tstartup_ms")
foreach ($name in ($timings.Keys | Sort-Object)) {
    $culture = [Globalization.CultureInfo]::InvariantCulture
    $lines.Add($name + "`t" + $timings[$name].ToString('F3', $culture) + "`t" + $startupTimings[$name].ToString('F3', $culture))
}
$TimingProfile = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TimingProfile)
[void][IO.Directory]::CreateDirectory((Split-Path $TimingProfile -Parent))
[IO.File]::WriteAllLines($TimingProfile, $lines, [Text.UTF8Encoding]::new($false))
Write-Host ("Validated all {0} scenarios exactly once: 0 skipped, 0 failed across {1} runners / {2} workers; longest partition {3:N1}s." -f $registered, $PartitionCount, $totalWorkers, $longest)
