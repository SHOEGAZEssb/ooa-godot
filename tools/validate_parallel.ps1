param(
    [ValidateRange(1, 64)]
    [int]$Workers = 8,
    [string]$Godot = $(if ($env:OS -eq 'Windows_NT') { 'Godot_v4.8-stable_mono_win64_console.exe' }
        else { 'Godot_v4.8-stable_mono_linux.x86_64' }),
    [ValidateNotNullOrEmpty()]
    [ValidatePattern('^Validate[A-Za-z0-9_]+$')]
    [string[]]$ValidateOnly,
    [switch]$ListValidations,
    [string]$Rom,
    [string]$SeasonsRom,
    [switch]$SkipRomValidation,
    [switch]$ContinueOnFailure,
    [switch]$FailOnEngineDiagnostics,
    [switch]$RetrySilentGodotStartup,
    [switch]$ProfileMemory,
    [switch]$DisableScriptRetention,
    [string]$TimingProfile,
    [ValidateRange(1, 64)]
    [int]$PartitionIndex = 1,
    [ValidateRange(1, 64)]
    [int]$PartitionCount = 1,
    [string]$ResultPath,
    [ValidateRange(0, 86400)]
    [int]$TimeoutSeconds = 600
)

$ErrorActionPreference = 'Stop'
$isWindowsRunner = $env:OS -eq 'Windows_NT'
if ($PartitionIndex -gt $PartitionCount) { throw 'PartitionIndex exceeds PartitionCount.' }
if ($ListValidations -and $ValidateOnly) { throw '-ListValidations cannot be combined with -ValidateOnly.' }
if (($ListValidations -or $ValidateOnly) -and $ResultPath) {
    throw 'Focused runs and listings cannot write full-suite result reports.'
}
if ($PartitionCount -gt 1 -and ($ValidateOnly -or $ListValidations -or $SkipRomValidation -or -not $ResultPath)) {
    throw 'Distributed validation requires -ResultPath and cannot use -ValidateOnly, -ListValidations or -SkipRomValidation.'
}
$totalWorkers = $Workers * $PartitionCount
if ($ValidateOnly -or $ListValidations) {
    if ($PSBoundParameters.ContainsKey('Workers') -and $Workers -ne 1) {
        throw 'Focused runs and listings cannot be combined with multiple workers.'
    }
    $Workers = 1
    $totalWorkers = 1
}
# resolve before deleting results, loading interop, or building the reference ROM.
# Literal file handling preserves explicit paths containing wildcard characters.
if ($Godot -and (Test-Path -LiteralPath $Godot -PathType Leaf -ErrorAction SilentlyContinue)) {
    $Godot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Godot)
} else {
    $godotCommand = if (-not [string]::IsNullOrWhiteSpace($Godot)) {
        Get-Command -Name $Godot -CommandType Application -ErrorAction SilentlyContinue |
            Select-Object -First 1
    }
    if (-not $godotCommand) {
        throw "Godot executable '$Godot' was not found. Add the Godot 4.8 .NET executable's directory to PATH or pass -Godot with its executable path."
    }
    $Godot = $godotCommand.Source
}
if ($ResultPath) {
    $ResultPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ResultPath)
    if ([IO.File]::Exists($ResultPath)) { [IO.File]::Delete($ResultPath) }
}
# Windows children inherit the parent's process error mode. Keep native crashes
# noninteractive without changing machine-wide WER settings or hiding failures.
# https://learn.microsoft.com/windows/win32/api/errhandlingapi/nf-errhandlingapi-seterrormode
if ($isWindowsRunner -and -not ('OracleValidation.ErrorMode' -as [type])) {
    Add-Type -TypeDefinition @'
using System.Runtime.InteropServices;
namespace OracleValidation {
    public static class ErrorMode {
        [DllImport("kernel32.dll")] public static extern uint GetErrorMode();
        [DllImport("kernel32.dll")] public static extern uint SetErrorMode(uint mode);
    }
}
'@
}
if ($isWindowsRunner) {
    if (-not ('OracleValidation.ValidationProcessJob' -as [type])) {
        Add-Type -Path (Join-Path $PSScriptRoot 'ValidationProcessJob.cs')
    }
} elseif (-not ('OracleValidation.UnixValidationProcessJob' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'UnixValidationProcessJob.cs')
}
$projectRoot = Split-Path $PSScriptRoot -Parent
$validationArguments = @()
if (-not $Rom -and -not $SkipRomValidation -and -not $ListValidations) {
    . (Join-Path $PSScriptRoot 'Resolve-OracleRom.ps1')
    $Rom = Resolve-OracleRom
}
if ($Rom) {
    $romPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Rom)
    $validationArguments += '--validation-rom=' + $romPath
}
if (-not $SeasonsRom -and -not $SkipRomValidation -and -not $ListValidations) {
    . (Join-Path $PSScriptRoot 'Resolve-OracleRom.ps1')
    $SeasonsRom = Resolve-OracleRom -Game seasons
}
if ($SeasonsRom) {
    $seasonsPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SeasonsRom)
    $validationArguments += '--validation-seasons-rom=' + $seasonsPath
}
if ($SkipRomValidation) {
    $validationArguments += '--skip-rom-validation'
}
if ($ContinueOnFailure) {
    $validationArguments += '--validate-continue-on-failure'
}
if ($ProfileMemory) {
    $validationArguments += '--validate-memory-profile'
}
if ($DisableScriptRetention) {
    $validationArguments += '--validate-no-script-retention'
}
$logRoot = Join-Path ([IO.Path]::GetTempPath()) ('ooa-validation-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($logRoot)
$defaultTimingProfile = Join-Path $projectRoot '.godot/validation-timings.tsv'
$profileHash = 'round-robin'
$comparisonTimings = [Collections.Generic.Dictionary[string, double]]::new([StringComparer]::Ordinal)
if (-not $ValidateOnly -and -not $ListValidations) {
    $profile = if ($TimingProfile) {
        $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TimingProfile)
    } else { $defaultTimingProfile }
    if ($TimingProfile -and -not [IO.File]::Exists($profile)) {
        throw "Timing profile does not exist: $profile"
    }
    if ([IO.File]::Exists($profile)) {
        # all workers consume one immutable snapshot, including when a later
        # run refreshes the default profile from its completion timings.
        $snapshot = Join-Path $logRoot 'timing-profile.tsv'
        [IO.File]::Copy($profile, $snapshot)
        foreach ($row in (Import-Csv -LiteralPath $snapshot -Delimiter "`t")) {
            $comparisonTimings[$row.name] = [double]::Parse($row.total_ms, [Globalization.CultureInfo]::InvariantCulture)
        }
        $profileHash = (Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash
        $validationArguments += '--validate-timing-profile=' + $snapshot
        Write-Host "Balancing workers from timing profile: $profile"
    }
}
$processes = [Collections.Generic.List[object]]::new()
$timer = [Diagnostics.Stopwatch]::StartNew()
Write-Host "Running $Workers validation workers. Logs: $logRoot"
if ($PartitionCount -gt 1) { Write-Host "Partition $PartitionIndex/$PartitionCount of $totalWorkers global workers." }
Write-Host "No launcher CPU or memory limits; workers inherit process priority."
Write-Host "Validation script retention: $(-not $DisableScriptRetention)."

$previousErrorMode = if ($isWindowsRunner) { [OracleValidation.ErrorMode]::GetErrorMode() }
$job = $null
try {
    if ($isWindowsRunner) {
        $job = [OracleValidation.ValidationProcessJob]::new()
        # SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX. Preserve existing flags.
        [void][OracleValidation.ErrorMode]::SetErrorMode($previousErrorMode -bor 0x0003)
    } else {
        $job = [OracleValidation.UnixValidationProcessJob]::new()
    }
    for ($index = 1; $index -le $Workers; $index++) {
        # spread the longest first-assigned shards across distinct runners.
        $globalIndex = ($index - 1) * $PartitionCount + $PartitionIndex
        $stdout = Join-Path $logRoot "$globalIndex.stdout.log"
        $stderr = Join-Path $logRoot "$globalIndex.stderr.log"
        $engineLog = Join-Path $logRoot "$globalIndex.godot.log"
        $selection = if ($ListValidations) { '--validate-list' }
            elseif ($ValidateOnly) { '--validate-only=' + ($ValidateOnly -join ',') }
            else { "--validate-shard=$globalIndex/$totalWorkers" }
        # deferred draw scenarios await host frames. The runner quits when all
        # assigned scenarios finish; a positive TimeoutSeconds bounds an incomplete run.
        [string[]]$nativeArguments = @('--headless', '--path', $projectRoot,
                '--log-file', $engineLog, '--', '--validate', $selection) + $validationArguments
        $arguments = if ($isWindowsRunner) {
            ($nativeArguments | ForEach-Object { '"' + $_ + '"' }) -join ' '
        } else { ,$nativeArguments }
        $process = $job.Start($Godot, $arguments, $projectRoot, $stdout, $stderr)
        $processes.Add([pscustomobject]@{
            Process = $process; Index = $globalIndex; Out = $stdout; Err = $stderr; EngineLog = $engineLog
            Arguments = $arguments; CanRetryStartup = ($isWindowsRunner -and $RetrySilentGodotStartup.IsPresent)
        })
    }

    # Windows delay-load failure before Godot creates a log. Never replay a worker
    # that started emitting output, reached the engine log, or already retried.
    $delayLoadProcedureNotFound = 0xc06d007f
    while ($true) {
        $running = $false
        foreach ($worker in $processes) {
            if (-not $worker.Process.HasExited) { $running = $true; continue }
            if (-not $worker.CanRetryStartup) { continue }
            $worker.CanRetryStartup = $false
            if ($worker.Process.ExitCode -ne $delayLoadProcedureNotFound -or
                [IO.File]::Exists($worker.EngineLog) -or
                [IO.FileInfo]::new($worker.Out).Length -ne 0 -or
                [IO.FileInfo]::new($worker.Err).Length -ne 0) { continue }
            $reason = "Worker $($worker.Index) exited 0xc06d007f before Godot produced any logs. Retrying startup once."
            Write-Warning $reason
            [IO.File]::WriteAllText((Join-Path $logRoot "$($worker.Index).startup.log"), $reason)
            $previous = $worker.Process
            $worker.Process = $job.Start($Godot, $worker.Arguments, $projectRoot, $worker.Out, $worker.Err)
            $previous.Dispose()
            $running = $true
        }
        if (-not $running) { break }
        if ($TimeoutSeconds -gt 0 -and $timer.Elapsed.TotalSeconds -gt $TimeoutSeconds) {
            throw "Validation exceeded $TimeoutSeconds seconds. Logs: $logRoot"
        }
        Start-Sleep -Milliseconds 200
    }

    $failed = $false
    $executed = 0
    $skipped = 0
    $failedScenarios = 0
    $aborted = [Collections.Generic.List[string]]::new()
    $registered = $null
    $workerResults = [Collections.Generic.List[object]]::new()
    $timings = [Collections.Generic.Dictionary[string, double]]::new([StringComparer]::Ordinal)
    $startupTimings = [Collections.Generic.Dictionary[string, double]]::new([StringComparer]::Ordinal)
    $matrixCases = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
    foreach ($worker in $processes) {
        $worker.Process.WaitForExit()
        if ($FailOnEngineDiagnostics) {
            $logs = @($worker.Out, $worker.Err, $worker.EngineLog) |
                Where-Object { [IO.File]::Exists($_) }
            $engineDiagnostics = Select-String -LiteralPath $logs -Pattern '^\s*(ERROR|WARNING):'
            if ($engineDiagnostics) {
                $failed = $true
                Write-Host "Worker $($worker.Index): Godot emitted engine errors or warnings."
                $engineDiagnostics | ForEach-Object { Write-Host "$($_.Path):$($_.LineNumber): $($_.Line)" }
            }
        }
        $output = [string](Get-Content -LiteralPath $worker.Out -Raw)
        if ($ListValidations) {
            if ($failed -or $worker.Process.ExitCode -ne 0 -or
                $output -notmatch '(?m)^VALIDATION_LIST_COMPLETE count=(\d+)\r?$') {
                Write-Host $output
                Get-Content -LiteralPath $worker.Err | Write-Host
                throw "Validation listing failed. Logs: $logRoot"
            }
            $expectedNames = [int]$Matches[1]
            $names = @([regex]::Matches($output, '(?m)^VALIDATION_SCENARIO (Validate[A-Za-z0-9_]+)\r?$') |
                ForEach-Object { $_.Groups[1].Value })
            if ($expectedNames -lt 1 -or $names.Count -ne $expectedNames -or
                [Collections.Generic.HashSet[string]]::new([string[]]$names, [StringComparer]::Ordinal).Count -ne $expectedNames) {
                throw "Validation listing is incomplete or contains duplicate names. Logs: $logRoot"
            }
            $names
            return
        }
        $pattern = "(?m)^VALIDATION_COMPLETE shard=$($worker.Index)/$totalWorkers executed=(\d+) skipped=(\d+) registered=(\d+)(?: failed=(\d+))?\r?$"
        if ($output -notmatch $pattern) {
            $failed = $true
            # A fail-fast exception or process crash can prevent VALIDATION_COMPLETE.
            # Continued failures have timings too, so count each named outcome only once.
            $passedNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
            $failedNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
            $running = $null
            foreach ($line in ($output -split '\r?\n')) {
                if ($line -match '^VALIDATION_SCHEDULING mode=\S+ registered=(\d+)$' -and $null -eq $registered) {
                    $registered = [int]$Matches[1]
                }
                if ($line -match '^VALIDATION_STARTED name=(\S+)$') { $running = $Matches[1] }
                if ($line -match '^VALIDATION_SKIPPED name=\S+ reason=') { $skipped++ }
                if ($line -match '^VALIDATION_FAILED name=(\S+)$') {
                    [void]$failedNames.Add($Matches[1])
                    $running = $null
                }
                if ($line -match '^VALIDATION_TIMING name=(\S+) setup_ms=\S+ total_ms=\S+$') {
                    [void]$passedNames.Add($Matches[1])
                    $running = $null
                }
            }
            $passedNames.ExceptWith($failedNames)
            $executed += $passedNames.Count
            $failedScenarios += $failedNames.Count
            $reason = "worker $($worker.Index) aborted (exit $($worker.Process.ExitCode))"
            if ($failedNames.Count) { $reason += " failed $($failedNames -join ', ')" }
            if ($running) { $reason += " during $running" }
            $aborted.Add($reason)
            Write-Host $reason
            Write-Host $output
            Get-Content -LiteralPath $worker.Err | Write-Host
            continue
        }
        $workerExecuted = [int]$Matches[1]
        $workerSkipped = [int]$Matches[2]
        $total = [int]$Matches[3]
        $workerFailed = if ($Matches[4]) { [int]$Matches[4] } else { 0 }
        $failedScenarios += $workerFailed
        $executed += $workerExecuted
        $skipped += $workerSkipped
        if ($worker.Process.ExitCode -ne 0 -or $workerFailed -gt 0) {
            $failed = $true
            Write-Host "Worker $($worker.Index): $workerFailed failed scenarios (exit $($worker.Process.ExitCode))."
            Get-Content -LiteralPath $worker.Err | Write-Host
        }
        if ($workerSkipped -gt 0 -and -not $SkipRomValidation) {
            $failed = $true
            Write-Host "Worker $($worker.Index) skipped scenarios without -SkipRomValidation."
        }
        if ($null -ne $registered -and $registered -ne $total) {
            throw 'Workers disagree on the registered validation count.'
        }
        $registered = $total
        $workerNames = [Collections.Generic.List[string]]::new()
        foreach ($line in ($output -split '\r?\n')) {
            if ($line.StartsWith('VALIDATION_SKIPPED ')) { Write-Host $line }
            if ($line -match '^VALIDATION_CASES name=(\S+) family=(\S+) first=(\d+) count=(\d+) domain=(\d+) cases=(\d+)$') {
                $entry = [pscustomobject]@{
                    Name = $Matches[1]; Family = $Matches[2]; First = [int]$Matches[3]
                    Count = [int]$Matches[4]; Domain = [int]$Matches[5]; Cases = [int]$Matches[6]
                }
                if ($matrixCases.ContainsKey($entry.Name)) { throw "Duplicate matrix range: $line" }
                $matrixCases.Add($entry.Name, $entry)
            }
            if ($line -match '^VALIDATION_TIMING name=(\S+) setup_ms=(\S+) total_ms=(\S+)(?: startup_ms=(\S+))?$') {
                $name = $Matches[1]
                $culture = [Globalization.CultureInfo]::InvariantCulture
                $setup = [double]::Parse($Matches[2], $culture)
                $milliseconds = [double]::Parse($Matches[3], $culture)
                $startup = if ($Matches.ContainsKey(4)) { [double]::Parse($Matches[4], $culture) } else { 0.0 }
                if (-not [double]::IsFinite($milliseconds) -or $milliseconds -lt 0 -or
                    -not [double]::IsFinite($setup) -or $setup -lt 0 -or $setup -gt $milliseconds -or
                    -not [double]::IsFinite($startup) -or $startup -lt 0 -or $startup -gt $setup -or
                    $timings.ContainsKey($name)) {
                    throw "Invalid or duplicate validation timing: $line"
                }
                $timings.Add($name, $milliseconds)
                $startupTimings.Add($name, $startup)
                $workerNames.Add($name)
            }
        }
        $workerResults.Add([pscustomobject]@{
            Index = $worker.Index; Executed = $workerExecuted; Skipped = $workerSkipped
            Failed = $workerFailed; ScenarioNames = @($workerNames.ToArray())
        })
        Write-Host "Worker $($worker.Index): $workerExecuted scenarios passed, $workerSkipped skipped."
    }
    $expected = if ($ValidateOnly) {
        [Collections.Generic.HashSet[string]]::new($ValidateOnly, [StringComparer]::Ordinal).Count
    } elseif ($PartitionCount -gt 1) { $timings.Count } else { $registered }
    if ($aborted.Count -eq 0 -and $PartitionCount -eq 1 -and -not $ValidateOnly -and -not $SkipRomValidation -and -not $TimingProfile -and -not $DisableScriptRetention -and
        $executed + $failedScenarios -eq $registered -and $timings.Count -eq $registered) {
        $lines = [Collections.Generic.List[string]]::new()
        $lines.Add("name`ttotal_ms`tstartup_ms")
        foreach ($name in ($timings.Keys | Sort-Object)) {
            $culture = [Globalization.CultureInfo]::InvariantCulture
            $lines.Add($name + "`t" + $timings[$name].ToString('F3', $culture) + "`t" + $startupTimings[$name].ToString('F3', $culture))
        }
        [void][IO.Directory]::CreateDirectory((Split-Path $defaultTimingProfile -Parent))
        [IO.File]::WriteAllLines($defaultTimingProfile, $lines, [Text.UTF8Encoding]::new($false))
    }
    if ($failed -or $executed + $skipped + $failedScenarios -ne $expected) {
        if ($null -eq $registered) { $registered = 'unknown' }
        Write-Host ("Validation elapsed: {0:N1}s with {1} workers; {2} passed, {3} skipped, {4} failed, {5} registered." -f $timer.Elapsed.TotalSeconds, $Workers, $executed, $skipped, $failedScenarios, $registered)
        $details = if ($aborted.Count) { " $($aborted -join '. ')." } else { '' }
        throw "Parallel validation incomplete: $executed passed, $skipped skipped, $failedScenarios failed, $registered registered.$details Logs: $logRoot"
    }
    foreach ($family in ($matrixCases.Values | Group-Object Family | Sort-Object Name)) {
        $ranges = @($family.Group | Sort-Object First)
        $domain = $ranges[0].Domain
        $next = 0
        $cases = 0
        $milliseconds = 0.0
        foreach ($range in $ranges) {
            if (-not $timings.ContainsKey($range.Name) -or $range.Count -lt 1 -or $range.Cases -lt 1 -or
                $range.First + $range.Count -gt $range.Domain -or $range.Domain -ne $domain) {
                throw "Invalid or untimed matrix range: $($range.Name)"
            }
            if (-not $ValidateOnly -and $PartitionCount -eq 1 -and $range.First -ne $next) {
                throw "Matrix $($family.Name) has a missing or overlapping range at $next."
            }
            $next = $range.First + $range.Count
            $cases += $range.Cases
            $milliseconds += $timings[$range.Name]
        }
        if (-not $ValidateOnly -and $PartitionCount -eq 1 -and $next -ne $domain) {
            throw "Matrix $($family.Name) covered $next of $domain domain values."
        }
        $scope = if ($PartitionCount -gt 1 -or ($ValidateOnly -and ($ranges.Count -ne 1 -or $ranges[0].Count -ne $domain))) { 'selected ranges' } else { 'complete' }
        Write-Host ("Matrix {0}: {1} cases, {2} ranges, {3:N3}s summed scenario time ({4})." -f $family.Name, $cases, $ranges.Count, ($milliseconds / 1000), $scope)
        if ($scope -eq 'complete') {
            $baseline = $null
            if ($comparisonTimings.ContainsKey($family.Name)) {
                $baseline = $comparisonTimings[$family.Name]
            } elseif (@($ranges | Where-Object { -not $comparisonTimings.ContainsKey($_.Name) }).Count -eq 0) {
                $baseline = 0.0
                foreach ($range in $ranges) { $baseline += $comparisonTimings[$range.Name] }
            }
            if ($null -ne $baseline) {
                Write-Host ("  Profile comparison: {0:N3}s -> {1:N3}s summed scenario time." -f ($baseline / 1000), ($milliseconds / 1000))
            }
        }
    }
    if ($ResultPath) {
        if ($ValidateOnly -or $skipped -ne 0 -or $timings.Count -ne $executed) {
            throw 'Result reports require successful, timed scenarios without skips or a focused filter.'
        }
        [void][IO.Directory]::CreateDirectory((Split-Path $ResultPath -Parent))
        $report = [ordered]@{
            SchemaVersion = 2; PartitionIndex = $PartitionIndex; PartitionCount = $PartitionCount
            WorkersPerPartition = $Workers; TotalWorkers = $totalWorkers; Registered = $registered
            ProfileHash = $profileHash; ElapsedSeconds = $timer.Elapsed.TotalSeconds
            ScriptRetention = -not $DisableScriptRetention
            MatrixCases = @($matrixCases.Values | Sort-Object Name)
            Workers = @($workerResults.ToArray())
            Timings = @($timings.Keys | Sort-Object | ForEach-Object {
                [ordered]@{ Name = $_; Milliseconds = $timings[$_]; StartupMilliseconds = $startupTimings[$_] }
            })
        }
        [IO.File]::WriteAllText($ResultPath, ($report | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
    }
    if ($PartitionCount -gt 1) {
        Write-Host ("Validated partition {0}/{1}: {2} scenarios passed, 0 skipped in {3:N1}s with {4} workers; full coverage requires merging every partition." -f $PartitionIndex, $PartitionCount, $executed, $timer.Elapsed.TotalSeconds, $Workers)
    } elseif ($ValidateOnly) {
        Write-Host ("Focused validation complete: {0} passed, {1} skipped in {2:N1}s with 1 worker." -f $executed, $skipped, $timer.Elapsed.TotalSeconds)
    } elseif ($skipped -gt 0) {
        Write-Host ("Validation complete: {0} passed, {1} skipped, {2} registered in {3:N1}s with {4} workers." -f $executed, $skipped, $registered, $timer.Elapsed.TotalSeconds, $Workers)
    } else {
        Write-Host ("Validated all {0} scenarios in {1:N1}s with {2} workers." -f $executed, $timer.Elapsed.TotalSeconds, $Workers)
    }
}
finally {
    if ($isWindowsRunner) { [void][OracleValidation.ErrorMode]::SetErrorMode($previousErrorMode) }
    if ($null -ne $job) {
        try {
            if ($isWindowsRunner) { Write-Host ('Validation peak committed memory: {0:N1} MiB.' -f ($job.PeakMemoryBytes / 1MB)) }
        }
        finally { $job.Dispose() } # terminates all remaining workers AND descendants.
    }
    foreach ($worker in $processes) {
        if (-not $worker.Process.HasExited) {
            $worker.Process.WaitForExit()
        }
        $worker.Process.Dispose()
    }
}
