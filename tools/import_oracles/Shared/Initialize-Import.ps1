$ErrorActionPreference = "Stop"
. (Join-Path $importRoot 'import_oracles/Shared/Resolve-DialogueText.ps1')
$project = Split-Path $importRoot -Parent
$assetRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath(
    $OutputDirectory)
$destination = Join-Path $assetRoot 'ages'
$previewDestination = Join-Path $assetRoot 'seasons/preview'
$cutsceneVocabularyRows = [IO.File]::ReadAllLines((Join-Path $PSScriptRoot 'CommandVocabulary.tsv'))

$spriteSourceIndex = @{}
function Initialize-ImportSpriteIndex {
    foreach ($directory in Get-ChildItem $Disassembly -Directory -Filter 'gfx*') {
        foreach ($source in Get-ChildItem $directory.FullName -Recurse -File -Filter '*.png') {
            if (-not $spriteSourceIndex.ContainsKey($source.BaseName)) {
                $spriteSourceIndex[$source.BaseName] = $source
            }
            $segments = [IO.Path]::GetRelativePath($Disassembly, $source.FullName) -split '[\\/]'
            $pack = if ($segments -contains 'ages') { 'ages' } elseif ($segments -contains 'seasons') { 'seasons' } else { 'common' }
            $key = "$pack/$($source.BaseName)"
            if (-not $spriteSourceIndex.ContainsKey($key)) { $spriteSourceIndex[$key] = $source }
        }
    }
}

function Find-ImportSpriteSource([string]$name, [ValidateSet('', 'ages', 'seasons')][string]$game = '') {
    if ($spriteSourceIndex.Count -eq 0) { Initialize-ImportSpriteIndex }
    $key = if ($game -eq '') { $name } elseif ($spriteSourceIndex.ContainsKey("$game/$name")) { "$game/$name" } else { "common/$name" }
    if (-not $spriteSourceIndex.ContainsKey($key)) { throw "Sprite not found: $game/$name.png" }
    return $spriteSourceIndex[$key]
}

function Get-ImportSpriteSourceGrayscaleInverted([string]$name, [ValidateSet('', 'ages', 'seasons')][string]$game = '') {
    $source = Find-ImportSpriteSource $name $game
    # tools/gfx/gfx.py defaults spr_* to invert:true; sibling .properties
    # files can reverse the source color IDs for any consumer of the sheet.
    $inverted = $source.BaseName.StartsWith('spr_', [StringComparison]::Ordinal)
    $propertiesPath = [IO.Path]::ChangeExtension($source.FullName, '.properties')
    if (Test-Path -LiteralPath $propertiesPath) {
        $invertMatch = [regex]::Match((Read-ImportText $propertiesPath),
            '(?im)^\s*invert:\s*(?<value>\S+)\s*$')
        if ($invertMatch.Success) {
            $value = $invertMatch.Groups['value'].Value
            if (-not [bool]::TryParse($value, [ref]$inverted)) {
                throw "Sprite $name has invalid invert property: $value"
            }
        }
    }
    return $inverted
}

if (-not (Test-Path -LiteralPath $Disassembly -PathType Container)) {
    throw "Disassembly root not found: $Disassembly"
}

$importerProject = Join-Path $project 'tools\OracleImporter\OracleImporter.csproj'
if (-not $SkipBuild) {
    $importerBuildTimer = [Diagnostics.Stopwatch]::StartNew()
    $importerBuildOutput = @(
        & dotnet build $importerProject -t:Rebuild -p:Optimize=true --nologo --verbosity quiet 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw "Could not build the importer source host:`n$($importerBuildOutput -join "`n")"
    }
    Write-Host ('Optimized importer host build: {0:F3}s.' -f $importerBuildTimer.Elapsed.TotalSeconds)
}
$importerHost = Join-Path $project `
    'tools\OracleImporter\bin\Debug\net10.0\Oracles.Importer.dll'
if (-not (Test-Path -LiteralPath $importerHost -PathType Leaf)) {
    throw "Importer source host build did not produce: $importerHost"
}

function Start-AssemblySourceHost([string]$symbols = $assemblySymbols, [switch]$Coordinator) {
    # The coordinator owns the output lock and runs on the target .NET runtime.
    # Secondary clients use the same parsed repository for identical symbol sets.
    if (!$Coordinator -and $null -ne $workspace) { return $symbols }
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = 'dotnet'
    $start.Arguments = "`"$importerHost`" serve"
    $start.WorkingDirectory = $project
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.EnvironmentVariables['OOA_DISASSEMBLY_ROOT'] = (
        Resolve-Path -LiteralPath $Disassembly).Path
    $start.EnvironmentVariables['OOA_ASSEMBLY_SYMBOLS'] = $symbols
    $start.EnvironmentVariables['OOA_IMPORT_EXECUTION_ENVIRONMENT'] = (
        "$($PSVersionTable.PSEdition)/$($PSVersionTable.PSVersion)/$([Environment]::Version)/$([Globalization.CultureInfo]::CurrentCulture.Name)")
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    if (-not $process.Start()) {
        throw 'Could not start the importer source host.'
    }
    $ready = $process.StandardOutput.ReadLine()
    if ($ready -ne "READY`t2") {
        $errorText = $process.StandardError.ReadToEnd()
        $process.Dispose()
        throw "Importer source host did not start: '$ready' $errorText"
    }
    return $process
}

function Invoke-AssemblySourceHost(
    $HostProcess,
    [string]$Command,
    [string]$Payload = ''
) {
    $query = $Command -in @('NODES','LABEL_NODES','LABELS','DATA_DIRECTIVES','MACRO_INVOCATIONS','INSTRUCTIONS','CONSTANTS')
    if ($null -ne $workspace) {
        $symbols = if ($HostProcess -is [string]) { $HostProcess } else { $assemblySymbols }
        if ($query) { return $workspace.Nodes($symbols, $Command, $Payload) }
        switch ($Command) {
            'TEXT' { return $workspace.Text($symbols, $Payload) }
            'LABEL' { $fields = $Payload.Split([char]0); return $workspace.Label($symbols, $fields[0], $fields[1]) }
            'ASSERT' { return $workspace.AssertReadOnce() }
            'QUIT' { if ($HostProcess -is [string]) { return } }
        }
    }
    # The legacy JSON transport and coordinator both use paired request/reply lines.
    [Threading.Monitor]::Enter($HostProcess)
    try { $value = Send-AssemblyRequest $HostProcess $Command $Payload }
    finally { [Threading.Monitor]::Exit($HostProcess) }
    if ($query) { return ($value | ConvertFrom-Json) | Where-Object IsActive }
    if ($Command -eq 'QUIT' -and $HostProcess -ne $assemblySourceHost) {
        $HostProcess.WaitForExit()
        $HostProcess.Dispose()
    }
    return $value
}

function Send-AssemblyRequest($HostProcess, $Command, $Payload) {
    if ($HostProcess.HasExited) {
        throw "Importer source host exited with code $($HostProcess.ExitCode): " +
            $HostProcess.StandardError.ReadToEnd()
    }
    $encoding = [Text.UTF8Encoding]::new($false, $true)
    $encoded = [Convert]::ToBase64String($encoding.GetBytes($Payload))
    $HostProcess.StandardInput.WriteLine("$Command`t$encoded")
    $HostProcess.StandardInput.Flush()
    $response = $HostProcess.StandardOutput.ReadLine()
    if ($null -eq $response) {
        throw 'Importer source host ended without a response: ' +
            $HostProcess.StandardError.ReadToEnd()
    }
    $parts = $response.Split("`t", 2)
    if ($parts.Count -ne 2) {
        throw "Malformed importer source host response: '$response'"
    }
    $value = $encoding.GetString([Convert]::FromBase64String($parts[1]))
    if ($parts[0] -eq 'ERR') {
        throw $value
    }
    if ($parts[0] -ne 'OK') {
        throw "Unknown importer source host response: '$response'"
    }
    return $value
}

if (-not (Test-Path -LiteralPath $Rom)) {
    throw "ROM not found: $Rom"
}
$romBytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Rom))
if ($romBytes.Length -ne 1048576) {
    throw "Expected the 1 MiB US Oracle of Ages ROM, got $($romBytes.Length) bytes."
}
$hash = (Get-FileHash -LiteralPath $Rom -Algorithm MD5).Hash
$cleanUsHash = "C4639CC61C049E5A085526BB6CAC03BB"
if ($hash -ne $cleanUsHash) {
    throw "ROM hash $hash is not the supported clean US Oracle of Ages hash $cleanUsHash."
}

$stageOrdinal = 0
$workspace = $null
# Load from bytes so an interactive PowerShell session never locks the next build.
# Windows PowerShell and older pwsh versions use the source host's JSON transport.
if ([Environment]::Version.Major -ge 10) {
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($importerHost))
    $workspace = [Activator]::CreateInstance($assembly.GetType('Oracles.Importer.ImportWorkspace', $true),
        [object[]]@((Resolve-Path -LiteralPath $Disassembly).Path))
}
$assemblySourceHost = Start-AssemblySourceHost -Coordinator
$assemblyTextCache = @{}
# resolve tracked text by reference identity without scanning large source strings.
$assemblyTextPaths = [Runtime.CompilerServices.ConditionalWeakTable[string,string]]::new()
$assemblyNodeCache = @{}
$assemblyAnimationCache = @{}

function Read-NativePlacementRows([string]$root) {
    return @(Invoke-AssemblySourceHost $assemblySourceHost 'NATIVE_PLACEMENTS' $root | ConvertFrom-Json)
}

function Find-AssemblySourceLine(
    [string]$path, [int]$start, [int]$end, [string]$pattern, [int]$occurrence = 0
) {
    $fullPath = Resolve-ImportReadPath $path
    if ($null -ne $workspace) { return $workspace.FindLine($assemblySymbols, $fullPath, $start, $end, $pattern, $occurrence) }
    return [int](Invoke-AssemblySourceHost $assemblySourceHost 'SOURCE_LINE' (
        "$fullPath`0$start`0$end`0$pattern`0$occurrence"))
}

function Read-AssemblyNodeRange([string]$path, [int]$start, [int]$end) {
    $fullPath = Resolve-ImportReadPath $path
    if ($null -ne $workspace) { return $workspace.Range($assemblySymbols, $fullPath, $start, $end) }
    $json = Invoke-AssemblySourceHost $assemblySourceHost 'NODE_RANGE' "$fullPath`0$start`0$end"
    return @($json | ConvertFrom-Json)
}

function Resolve-ImportReadPath([string]$path) {
    if ([IO.Path]::IsPathRooted($path)) {
        return [IO.Path]::GetFullPath($path)
    }
    return [IO.Path]::GetFullPath((Join-Path $Disassembly $path))
}

function Read-ImportText([string]$path) {
    $fullPath = Resolve-ImportReadPath $path
    if ([IO.Path]::GetExtension($fullPath) -ieq '.s') {
        if (-not $assemblyTextCache.ContainsKey($fullPath)) {
            $assemblyTextCache[$fullPath] = Invoke-AssemblySourceHost `
                $assemblySourceHost 'TEXT' $fullPath
            $existingPath = $null
            if ($null -ne $workspace) { [void]$assemblyTextPaths.TryAdd($assemblyTextCache[$fullPath], $fullPath) }
            elseif (-not $assemblyTextPaths.TryGetValue($assemblyTextCache[$fullPath], [ref]$existingPath)) {
                $assemblyTextPaths.Add($assemblyTextCache[$fullPath], $fullPath)
            }
        }
        return $assemblyTextCache[$fullPath]
    }
    return [IO.File]::ReadAllText($fullPath)
}

function Read-ImportLines([string]$path) {
    $fullPath = Resolve-ImportReadPath $path
    if ([IO.Path]::GetExtension($fullPath) -ine '.s') {
        return [IO.File]::ReadAllLines($fullPath)
    }
    $text = Read-ImportText $fullPath
    $lines = [regex]::Split($text, "`r`n|`n|`r")
    if ($lines.Count -gt 0 -and $lines[$lines.Count - 1] -eq '') {
        return @($lines[0..($lines.Count - 2)])
    }
    return $lines
}

# the supported ROM is the non-Japanese US build. Assembly source still keeps
# both REGION_JP branches, so consumers which parse object rows directly must
# select the same branch rgbasm does before interpreting those rows.
function Select-CleanUsAssemblyLines([string[]]$lines) {
    $selected = [Collections.Generic.List[string]]::new()
    $conditionals = [Collections.Generic.List[object]]::new()
    $includeLine = $true

    foreach ($line in $lines) {
        if ($line -match '^\s*\.(?<directive>ifdef|ifndef)\s+(?<symbol>[A-Za-z0-9_]+)\s*$') {
            if ($Matches['symbol'] -ne 'REGION_JP') {
                throw "Unsupported clean-US assembly conditional: $line"
            }
            $conditionTrue = $Matches['directive'] -eq 'ifndef'
            $conditionals.Add([pscustomobject]@{
                ParentIncluded = $includeLine
                ConditionTrue = $conditionTrue
                SawElse = $false
            })
            $includeLine = $includeLine -and $conditionTrue
            continue
        }
        if ($line -match '^\s*\.else\s*$') {
            if ($conditionals.Count -eq 0) {
                throw "Unexpected clean-US assembly .else: $line"
            }
            $conditional = $conditionals[$conditionals.Count - 1]
            if ($conditional.SawElse) {
                throw "Duplicate clean-US assembly .else: $line"
            }
            $conditional.SawElse = $true
            $includeLine = $conditional.ParentIncluded -and
                -not $conditional.ConditionTrue
            continue
        }
        if ($line -match '^\s*\.endif\s*$') {
            if ($conditionals.Count -eq 0) {
                throw "Unexpected clean-US assembly .endif: $line"
            }
            $conditional = $conditionals[$conditionals.Count - 1]
            $conditionals.RemoveAt($conditionals.Count - 1)
            $includeLine = $conditional.ParentIncluded
            continue
        }
        if ($includeLine) {
            $selected.Add($line)
        }
    }

    if ($conditionals.Count -ne 0) {
        throw 'Clean-US assembly conditional was not closed.'
    }
    return $selected.ToArray()
}

function Read-AssemblyLabelBlock([string]$path, [string]$label) {
    $fullPath = Resolve-ImportReadPath $path
    if ([IO.Path]::GetExtension($fullPath) -ine '.s') {
        throw "Assembly label blocks require an .s source: $fullPath"
    }
    return Invoke-AssemblySourceHost `
        $assemblySourceHost 'LABEL' "$fullPath`0$label"
}

function Read-AssemblyNodeQuery(
    [string]$path,
    [string]$command,
    [string]$label = '',
    [string]$name = ''
) {
    $fullPath = Resolve-ImportReadPath $path
    if ([IO.Path]::GetExtension($fullPath) -ine '.s') {
        throw "Assembly node queries require an .s source: $fullPath"
    }
    $key = "$command`0$fullPath`0$label`0$name"
    if (-not $assemblyNodeCache.ContainsKey($key)) {
        $assemblyNodeCache[$key] = @(Invoke-AssemblySourceHost `
            $assemblySourceHost $command "$fullPath`0$label`0$name")
    }
    return @($assemblyNodeCache[$key])
}

function Read-AssemblyNodes([string]$path) {
    return Read-AssemblyNodeQuery $path 'NODES'
}

function Read-AssemblyLabelNodes([string]$path, [string]$label) {
    return Read-AssemblyNodeQuery $path 'LABEL_NODES' $label
}

function Read-AssemblyLabels([string]$path, [string]$name = '') {
    return Read-AssemblyNodeQuery $path 'LABELS' '' $name
}

function Read-AssemblyDataDirectives(
    [string]$path,
    [string]$label = '',
    [string]$name = ''
) {
    return Read-AssemblyNodeQuery $path 'DATA_DIRECTIVES' $label $name
}

function Read-AssemblyMacroInvocations(
    [string]$path,
    [string]$label = '',
    [string]$name = ''
) {
    return Read-AssemblyNodeQuery $path 'MACRO_INVOCATIONS' $label $name
}

function Read-AssemblyInstructions(
    [string]$path,
    [string]$label = '',
    [string]$name = ''
) {
    return Read-AssemblyNodeQuery $path 'INSTRUCTIONS' $label $name
}

function Read-AssemblyConstants(
    [string]$path,
    [string]$label = '',
    [string]$name = ''
) {
    return Read-AssemblyNodeQuery $path 'CONSTANTS' $label $name
}

function Resolve-AssemblySourceTextPath([string]$source) {
    $path = $null
    if ($assemblyTextPaths.TryGetValue($source, [ref]$path)) { return $path }
    return $null
}

function Get-AssemblyLabelBody([string]$source, [string]$label) {
    $sourcePath = Resolve-AssemblySourceTextPath $source
    if ($null -eq $sourcePath) {
        throw "Assembly label '$label' was requested from untracked source text."
    }
    return Read-AssemblyLabelBlock $sourcePath $label
}

function Convert-AssemblyInteger([string]$value) {
    # Use PowerShell's native numeric conversion on the common literal forms.
    if ($value -match '^\$[0-9a-f]{1,4}$') { return [int]($value -replace '^\$', '0x') }
    $trimmed = $value.Trim()
    if ($trimmed -match '^(?<sign>-?)\$(?<value>[0-9a-f]+)$') {
        $number = [Convert]::ToInt32($Matches['value'], 16)
        return $(if ($Matches['sign']) { -$number } else { $number })
    }
    if ($trimmed -match '^%(?<value>[01]+)$') { return [Convert]::ToInt32($Matches['value'], 2) }
    if ($trimmed -match '^-?[0-9]+$') { return [Convert]::ToInt32($trimmed, 10) }
    throw "Assembly operand is not an integer literal: '$value'."
}

function Read-AssemblyLiteralValues(
    [string]$path,
    [string]$label,
    [string]$directive = '.db'
) {
    $values = [Collections.Generic.List[int]]::new()
    foreach ($node in Read-AssemblyDataDirectives $path $label $directive) {
        foreach ($operand in $node.Operands) {
            $values.Add((Convert-AssemblyInteger $operand))
        }
    }
    return @($values)
}

function Convert-AssemblyOamCell($node) {
    $parts = $node.LiteralBytes
    if ($null -eq $parts -or $parts.Count -ne 4) {
        $parts = foreach ($operand in $node.Operands[0..3]) { Convert-AssemblyInteger $operand }
    }
    return $parts -join ','
}

function Convert-AssemblyAnimationFrame($node) {
    $bytes = $node.LiteralBytes
    if ($null -ne $bytes) {
        return @{ Duration = $bytes[0]; PointerOffset = $bytes[1]; Parameter = $bytes[2] }
    }
    return @{
        Duration = Convert-AssemblyInteger $node.Operands[0]
        PointerOffset = Convert-AssemblyInteger $node.Operands[1]
        Parameter = Convert-AssemblyInteger $node.Operands[2]
    }
}

function Read-AssemblyAnimationDefinitions(
    [string]$path,
    [string]$labelPattern,
    [bool]$stopAtNextAnimation = $false,
    [string[]]$continuePastParameterFF = @()
) {
    $cacheKey =
        "$(Resolve-ImportReadPath $path)`0$labelPattern`0$stopAtNextAnimation`0$($continuePastParameterFF -join ',')"
    if ($assemblyAnimationCache.ContainsKey($cacheKey)) {
        return $assemblyAnimationCache[$cacheKey]
    }
    $nodes = @(Read-AssemblyNodes $path)
    $labels = [Collections.Generic.List[object]]::new()
    $frameNodes = [Collections.Generic.List[object]]::new()
    $loopNodes = [Collections.Generic.List[object]]::new()
    $terminalNodes = [Collections.Generic.List[object]]::new()
    $labelRegex = "^$labelPattern`$"
    foreach ($node in $nodes) {
        if ($node.Kind -eq 'Label' -and $node.Name -match $labelRegex) {
            $labels.Add($node)
        } elseif ($node.Kind -eq 'Data' -and $node.Name -ieq '.db' -and $node.Operands.Count -ge 3) {
            $frameNodes.Add($node)
            if ($node.Operands[2] -ieq '$ff') { $terminalNodes.Add($node) }
        } elseif ($node.Kind -eq 'MacroInvocation' -and $node.Name -eq 'm_AnimationLoop') {
            $loopNodes.Add($node)
        }
    }
    $labelsByName = @{}
    $frameIndexByLabel = @{}
    $frameIndex = 0
    foreach ($label in $labels) {
        $labelsByName[$label.Name] = $label
        while ($frameIndex -lt $frameNodes.Count -and
            $frameNodes[$frameIndex].Offset -le $label.Offset) {
            $frameIndex++
        }
        $frameIndexByLabel[$label.Name] = $frameIndex
    }
    $result = @{}
    $loopIndex = 0
    $terminalIndex = 0
    for ($labelIndex = 0; $labelIndex -lt $labels.Count; $labelIndex++) {
        $label = $labels[$labelIndex]
        while ($loopIndex -lt $loopNodes.Count -and
            $loopNodes[$loopIndex].Offset -le $label.Offset) { $loopIndex++ }
        while ($terminalIndex -lt $terminalNodes.Count -and
            $terminalNodes[$terminalIndex].Offset -le $label.Offset) {
            $terminalIndex++
        }
        $loop = if ($loopIndex -lt $loopNodes.Count) {
            $loopNodes[$loopIndex]
        } else { $null }
        $terminal = if ($terminalIndex -lt $terminalNodes.Count) {
            $terminalNodes[$terminalIndex]
        } else { $null }
        $nextLabelIndex = $labelIndex + 1
        # native streams use both a suffix (partAnimation...Loop) and a
        # prefix (animationLoop19e13) for internal loop anchors. These labels
        # remain independently addressable; neither starts the next stream.
        while ($nextLabelIndex -lt $labels.Count -and
            ($labels[$nextLabelIndex].Name.EndsWith('Loop') -or
             $labels[$nextLabelIndex].Name.StartsWith('animationLoop', [StringComparison]::Ordinal))) {
            $nextLabelIndex++
        }
        $nextLabelOffset = if ($nextLabelIndex -lt $labels.Count) {
            $labels[$nextLabelIndex].Offset
        } else { [int]::MaxValue }
        if ($label.Name -in $continuePastParameterFF) {
            # this caller keeps animating through the signal and into the next labeled loop.
            if ($null -eq $loop -or $null -eq $terminal -or $terminal.Offset -ge $nextLabelOffset -or
                $loop.Offset -lt $nextLabelOffset) {
                throw "$($label.Name): expected parameter `$ff followed by an adjacent animation loop."
            }
            $usesLoop = $true
            $end = $loop.Offset
        } elseif ($stopAtNextAnimation) {
            $usesLoop = $null -ne $loop -and $loop.Offset -lt $nextLabelOffset
            $end = if ($usesLoop) { $loop.Offset } else { $nextLabelOffset }
        } else {
            # parameter $ff is a caller signal, not an animation jump. A
            # following loop in this same animation still controls playback
            # when the caller keeps animating (sparkle $84:$0a does).
            $usesLoop = $null -ne $loop -and
                ($loop.Offset -lt $nextLabelOffset -or
                 $null -eq $terminal -or $loop.Offset -lt $terminal.Offset)
            $end = if ($usesLoop) {
                $loop.Offset
            } elseif ($null -ne $terminal) {
                $terminal.Offset + $terminal.Length
            } else {
                $nextLabelOffset
            }
        }
        $startFrame = $frameIndexByLabel[$label.Name]
        $endFrame = $startFrame
        while ($endFrame -lt $frameNodes.Count -and
            $frameNodes[$endFrame].Offset -lt $end) { $endFrame++ }
        $frames = [Collections.Generic.List[object]]::new()
        for ($index = $startFrame; $index -lt $endFrame; $index++) {
            $frames.Add((Convert-AssemblyAnimationFrame $frameNodes[$index]))
        }
        if ($frames.Count -eq 0) { continue }
        $loopStart = 0
        if ($usesLoop) {
            $target = $loop.Operands[0]
            if (-not $labelsByName.ContainsKey($target)) {
                throw "$($label.Name) loops to missing animation label $target."
            }
            $targetStart = $labelsByName[$target].Offset
            if ($targetStart -ge $label.Offset -and $targetStart -le $end) {
                $loopStart = $frameIndexByLabel[$target] - $startFrame
            } elseif ($targetStart -lt $label.Offset) {
                $loopStart = $frames.Count
                for ($index = $frameIndexByLabel[$target];
                    $index -lt $endFrame; $index++) {
                    $frames.Add((Convert-AssemblyAnimationFrame $frameNodes[$index]))
                }
            }
        }
        $result[$label.Name] = @{ Frames = @($frames); LoopStart = $loopStart }
    }
    $assemblyAnimationCache[$cacheKey] = $result
    return $result
}

function Write-GeneratedTable([object[]]$arguments) {
    if ($arguments.Count -lt 2) {
        throw "Write-GeneratedTable requires a destination path and rows; got " +
            "$($arguments.Count) argument(s) from " +
            "$($MyInvocation.ScriptName):$($MyInvocation.ScriptLineNumber)."
    }
    $path = [string]$arguments[0]
    $rows = @(foreach ($value in $arguments[1..($arguments.Count - 1)]) {
        foreach ($row in $value) { [string]$row }
    })
    $text = if ($rows.Count -eq 0) { '' } else { ($rows -join "`n") + "`n" }
    Write-AssetBytes $path ([Text.Encoding]::UTF8.GetBytes($text))
}

function Write-GeneratedGrayscalePng(
    [string]$path, [int]$width, [int]$height, [byte[]]$pixels
) {
    if ($null -ne $workspace) {
        $workspace.WritePng($stageOrdinal, $path, $width, $height, $pixels)
        return
    }
    [void](Invoke-AssemblySourceHost $assemblySourceHost 'PNG_GRAYSCALE' (
        "$path`0$width`0$height`0$([Convert]::ToBase64String($pixels))"))
}

function Write-GeneratedBytes([object[]]$arguments) {
    if ($arguments.Count -lt 2) {
        throw "Write-GeneratedBytes requires a destination path and bytes; got " +
            "$($arguments.Count) argument(s) from " +
            "$($MyInvocation.ScriptName):$($MyInvocation.ScriptLineNumber)."
    }
    $path = [string]$arguments[0]
    if ($arguments.Count -eq 2 -and $arguments[1] -is [byte[]]) {
        $bytes = $arguments[1]
    } else {
        $bytes = [Collections.Generic.List[byte]]::new()
        foreach ($value in $arguments[1..($arguments.Count - 1)]) {
            foreach ($byte in $value) {
                $bytes.Add([byte]$byte)
            }
        }
    }
    Write-AssetBytes $path $bytes
}

function Write-GeneratedBatch([Collections.Generic.Dictionary[string,byte[]]]$files) {
    if ($null -ne $workspace) { $workspace.WriteBatch($stageOrdinal, $files); return }
    foreach ($entry in $files.GetEnumerator()) { Write-AssetBytes $entry.Key $entry.Value }
}

function Write-AssetBytes([string]$path, [byte[]]$bytes) {
    if ($null -ne $workspace) { $workspace.Write($stageOrdinal, $path, $bytes); return }
    $parent = [IO.Path]::GetDirectoryName($path)
    if ($parent -and ![IO.Directory]::Exists($parent)) { [void][IO.Directory]::CreateDirectory($parent) }
    [IO.File]::WriteAllBytes($path, $bytes)
}

function Read-AssemblyDwTables(
    [string]$path,
    [string]$tableLabelPattern,
    [string]$entryPattern
) {
    $tables = @{}
    $aliases = [Collections.Generic.List[string]]::new()
    foreach ($node in Read-AssemblyNodes $path) {
        if ($node.Kind -eq 'Label') {
            if ($node.Name -match "^$tableLabelPattern`$") {
                if ($aliases.Count -gt 0 -and
                    $tables.ContainsKey($aliases[0])) {
                    $aliases.Clear()
                }
                $aliases.Add($node.Name)
            } else {
                $aliases.Clear()
            }
            continue
        }
        if ($aliases.Count -gt 0 -and $node.Kind -eq 'Data' -and
            $node.Name -ieq '.dw' -and
            $node.Operands.Count -gt 0 -and
            $node.Operands[0] -match "^$entryPattern") {
            foreach ($alias in $aliases) {
                if (-not $tables.ContainsKey($alias)) {
                    $tables[$alias] = [Collections.Generic.List[string]]::new()
                }
                $tables[$alias].Add($Matches[0])
            }
        }
    }
    return $tables
}

function Copy-GeneratedFile([string]$relativeSource, [string]$relativeDestination,
        [string]$outputRoot = $destination) {
    $source = [IO.Path]::Combine($Disassembly, ($relativeSource -replace '\\', '/'))
    $target = [IO.Path]::Combine($outputRoot, ($relativeDestination -replace '\\', '/'))
    Copy-GeneratedAsset $source $target
}

function Copy-GeneratedAsset([string]$literalPath, [string]$destination) {
    $source = $literalPath
    $target = $destination
    if (-not [IO.File]::Exists($source)) {
        throw "Disassembly asset not found: $source"
    }
    if ($null -ne $workspace) { $workspace.Write($stageOrdinal, $target, [IO.File]::ReadAllBytes($source)); return }
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    if ([IO.File]::Exists($target)) {
        $attributes = [IO.File]::GetAttributes($target)
        if (($attributes -band [IO.FileAttributes]::ReadOnly) -ne 0) {
            [IO.File]::SetAttributes($target, $attributes -band (-bnot [IO.FileAttributes]::ReadOnly))
        }
    }
    [IO.File]::Copy($source, $target, $true)
}
