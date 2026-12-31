# Cross-platform launcher regression: no ROM/game build required.
$ErrorActionPreference = 'Stop'
$isWindowsRunner = $env:OS -eq 'Windows_NT'
$launcher = Join-Path $PSScriptRoot 'validate_parallel.ps1'
$temporary = Join-Path ([IO.Path]::GetTempPath()) ('ooa-validation-launcher [fixture] ' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temporary)
$fixtureName = if ($isWindowsRunner) { 'Godot_v4.8-stable_mono_win64_console.exe' }
    else { 'Godot_v4.8-stable_mono_linux.x86_64' }
$fixture = Join-Path $temporary $fixtureName
$fixtureSource = Join-Path $temporary 'fixture.cs'
$timingProfile = Join-Path $temporary 'timing profile [fixture].tsv'
$childPidFile = Join-Path $temporary 'child.pid'
# explicit fixture input keeps this launcher test independent of ROM builds.
$fixtureParameters = @{ Godot = $fixture; Rom = (Join-Path $temporary 'reference ROM [US].gbc');
    SeasonsRom = (Join-Path $temporary 'reference Seasons ROM [US].gbc') }
try {
    # PowerShell 7 cannot emit console applications through Add-Type. Build a
    # Framework executable so this same fixture exercises both shell editions.
    $source = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
public static class ValidationLauncherFixture {
    [DllImport("kernel32.dll")] public static extern uint GetErrorMode();
    [DllImport("kernel32.dll")] static extern bool IsProcessInJob(IntPtr process, IntPtr job, out bool result);
    [DllImport("kernel32.dll")] static extern bool QueryInformationJobObject(IntPtr job, int kind, byte[] data, int size, IntPtr returned);
    [DllImport("libc")] static extern int getpgrp();
    [DllImport("libc")] static extern int getsid(int pid);
    [DllImport("libc")] static extern int getppid();
    [DllImport("libc")] static extern int getpriority(int which, int who);
    public static int Main(string[] args) {
        bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        bool childWorker = Array.IndexOf(args, "--wait-child") >= 0;
        // Check inheritance before deliberately crashing; a broken launcher
        // must fail this test without displaying a real crash dialog.
        if (windows) {
            if ((GetErrorMode() & 3) != 3) return 91;
            bool inJob;
            if (!IsProcessInJob(Process.GetCurrentProcess().Handle, IntPtr.Zero, out inJob) || !inJob) return 97;
        } else {
            // the isolated session leader is now the live supervisor, not
            // the worker itself. Even descendants must remain in its group.
            int group = getpgrp();
            if (group <= 0 || getsid(0) != group || (!childWorker && group != getppid())) return 97;
        }
        if (childWorker) {
            File.WriteAllText(Environment.GetEnvironmentVariable("OOA_TEST_VALIDATION_CHILD_PID"), Process.GetCurrentProcess().Id.ToString());
            Thread.Sleep(Timeout.Infinite);
        }
        int log = Array.IndexOf(args, "--log-file");
        if (log < 0 || log + 1 == args.Length) return 92;
        string shard = "1/1";
        string selected = null;
        string rom = null;
        string seasonsRom = null;
        bool skipRom = false;
        bool continueOnFailure = false;
        bool profileMemory = false;
        bool disableScriptRetention = false;
        bool list = false;
        string timingProfile = null;
        foreach (string arg in args) {
            if (arg.StartsWith("--validate-shard=")) shard = arg.Substring(17);
            if (arg.StartsWith("--validate-only=")) selected = arg.Substring(16);
            if (arg == "--validate-list") list = true;
            if (arg.StartsWith("--validation-rom=")) rom = arg.Substring(17);
            const string seasonsPrefix = "--validation-seasons-rom=";
            if (arg.StartsWith(seasonsPrefix)) seasonsRom = arg.Substring(seasonsPrefix.Length);
            if (arg == "--skip-rom-validation") skipRom = true;
            if (arg == "--validate-continue-on-failure") continueOnFailure = true;
            if (arg == "--validate-memory-profile") profileMemory = true;
            if (arg == "--validate-no-script-retention") disableScriptRetention = true;
            const string timingPrefix = "--validate-timing-profile=";
            if (arg.StartsWith(timingPrefix)) timingProfile = arg.Substring(timingPrefix.Length);
        }
        if (selected != null && selected.StartsWith("ValidateStartup")) {
            string marker = args[log + 1] + ".attempts";
            File.AppendAllText(marker, "x");
            int attempt = File.ReadAllText(marker).Length;
            if (attempt <= (selected == "ValidateStartupTwice" ? 2 : 1)) {
                if (selected == "ValidateStartupStdout") Console.WriteLine("Godot Engine");
                if (selected == "ValidateStartupStderr") Console.Error.WriteLine("loader diagnostic");
                if (selected == "ValidateStartupLog") File.WriteAllText(args[log + 1], "");
                return selected == "ValidateStartupOther" ? 1 : unchecked((int)0xc06d007f);
            }
        }
        using (File.Open(args[log + 1], FileMode.CreateNew)) { }
        if (list) {
            if (rom != null || seasonsRom != null || timingProfile != null || selected != null) return 106;
            string fault = Environment.GetEnvironmentVariable("OOA_TEST_VALIDATION_LIST");
            Console.WriteLine("VALIDATION_SCENARIO ValidateFixture");
            Console.WriteLine("VALIDATION_SCENARIO " + (fault == "duplicate" ? "ValidateFixture" : "ValidateRomArgument"));
            if (fault != "missing") Console.WriteLine("VALIDATION_LIST_COMPLETE count=" + (fault == "count" ? 3 : 2));
            return 0;
        }
        if (selected != null && selected.IndexOf(',') >= 0) {
            int passed = 0, excluded = 0;
            foreach (string name in new HashSet<string>(selected.Split(','), StringComparer.Ordinal)) {
                if (name == "ValidateMissingMarker") continue;
                if (name == "ValidateSkipRomArgument" && skipRom) {
                    excluded++;
                    Console.WriteLine("VALIDATION_SKIPPED name=" + name + " reason=rom-required");
                } else {
                    passed++;
                    Console.WriteLine("VALIDATION_TIMING name=" + name + " setup_ms=0 total_ms=1.500");
                }
            }
            Console.WriteLine("VALIDATION_COMPLETE shard=" + shard + " executed=" + passed +
                " skipped=" + excluded + " registered=8 failed=0");
            return 0;
        }
        string expectedProfile = Environment.GetEnvironmentVariable("OOA_TEST_VALIDATION_TIMING_PROFILE");
        if (expectedProfile != null && (timingProfile == null ||
            Path.GetFileName(timingProfile) != "timing-profile.tsv" ||
            File.ReadAllText(timingProfile) != expectedProfile)) return 96;
        if (selected == "ValidateRomArgument" && (rom == null || !Path.IsPathRooted(rom) ||
            Path.GetFileName(rom) != "reference ROM [US].gbc" || seasonsRom == null ||
            !Path.IsPathRooted(seasonsRom) || Path.GetFileName(seasonsRom) != "reference Seasons ROM [US].gbc")) return 93;
        if (selected == "ValidateSkipRomArgument" && !skipRom) return 94;
        if (selected == "ValidateCrash") {
            Console.Error.WriteLine("fixture native failure");
            Environment.FailFast("fixture deliberate crash");
        }
        if (selected == "ValidateAbortedWorker" || selected == "ValidateInterruptedWorker" || selected == "ValidateContinuedAbort") {
            Console.WriteLine("VALIDATION_SCHEDULING mode=round-robin registered=8");
            Console.WriteLine("VALIDATION_TIMING name=ValidateEarlier setup_ms=0 total_ms=1.500");
            Console.WriteLine("VALIDATION_SKIPPED name=ValidateExcluded reason=rom-required");
            if (selected == "ValidateContinuedAbort") {
                Console.WriteLine("VALIDATION_STARTED name=ValidateFirstFailure");
                Console.WriteLine("VALIDATION_FAILED name=ValidateFirstFailure");
                Console.WriteLine("VALIDATION_TIMING name=ValidateFirstFailure setup_ms=0 total_ms=2.500");
            }
            Console.WriteLine("VALIDATION_STARTED name=ValidateBroken");
            if (selected == "ValidateAbortedWorker") Console.WriteLine("VALIDATION_FAILED name=ValidateBroken");
            return 1;
        }
        if (selected == "ValidateMissingMarker") return 0;
        if (selected == "ValidateMemoryProfileArgument" && !profileMemory) return 104;
        if (selected == "ValidateScriptRetentionArgument" && !disableScriptRetention) return 105;
        if (selected == "ValidateUnrestrictedResources" && windows) {
            // JOB_OBJECT_EXTENDED_LIMIT_INFORMATION, native SIZE_T layout.
            byte[] limits = new byte[IntPtr.Size == 8 ? 144 : 112];
            byte[] cpu = new byte[8];
            if (!QueryInformationJobObject(IntPtr.Zero, 9, limits, limits.Length, IntPtr.Zero) ||
                !QueryInformationJobObject(IntPtr.Zero, 15, cpu, cpu.Length, IntPtr.Zero)) return 99;
            ulong memory = IntPtr.Size == 8 ? BitConverter.ToUInt64(limits, 120) : BitConverter.ToUInt32(limits, 100);
            // Only KILL_ON_JOB_CLOSE remains: no memory/process CPU limits or forced priority.
            if (BitConverter.ToUInt32(limits, 16) != 0x2000 || memory != 0 ||
                BitConverter.ToUInt32(cpu, 0) != 0 || BitConverter.ToUInt32(cpu, 4) != 0) return 100;
        }
        if (selected == "ValidateUnrestrictedResources" && !windows) {
            var expected = Environment.GetEnvironmentVariable("OOA_TEST_VALIDATION_LIMITS");
            // Ignore the core-dump limit: Linux workers disable crash dump creation.
            var result = new List<string>();
            foreach (string line in File.ReadAllLines("/proc/self/limits"))
                if (!line.StartsWith("Max core file size")) result.Add(line);
            if (expected != string.Join("\n", result.ToArray())) return 100;
            if (getpriority(0, 0).ToString() != Environment.GetEnvironmentVariable("OOA_TEST_VALIDATION_PRIORITY")) return 101;
        }
        if (selected == "ValidateTimeoutChild" || selected == "ValidateAbandonedChild") {
            string path = Assembly.GetExecutingAssembly().Location;
            if (!windows) path = Path.ChangeExtension(path, null);
            var info = new ProcessStartInfo(path, "--wait-child");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            using (var child = Process.Start(info)) {
                string pid = Environment.GetEnvironmentVariable("OOA_TEST_VALIDATION_CHILD_PID");
                for (int i = 0; i < 100 && !File.Exists(pid); i++) Thread.Sleep(10);
                if (!File.Exists(pid)) return 103;
                if (selected == "ValidateTimeoutChild") Thread.Sleep(Timeout.Infinite);
            }
        }
        if (selected == "ValidateStdoutWarning") Console.WriteLine("  WARNING: fixture stdout warning");
        if (selected == "ValidateStderrError") Console.Error.WriteLine("ERROR: fixture stderr error");
        if (selected == "ValidateEngineLogWarning") File.WriteAllText(args[log + 1], "WARNING: fixture engine-log warning\n");
        int workers = int.Parse(shard.Split('/')[1]);
        int executed = selected == null ? 8 / workers : 1;
        int skipped = 0;
        int failed = 0;
        if (selected == "ValidateContinueArgument" && !continueOnFailure) return 95;
        if (selected == "ValidateReportedFailure" ||
            (continueOnFailure && selected == null && shard.StartsWith("1/"))) {
            executed--;
            failed++;
        }
        if ((skipRom && (selected == "ValidateSkipRomArgument" ||
                (selected == null && shard.StartsWith("1/")))) ||
            selected == "ValidateUnexpectedSkip") {
            executed--;
            skipped++;
            Console.WriteLine("VALIDATION_SKIPPED name=ValidateSkipRomArgument reason=rom-required");
        }
        if (selected == "ValidateIncompleteSkip") executed = 0;
        if (Environment.GetEnvironmentVariable("OOA_TEST_VALIDATION_EMIT_TIMINGS") == "1") {
            int first = int.Parse(shard.Split('/')[0]) - 1;
            for (int ordinal = first; ordinal < 8; ordinal += workers) {
                string mode = Environment.GetEnvironmentVariable("OOA_TEST_VALIDATION_MATRIX");
                string name = mode == null ? "ValidateFixture" + ordinal :
                    "ValidateMatrixRange" + ordinal.ToString("D2") + "To" + ordinal.ToString("D2");
                Console.WriteLine("VALIDATION_TIMING name=" + name + " setup_ms=0.500 total_ms=1.500 startup_ms=0.500");
                if (mode != null) {
                    int start = ordinal;
                    if (ordinal == 3 && mode == "gap") start = 4;
                    if (ordinal == 3 && mode == "overlap") start = 2;
                    string entry = "VALIDATION_CASES name=" + name + " family=ValidateMatrix first=" + start + " count=1 domain=8 cases=2";
                    Console.WriteLine(entry);
                    if (ordinal == 3 && mode == "duplicate") Console.WriteLine(entry);
                }
            }
        }
        Console.WriteLine("VALIDATION_COMPLETE shard=" + shard + " executed=" + executed +
            " skipped=" + skipped + " registered=8 failed=" + failed);
        return failed == 0 ? 0 : 1;
    }
}
'@
    [IO.File]::WriteAllText($fixtureSource, $source)
    if ($isWindowsRunner) {
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        & $compiler /nologo /optimize+ /warnaserror+ "/out:$fixture" $fixtureSource
    } else {
        $project = Join-Path $temporary 'fixture.csproj'
        [IO.File]::WriteAllText($project, @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <AssemblyName>$fixtureName</AssemblyName>
  </PropertyGroup>
</Project>
"@)
        & dotnet build $project --configuration Release --output (Join-Path $temporary 'build') --warnaserror
        if ($LASTEXITCODE -eq 0) {
            # copy apphost and companions to the PATH-discovery test directory.
            Get-ChildItem -LiteralPath (Join-Path $temporary 'build') -File |
                ForEach-Object { [IO.File]::Copy($_.FullName, (Join-Path $temporary $_.Name)) }
        }
    }
    if ($LASTEXITCODE -ne 0) { throw 'Could not compile the validation launcher fixture.' }
    # load the launcher's interop type and exercise a successful focused run.
    & $launcher @fixtureParameters -ValidateOnly ValidateFixture -FailOnEngineDiagnostics -TimeoutSeconds 15
    if ($isWindowsRunner) {
        & $launcher @fixtureParameters -ValidateOnly ValidateStartupOnce -RetrySilentGodotStartup -FailOnEngineDiagnostics -TimeoutSeconds 15
        foreach ($case in @('ValidateStartupOnce', 'ValidateStartupTwice', 'ValidateStartupStdout',
                'ValidateStartupStderr', 'ValidateStartupLog', 'ValidateStartupOther')) {
            $failure = $null
            try {
                & $launcher @fixtureParameters -ValidateOnly $case -TimeoutSeconds 15 -FailOnEngineDiagnostics `
                    -RetrySilentGodotStartup:($case -ne 'ValidateStartupOnce')
            }
            catch { $failure = $_.ToString() }
            if (!$failure -or !$failure.Contains('worker 1 aborted')) {
                throw "$case should have failed without a further startup retry: $failure"
            }
        }
    }
    $listed = @(& $launcher -Godot $fixture -ListValidations -FailOnEngineDiagnostics -TimeoutSeconds 15)
    if (($listed -join ',') -ne 'ValidateFixture,ValidateRomArgument') {
        throw 'Listing lost registry names or returned launcher diagnostics as scenario names.'
    }
    $previousListFault = $env:OOA_TEST_VALIDATION_LIST
    try {
        foreach ($fault in @('missing', 'duplicate', 'count')) {
            $env:OOA_TEST_VALIDATION_LIST = $fault
            $failure = $null
            try { & $launcher -Godot $fixture -ListValidations -TimeoutSeconds 15 }
            catch { $failure = $_.ToString() }
            if ($null -eq $failure -or $failure -notmatch 'Validation listing') {
                throw "Listing accepted $fault or failed unexpectedly: $failure"
            }
        }
    }
    finally { $env:OOA_TEST_VALIDATION_LIST = $previousListFault }
    & $launcher @fixtureParameters -ValidateOnly ValidateFixture,ValidateRomArgument -TimeoutSeconds 15
    & $launcher @fixtureParameters -ValidateOnly ValidateFixture,ValidateFixture -TimeoutSeconds 15
    & $launcher @fixtureParameters -ValidateOnly ValidateFixture,ValidateSkipRomArgument -SkipRomValidation -TimeoutSeconds 15
    $failure = $null
    try { & $launcher @fixtureParameters -ValidateOnly ValidateFixture,ValidateMissingMarker -TimeoutSeconds 15 }
    catch { $failure = $_.ToString() }
    if ($null -eq $failure -or -not $failure.Contains('Parallel validation incomplete')) {
        throw "Batch selection accepted an incomplete scenario count: $failure"
    }
    foreach ($invalid in @(
        @{ ListValidations = $true; ValidateOnly = 'ValidateFixture' },
        @{ ListValidations = $true; Workers = 2 },
        @{ ListValidations = $true; PartitionCount = 2 },
        @{ ListValidations = $true; ResultPath = (Join-Path $temporary 'listing.json') },
        @{ ValidateOnly = @() },
        @{ ValidateOnly = @('ValidateFixture', '') }
    )) {
        $failure = $null
        try { & $launcher -Godot $fixture @invalid -TimeoutSeconds 15 }
        catch { $failure = $_.ToString() }
        if ($null -eq $failure) { throw 'Discovery accepted incompatible options or an empty focused selection.' }
    }
    Write-Host 'Scenario discovery tests passed (registry listing without ROM resolution, malformed listing rejection, batch counts, duplicate selection, explicit skips and incompatible options).'
    $previousPath = $env:PATH
    $discoveryResult = Join-Path $temporary 'discovery-result.json'
    try {
        $env:PATH = $temporary
        & $launcher -Rom $fixtureParameters.Rom -SeasonsRom $fixtureParameters.SeasonsRom -ValidateOnly ValidateFixture -TimeoutSeconds 15
        & $launcher -Godot ([IO.Path]::GetFileName($fixture)) -Rom $fixtureParameters.Rom -SeasonsRom $fixtureParameters.SeasonsRom `
            -ValidateOnly ValidateFixture -TimeoutSeconds 15
        $failure = $null
        try { & $launcher -Godot (Join-Path $temporary 'missing.exe') }
        catch { $failure = $_.ToString() }
        if ($null -eq $failure -or -not $failure.Contains('missing.exe') -or -not $failure.Contains('pass -Godot')) {
            throw "Missing explicit executable did not fail with actionable guidance: $failure"
        }
        $env:PATH = ''
        # an explicit executable remains usable without PATH discovery.
        & $launcher @fixtureParameters -ValidateOnly ValidateFixture -TimeoutSeconds 15
        Push-Location -LiteralPath $temporary
        try {
            & $launcher -Godot (Join-Path '.' ([IO.Path]::GetFileName($fixture))) `
                -Rom $fixtureParameters.Rom -SeasonsRom $fixtureParameters.SeasonsRom -ValidateOnly ValidateFixture -TimeoutSeconds 15
        }
        finally { Pop-Location }
        [IO.File]::WriteAllText($discoveryResult, 'preserve previous result')
        $failure = $null
        # no ROM override: missing Godot must fail before any ROM build or result deletion.
        try { & $launcher -ResultPath $discoveryResult }
        catch { $failure = $_.ToString() }
        if ($null -eq $failure -or -not $failure.Contains([IO.Path]::GetFileName($fixture)) -or
            -not $failure.Contains('Godot 4.8 .NET') -or
            -not $failure.Contains('PATH') -or -not $failure.Contains('pass -Godot')) {
            throw "Missing PATH executable did not fail with actionable guidance: $failure"
        }
        if ([IO.File]::ReadAllText($discoveryResult) -ne 'preserve previous result') {
            throw 'Missing executable deleted the previous result.'
        }
    }
    finally {
        $env:PATH = $previousPath
        if ([IO.File]::Exists($discoveryResult)) { [IO.File]::Delete($discoveryResult) }
    }
    Write-Host 'Godot discovery tests passed (PATH lookup, executable-name and literal-path overrides, missing executable diagnostics before side effects).'
    & $launcher @fixtureParameters -ValidateOnly ValidateFixture -TimeoutSeconds 0
    if ($isWindowsRunner) {
        & $launcher @fixtureParameters -ValidateOnly ValidateUnrestrictedResources -TimeoutSeconds 15
    } else {
        $previousLimits = $env:OOA_TEST_VALIDATION_LIMITS
        $previousPriority = $env:OOA_TEST_VALIDATION_PRIORITY
        try {
            $env:OOA_TEST_VALIDATION_LIMITS = (([IO.File]::ReadAllLines("/proc/$PID/limits") |
                Where-Object { -not $_.StartsWith('Max core file size') }) -join "`n")
            $env:OOA_TEST_VALIDATION_PRIORITY = (& /usr/bin/ps -o ni= -p $PID).Trim()
            & $launcher @fixtureParameters -ValidateOnly ValidateUnrestrictedResources -TimeoutSeconds 15
        } finally {
            $env:OOA_TEST_VALIDATION_LIMITS = $previousLimits
            $env:OOA_TEST_VALIDATION_PRIORITY = $previousPriority
        }
    }
    & $launcher @fixtureParameters -ValidateOnly ValidateMemoryProfileArgument -ProfileMemory -TimeoutSeconds 15
    & $launcher @fixtureParameters -ValidateOnly ValidateScriptRetentionArgument -DisableScriptRetention -TimeoutSeconds 15
    $previousPidPath = [Environment]::GetEnvironmentVariable('OOA_TEST_VALIDATION_CHILD_PID')
    try {
        [Environment]::SetEnvironmentVariable('OOA_TEST_VALIDATION_CHILD_PID', $childPidFile)
        foreach ($scenario in @('ValidateTimeoutChild', 'ValidateAbandonedChild')) {
            if ([IO.File]::Exists($childPidFile)) { [IO.File]::Delete($childPidFile) }
            $failure = $null
            try { & $launcher @fixtureParameters -ValidateOnly $scenario -TimeoutSeconds 2 }
            catch { $failure = $_.ToString() }
            if (($scenario -eq 'ValidateTimeoutChild' -and ($null -eq $failure -or -not $failure.Contains('exceeded 2 seconds'))) -or
                ($scenario -eq 'ValidateAbandonedChild' -and $null -ne $failure)) {
                throw "Unexpected descendant cleanup result for ${scenario}: $failure"
            }
            if (-not [IO.File]::Exists($childPidFile)) { throw "$scenario did not start its child." }
            $child = Get-Process -Id ([int][IO.File]::ReadAllText($childPidFile)) -ErrorAction SilentlyContinue
            if ($null -ne $child) {
                try {
                    if ($isWindowsRunner) {
                        if (-not $child.WaitForExit(5000)) { throw "$scenario left its child running." }
                    } else {
                        $stat = "/proc/$($child.Id)/stat"
                        $deadline = [Diagnostics.Stopwatch]::StartNew()
                        while ([IO.File]::Exists($stat)) {
                            try { $state = [IO.File]::ReadAllText($stat) } catch [IO.IOException] { break }
                            if ($state -match '\) Z ') { break }
                            if ($deadline.Elapsed.TotalSeconds -ge 5) { throw "$scenario left its child running." }
                            Start-Sleep -Milliseconds 20
                        }
                    }
                }
                finally { $child.Dispose() }
            }
        }
    }
    finally { $env:OOA_TEST_VALIDATION_CHILD_PID = $previousPidPath }
    if (-not $isWindowsRunner) {
        # A completed worker can leave descendants even while another job is
        # still live. The supervisor must release its own group immediately,
        # not remember the numeric PGID until launcher shutdown.
        $completedJob = [OracleValidation.UnixValidationProcessJob]::new()
        $otherJob = [OracleValidation.UnixValidationProcessJob]::new()
        $completedWorker = $null
        $otherWorker = $null
        $abandonedOut = Join-Path $temporary 'abandoned.out'
        $abandonedErr = Join-Path $temporary 'abandoned.err'
        $otherOut = Join-Path $temporary 'other.out'
        $otherErr = Join-Path $temporary 'other.err'
        try {
            $completedWorker = $completedJob.Start('/bin/bash',
                @('-c', '/bin/sleep 600 & printf "%s\n" "$!"; exit 7'), $temporary, $abandonedOut, $abandonedErr)
            $completedWorker.WaitForExit()
            if ($completedWorker.ExitCode -ne 7) { throw 'Supervisor replaced the original worker exit code.' }
            $stat = "/proc/$([int][IO.File]::ReadAllText($abandonedOut).Trim())/stat"
            $deadline = [Diagnostics.Stopwatch]::StartNew()
            while ([IO.File]::Exists($stat)) {
                try { $state = [IO.File]::ReadAllText($stat) } catch [IO.IOException] { break }
                if ($state -match '\) Z ') { break }
                if ($deadline.Elapsed.TotalSeconds -ge 5) { throw 'Completed supervisor left its group alive before final cleanup.' }
                Start-Sleep -Milliseconds 20
            }

            # Simulate the stale/reusable process identity by disposing the
            # completed process handle before overall cleanup. The replacement
            # group is deliberately independent; no real PID recycling or
            # signals to an unrelated process are needed for this regression.
            $completedWorker.Dispose()
            $completedWorker = $null
            $otherWorker = $otherJob.Start('/bin/bash',
                @('-c', 'printf "ready\n"; /bin/sleep 600'), $temporary, $otherOut, $otherErr)
            $deadline.Restart()
            while ((-not [IO.File]::Exists($otherOut)) -or ([IO.FileInfo]::new($otherOut).Length -eq 0)) {
                if ($deadline.Elapsed.TotalSeconds -ge 5) { throw 'Independent supervisor failed to start its worker.' }
                Start-Sleep -Milliseconds 20
            }
            $completedJob.Dispose()
            if ($otherWorker.HasExited) { throw 'Cleanup of the stale supervisor identity affected another worker.' }
            $otherJob.Dispose()
            $otherWorker.WaitForExit()
            if ($otherWorker.ExitCode -eq 0) { throw 'Cancelled worker was reported as successful.' }
        } finally {
            $completedJob.Dispose()
            $otherJob.Dispose()
            if ($completedWorker) { $completedWorker.Dispose() }
            if ($otherWorker) { $otherWorker.Dispose() }
        }
        Write-Host 'Linux supervisor lifetime tests passed (immediate group cleanup, exit status, invalidated process identity, independent cancellation).'
    }
    & $launcher -Godot $fixture -ValidateOnly ValidateRomArgument `
        -Rom (Join-Path $temporary 'reference ROM [US].gbc') `
        -SeasonsRom (Join-Path $temporary 'reference Seasons ROM [US].gbc') -TimeoutSeconds 15
    & $launcher @fixtureParameters -ValidateOnly ValidateSkipRomArgument `
        -SkipRomValidation -TimeoutSeconds 15
    & $launcher @fixtureParameters -ValidateOnly ValidateFixture `
        -SkipRomValidation -TimeoutSeconds 15
    & $launcher @fixtureParameters -SkipRomValidation -TimeoutSeconds 15
    $profileText = "name`ttotal_ms`nValidateFixture`t1.500`n"
    [IO.File]::WriteAllText($timingProfile, $profileText)
    $previousProfileExpectation = [Environment]::GetEnvironmentVariable('OOA_TEST_VALIDATION_TIMING_PROFILE')
    try {
        [Environment]::SetEnvironmentVariable('OOA_TEST_VALIDATION_TIMING_PROFILE', $profileText)
        & $launcher @fixtureParameters -TimingProfile $timingProfile -TimeoutSeconds 15
        if ([IO.File]::ReadAllText($timingProfile) -ne $profileText) {
            throw 'Explicit timing profile was changed by the launcher.'
        }
    }
    # the Environment provider removes null values on Core as well. Direct
    # SetEnvironmentVariable(name, $null) stores an empty string on modern .NET.
    finally { $env:OOA_TEST_VALIDATION_TIMING_PROFILE = $previousProfileExpectation }
    if ($null -eq $previousProfileExpectation -and
        $null -ne [Environment]::GetEnvironmentVariable('OOA_TEST_VALIDATION_TIMING_PROFILE')) {
        throw 'Timing-profile expectation leaked into later fixtures.'
    }
    & $launcher @fixtureParameters -ValidateOnly ValidateContinueArgument `
        -ContinueOnFailure -TimeoutSeconds 15
    $failure = $null
    try { & $launcher @fixtureParameters -ContinueOnFailure -TimeoutSeconds 15 }
    catch { $failure = $_.ToString() }
    if ($null -eq $failure -or -not $failure.Contains('7 passed, 0 skipped, 1 failed, 8 registered')) {
        throw "Continued failure lost coverage or counted a failure as passed: $failure"
    }
    foreach ($case in @('ValidateAbortedWorker', 'ValidateInterruptedWorker', 'ValidateContinuedAbort')) {
        $failure = $null
        try { & $launcher @fixtureParameters -ValidateOnly $case -TimeoutSeconds 15 }
        catch { $failure = $_.ToString() }
        $count = if ($case -eq 'ValidateInterruptedWorker') { 0 } else { 1 }
        if (!$failure -or !$failure.Contains("1 passed, 1 skipped, $count failed, 8 registered") -or
            !$failure.Contains('worker 1 aborted') -or !$failure.Contains('ValidateBroken') -or
            ($case -eq 'ValidateContinuedAbort' -and !$failure.Contains('failed ValidateFirstFailure during ValidateBroken'))) {
            throw "$case lost the worker progress or scenario name: $failure"
        }
    }
    if ($isWindowsRunner) {
        $original = [OracleValidation.ErrorMode]::GetErrorMode()
        # an unrelated pre-existing flag must survive success and failure paths.
        $expected = $original -bor 0x8000
        [void][OracleValidation.ErrorMode]::SetErrorMode($expected)
    }
    try {
        & $launcher @fixtureParameters -FailOnEngineDiagnostics -TimeoutSeconds 15
        if ($isWindowsRunner -and [OracleValidation.ErrorMode]::GetErrorMode() -ne $expected) {
            throw 'Successful validation changed the calling process error mode.'
        }
        foreach ($scenario in @(
            'ValidateCrash', 'ValidateMissingMarker',
            'ValidateUnexpectedSkip', 'ValidateIncompleteSkip', 'ValidateReportedFailure',
            'ValidateStdoutWarning', 'ValidateStderrError', 'ValidateEngineLogWarning'
        )) {
            $failure = $null
            try {
                & $launcher @fixtureParameters -ValidateOnly $scenario -TimeoutSeconds 15 `
                    -FailOnEngineDiagnostics `
                    -SkipRomValidation:($scenario -eq 'ValidateIncompleteSkip')
            }
            catch { $failure = $_.ToString() }
            if ($null -eq $failure -or -not $failure.Contains('Parallel validation incomplete')) {
                throw "$scenario did not fail promptly with a validation error: $failure"
            }
            if ($isWindowsRunner -and [OracleValidation.ErrorMode]::GetErrorMode() -ne $expected) {
                throw "$scenario changed the calling process error mode."
            }
        }
    }
    finally { if ($isWindowsRunner) { [void][OracleValidation.ErrorMode]::SetErrorMode($original) } }
    $matrixReport = Join-Path $temporary 'matrix.json'
    $previousMatrix = [Environment]::GetEnvironmentVariable('OOA_TEST_VALIDATION_MATRIX')
    $previousMatrixTimings = [Environment]::GetEnvironmentVariable('OOA_TEST_VALIDATION_EMIT_TIMINGS')
    try {
        $env:OOA_TEST_VALIDATION_EMIT_TIMINGS = '1'
        foreach ($mode in @('complete', 'gap', 'overlap', 'duplicate')) {
            $env:OOA_TEST_VALIDATION_MATRIX = $mode
            $failure = $null
            try { & $launcher @fixtureParameters -ResultPath $matrixReport -TimingProfile $timingProfile -TimeoutSeconds 15 }
            catch { $failure = $_.ToString() }
            if ($mode -eq 'complete') {
                if ($failure) { throw $failure }
                $result = Get-Content -LiteralPath $matrixReport -Raw | ConvertFrom-Json
                if (@($result.MatrixCases).Count -ne 8 -or ($result.MatrixCases | Measure-Object Cases -Sum).Sum -ne 16) {
                    throw 'Matrix reporting lost original cases or ranges.'
                }
            } elseif ($null -eq $failure -or $failure -notmatch 'missing or overlapping range|Duplicate matrix range') {
                throw "Matrix coverage accepted $mode or failed unexpectedly: $failure"
            }
        }
    }
    finally {
        $env:OOA_TEST_VALIDATION_MATRIX = $previousMatrix
        $env:OOA_TEST_VALIDATION_EMIT_TIMINGS = $previousMatrixTimings
        if ([IO.File]::Exists($matrixReport)) { [IO.File]::Delete($matrixReport) }
    }
    Write-Host 'Matrix launcher tests passed (complete case reporting, missing/overlapping/duplicate range rejection, script retention forwarding).'
    $reports = Join-Path $temporary 'reports'
    [void][IO.Directory]::CreateDirectory($reports)
    $mergedProfile = Join-Path $temporary 'merged.tsv'
    $previousEmitTimings = [Environment]::GetEnvironmentVariable('OOA_TEST_VALIDATION_EMIT_TIMINGS')
    $previousDistributedMatrix = [Environment]::GetEnvironmentVariable('OOA_TEST_VALIDATION_MATRIX')
    try {
        [Environment]::SetEnvironmentVariable('OOA_TEST_VALIDATION_EMIT_TIMINGS', '1')
        $env:OOA_TEST_VALIDATION_MATRIX = 'complete'
        foreach ($partition in 1..2) {
            & $launcher @fixtureParameters -Workers 4 -PartitionIndex $partition -PartitionCount 2 `
                -ResultPath (Join-Path $reports "partition-$partition.json") -TimingProfile $timingProfile -TimeoutSeconds 15
        }
        $merge = Join-Path $PSScriptRoot 'Merge-ValidationResults.ps1'
        $mergeParameters = @{ ResultsDirectory = $reports; PartitionCount = 2; WorkersPerPartition = 4; TimingProfile = $mergedProfile }
        & $merge @mergeParameters
        if (@([IO.File]::ReadAllLines($mergedProfile)).Count -ne 9) { throw 'Merged timing profile lost scenarios.' }
        $profileRows = @(Import-Csv -LiteralPath $mergedProfile -Delimiter "`t")
        if (@($profileRows | Where-Object { $_.total_ms -cne '1.500' -or $_.startup_ms -cne '0.500' }).Count -ne 0) {
            throw 'Merged timing profile must preserve total and one-time fixture startup separately.'
        }

        $first = Get-Content -LiteralPath (Join-Path $reports 'partition-1.json') -Raw | ConvertFrom-Json
        $secondPath = Join-Path $reports 'partition-2.json'
        $secondText = [IO.File]::ReadAllText($secondPath)
        $secondClean = $secondText | ConvertFrom-Json
        if (($first.Workers.Index -join ',') -cne '1,3,5,7' -or ($secondClean.Workers.Index -join ',') -cne '2,4,6,8') {
            throw 'Global shard indices must be striped across runners.'
        }
        foreach ($fault in @('missing-partition', 'duplicate-partition', 'duplicate-worker', 'missing-worker', 'duplicate-scenario',
            'missing-scenario', 'skip', 'failure', 'registered-count', 'different-profile', 'missing-timing', 'invalid-timing', 'invalid-startup', 'startup-over-total', 'negative-startup', 'old-mapping',
            'missing-matrix', 'duplicate-matrix', 'foreign-matrix', 'matrix-gap', 'matrix-overlap', 'matrix-domain', 'matrix-cases')) {
            $second = $secondText | ConvertFrom-Json
            switch ($fault) {
                'missing-partition' { [IO.File]::Delete($secondPath) }
                'duplicate-partition' { $second.PartitionIndex = 1 }
                'duplicate-worker' { $second.Workers[0].Index = 1 }
                'missing-worker' { $second.Workers = @($second.Workers | Select-Object -Skip 1) }
                'duplicate-scenario' { $second.Workers[0].ScenarioNames = @($first.Workers[0].ScenarioNames[0]) }
                'missing-scenario' {
                    $second.Workers[0].ScenarioNames = @(); $second.Workers[0].Executed = 0
                    $second.Timings = @($second.Timings | Select-Object -Skip 1)
                }
                'skip' { $second.Workers[0].Skipped = 1 }
                'failure' { $second.Workers[0].Failed = 1 }
                'registered-count' { $second.Registered = 9 }
                'different-profile' { $second.ProfileHash = 'different' }
                'missing-timing' { $second.Timings = @($second.Timings | Select-Object -Skip 1) }
                'invalid-timing' { $second.Timings[0].Milliseconds = 'NaN' }
                'invalid-startup' { $second.Timings[0].StartupMilliseconds = 'NaN' }
                'startup-over-total' { $second.Timings[0].StartupMilliseconds = 2 }
                'negative-startup' { $second.Timings[0].StartupMilliseconds = -1 }
                'old-mapping' { $second.SchemaVersion = 1 }
                'missing-matrix' { $second.MatrixCases = @($second.MatrixCases | Select-Object -Skip 1) }
                'duplicate-matrix' { $second.MatrixCases += $second.MatrixCases[0] }
                'foreign-matrix' { $second.MatrixCases[0] = $first.MatrixCases[0] }
                'matrix-gap' { $second.MatrixCases[0].First++ }
                'matrix-overlap' { $second.MatrixCases[0].First-- }
                'matrix-domain' { $second.MatrixCases[0].Domain++ }
                'matrix-cases' { $second.MatrixCases[0].Cases = 0 }
            }
            if ($fault -ne 'missing-partition') {
                [IO.File]::WriteAllText($secondPath, ($second | ConvertTo-Json -Depth 8))
            }
            $failure = $null
            try { & $merge @mergeParameters } catch { $failure = $_.ToString() }
            [IO.File]::WriteAllText($secondPath, $secondText)
            if ($null -eq $failure) { throw "Distributed validation accepted $fault." }
        }
    }
    finally {
        $env:OOA_TEST_VALIDATION_EMIT_TIMINGS = $previousEmitTimings
        $env:OOA_TEST_VALIDATION_MATRIX = $previousDistributedMatrix
        foreach ($partition in 1..2) { [IO.File]::Delete((Join-Path $reports "partition-$partition.json")) }
        [IO.File]::Delete($mergedProfile)
        [IO.Directory]::Delete($reports, $false)
    }
    Write-Host 'Distributed validation tests passed (global shard IDs, exact coverage, missing/duplicate reports/workers/scenarios, skips, failures, mismatched registration/profile, incomplete timings, missing/duplicate/foreign matrix ranges and incorrect domains).'
    Write-Host 'Validation launcher tests passed (no CPU/memory limits or forced priority, child cleanup on timeout and normal exit, 8 workers, focused selection, ROM path forwarding, timing snapshot forwarding, explicit skips, continued failure counts, aborted worker counts and scenario names, incomplete/unexpected skip rejection, stdout/stderr/engine-log diagnostic rejection, unique logs, crash exit, missing marker, platform-specific process isolation).'
}
finally {
    # all files beneath this newly created GUID directory are generated fixtures.
    [IO.Directory]::Delete($temporary, $true)
}
