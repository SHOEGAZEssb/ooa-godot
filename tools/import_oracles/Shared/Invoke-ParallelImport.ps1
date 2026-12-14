# A module's session state belongs to one runspace. Retain the helper definitions
# and owner bindings, never invoke a live module in a second runspace.
function Get-ImportHelperOwner($stage, $contract, $imports) {
    $owner = @{ Name = $contract.Name; Variables = @{}; Functions = @{}; Imports = $imports }
    & $stage {
        param($snapshot)
        foreach ($variable in Get-Variable -Scope Script) {
            if ($variable.Options -eq 'None' -and $variable.Name -notin @(
                'args','input','MyInvocation','null','PSBoundParameters','PSScriptRoot','PSCommandPath',
                'stagePath','stageValues','stageHelpers','stageVariableOutputs','stageFunctionOutputs','binding')) {
                $snapshot.Variables[$variable.Name] = $variable.Value
            }
        }
        foreach ($fn in Get-ChildItem Function:) {
            if ($fn.Module -eq $ExecutionContext.SessionState.Module -and !$snapshot.Imports.ContainsKey($fn.Name)) {
                $snapshot.Functions[$fn.Name] = $fn.ScriptBlock
            }
        }
    } $owner
    return $owner
}

function Get-WorkerHelpers($owner) {
    if ($workerHelpers.ContainsKey($owner.Name)) { return $workerHelpers[$owner.Name] }
    $module = [Management.Automation.PSModuleInfo]::new({})
    $functions = @{}
    foreach ($entry in $owner.Imports.GetEnumerator()) {
        $functions[$entry.Key] = (Get-WorkerHelpers $entry.Value).Functions[$entry.Key]
    }
    foreach ($entry in $owner.Functions.GetEnumerator()) {
        $functions[$entry.Key] = $module.NewBoundScriptBlock($entry.Value)
    }
    . $module {
        param($variables, $helpers)
        $ErrorActionPreference = 'Stop'
        Set-StrictMode -Version 1.0
        foreach ($entry in $variables.GetEnumerator()) {
            $ExecutionContext.SessionState.PSVariable.Set($entry.Key, $entry.Value)
        }
        foreach ($entry in $helpers.GetEnumerator()) {
            Set-Item -LiteralPath "Function:$($entry.Key)" -Value $entry.Value
        }
    } $owner.Variables $functions
    if ($owner.Name -eq 'initialize') {
        # The C# repository and text identity map are shared. PowerShell's
        # lookup caches are local to the worker.
        foreach ($cache in 'assemblyTextCache','assemblyNodeCache','assemblyAnimationCache') {
            $module.SessionState.PSVariable.Set($cache, @{})
        }
    }
    if ($owner.Name -eq 'dialogue') { $module.SessionState.PSVariable.Set('introOamCache', @{}) }
    $workerHelpers[$owner.Name] = @{ Module = $module; Functions = $functions }
    return $workerHelpers[$owner.Name]
}

function Invoke-WorkerStage($job, $values, $imports, $root) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $functions = @{}
    foreach ($entry in $imports.GetEnumerator()) {
        $functions[$entry.Key] = (Get-WorkerHelpers $entry.Value).Functions[$entry.Key]
    }
    $workerHelpers.initialize.Module.SessionState.PSVariable.Set('stageOrdinal', $job.Ordinal)
    $streams = [Collections.Generic.List[object]]::new()
    if ($workerHelpers.ContainsKey('cutscene-commands')) {
        $variables = $workerHelpers['cutscene-commands'].Module.SessionState.PSVariable
        $variables.Set('generatedCutsceneCommandStreams', $streams)
    }

    $stage = Invoke-ImportStage $job.Contract $root $values $functions $job.CommonInputs $job.CommonFunctions
    $outputs = @{}
    foreach ($entry in $stage.ExportedVariables.GetEnumerator()) { $outputs[$entry.Key] = $entry.Value.Value }
    $owner = if ($job.Contract.FunctionOutputs.Count) { Get-ImportHelperOwner $stage $job.Contract $imports }
    return @{ Outputs = $outputs; Owner = $owner; Streams = $streams; Seconds = $timer.Elapsed.TotalSeconds }
}

function Invoke-ParallelImport($contracts, $initial, $values, $workerCount) {
    # These inputs are files produced by other stages. All remaining dependencies
    # are variable and function bindings in the ordered stage contracts.
    $after = @{
        enemies = @('object-streams')
        'seasons-opening' = @('audio')
        'enemy-placement' = @('map-and-items')
        'common-engine' = @('cutscene-vocabulary','world','menus','map-and-items','enemies')
    }
    $owners = @{}
    & $initial { Initialize-ImportSpriteIndex }
    $initOwner = Get-ImportHelperOwner $initial $initializeContract @{}
    foreach ($name in $initializeContract.FunctionOutputs) { $owners[$name] = $initOwner }
    $writers = @{}
    $jobs = [ordered]@{}
    $validators = [Collections.Generic.List[string]]::new()
    foreach ($contract in $contracts) {
        $dependencies = [Collections.Generic.HashSet[string]]::new()
        foreach ($name in $contract.Inputs + $contract.FunctionInputs) {
            if ($writers.ContainsKey($name)) { [void]$dependencies.Add($writers[$name]) }
        }
        foreach ($name in $after[$contract.Name]) { [void]$dependencies.Add($name) }
        if ($contract.Name -eq 'cutscene-validation') { $dependencies.UnionWith($validators) }
        elseif (!$jobs.Contains('cutscene-validation') -and $contract.FunctionInputs -contains 'Write-CutsceneGeneratedTable') { $validators.Add($contract.Name) }
        foreach ($name in $contract.Outputs + $contract.FunctionOutputs) { $writers[$name] = $contract.Name }
        $job = @{
            Contract = $contract; Ordinal = $jobs.Count + 1; Remaining = $dependencies.Count
            CommonInputs = $commonStageInputs; CommonFunctions = $commonStageFunctionInputs
            Consumers = [Collections.Generic.List[object]]::new()
        }
        foreach ($name in $dependencies) { $jobs[$name].Consumers.Add($job) }
        $jobs[$contract.Name] = $job
    }

    # Prefer the longest dependency chains. Give producers with many consumers
    # a head start without putting measured machine-specific costs in the graph.
    $order = @($jobs.Values)
    [array]::Reverse($order)
    $ready = [Collections.Generic.PriorityQueue[object,int]]::new()
    foreach ($job in $order) {
        $height = 0
        foreach ($consumer in $job.Consumers) { $height = [Math]::Max($height, [int]$consumer.Height + 1) }
        $job.Height = $height
        $job.Priority = -($height * $jobs.Count + $job.Consumers.Count)
        if (!$job.Remaining) { $ready.Enqueue($job, $job.Priority) }
    }
    $completed = 0
    $pool = [runspacefactory]::CreateRunspacePool(1, $workerCount)
    $running = [Collections.Generic.List[object]]::new()
    $run = {
        param($job, $inputsForStage, $helpersForStage, $root)
        $ErrorActionPreference = 'Stop'
        if (!$global:workerHelpers) {
            $global:workerHelpers = @{}
            . (Join-Path $root 'Shared/Invoke-ImportStage.ps1')
            . (Join-Path $root 'Shared/Invoke-ParallelImport.ps1')
        }
        Invoke-WorkerStage $job $inputsForStage $helpersForStage $root
    }
    try {
        $pool.Open()
        while ($ready.Count -or $running.Count) {
            while ($ready.Count -and $running.Count -lt $workerCount) {
                $job = $ready.Dequeue()
                $contract = $job.Contract
                $bindings = @{}
                foreach ($name in $commonStageInputs + $contract.Inputs) {
                    if (!$values.ContainsKey($name)) { throw "$($contract.Name): missing input $name." }
                    $bindings[$name] = $values[$name]
                }
                $imports = @{}
                foreach ($name in $commonStageFunctionInputs + $contract.FunctionInputs) {
                    if (!$owners.ContainsKey($name)) { throw "$($contract.Name): missing helper $name." }
                    $imports[$name] = $owners[$name]
                }
                if ($contract.Name -eq 'cutscene-validation') {
                    foreach ($producer in $validators) {
                        $bindings.generatedCutsceneCommandStreams.AddRange($jobs[$producer].Streams)
                    }
                }
                if ($Profile) { Write-Host ('Starting {0} at {1:F3}s' -f $job.Contract.Name, $importTimer.Elapsed.TotalSeconds) }
                $ps = [powershell]::Create()
                $ps.RunspacePool = $pool
                $null = $ps.AddScript($run.ToString()).AddArgument($job).AddArgument($bindings).AddArgument($imports).AddArgument($importModuleRoot)
                $running.Add(@{ Job = $job; Shell = $ps; Pending = $ps.BeginInvoke() })
            }
            $handles = [Threading.WaitHandle[]]@($running.Pending.AsyncWaitHandle)
            $at = [Threading.WaitHandle]::WaitAny($handles)
            $work = $running[$at]
            $job = $work.Job
            $running.RemoveAt($at)
            try { $result = $work.Shell.EndInvoke($work.Pending)[0] }
            catch { throw "$($job.Contract.Name): $($_.Exception.Message) $($_.Exception.InnerException.ErrorRecord.ScriptStackTrace)" }
            finally { $work.Shell.Dispose() }
            $completed++
            if ($Profile) { Write-Host ('Import stage {0}: {1:F3}s' -f $job.Contract.Name, $result.Seconds) }
            $job.Streams = $result.Streams
            foreach ($entry in $result.Outputs.GetEnumerator()) { $values[$entry.Key] = $entry.Value }
            foreach ($name in $job.Contract.FunctionOutputs) { $owners[$name] = $result.Owner }
            foreach ($consumer in $job.Consumers) {
                $consumer.Remaining--
                if ($consumer.Remaining -eq 0) { $ready.Enqueue($consumer, $consumer.Priority) }
            }
        }
    }
    finally {
        foreach ($work in $running) { $work.Shell.Stop(); $work.Shell.Dispose() }
        $pool.Dispose()
    }
    return $completed
}
