function Build-InteractionPresentation([string]$game) {
$interactionAnimationPath =
    Join-Path $Disassembly "data\$game\interactionAnimations.s"
$npcAnimationTables = Read-AssemblyDwTables $interactionAnimationPath 'interaction[0-9a-f]{2}Animations' 'interactionAnimation[0-9a-f]+'
# keep the per-label tables as an exported stage result for strict consumers;
# the contiguous stream below additionally supports original cross-label offsets.
$npcOamPointerTables = Read-AssemblyDwTables $interactionAnimationPath 'interaction[0-9a-f]{2}OamDataPointers' 'interactionOamData[0-9a-f]+'
$interactionAnimationNodes = @(Read-AssemblyNodes $interactionAnimationPath)
$npcOamPointerStarts = @{}
$npcOamPointers = [Collections.Generic.List[string]]::new()
foreach ($node in $interactionAnimationNodes) {
    if ($node.Kind -eq 'Label' -and
        $node.Name -match '^interaction[0-9a-f]{2}OamDataPointers$') {
        # these labels are views into one contiguous pointer stream. An
        # animation may index past the next label; INTERAC_ACCESSORY animation
        # $03 does this to reach its two-cell held-item OAM composition.
        $npcOamPointerStarts[$node.Name] = $npcOamPointers.Count
        continue
    }
    if ($node.Kind -eq 'Data' -and $node.Name -ieq '.dw' -and
        $node.Operands.Count -eq 1 -and
        $node.Operands[0] -match '^interactionOamData[0-9a-f]+$') {
        $npcOamPointers.Add($node.Operands[0])
    }
}
# both dekuScrub.s handlers keep calling interactionAnimateAsNpc after the
# $ff frame. Animations $01/$03 fall through to the raised/hidden idle loops.
$scrub = $npcAnimationTables['interactiond6Animations']
$npcAnimationDefinitions = Read-AssemblyAnimationDefinitions `
    $interactionAnimationPath 'interactionAnimation[0-9a-f]+(?:Loop)?' -continuePastParameterFF @($scrub[1], $scrub[3])

$npcOamBlocks = @{}
$interactionOamPath =
    Join-Path $Disassembly "data\$game\interactionOamData.s"
$interactionOamNodes = @(Read-AssemblyNodes $interactionOamPath)
$oamDataByLabel = @{}
foreach ($node in $interactionOamNodes) {
    $label = $node.EnclosingGlobalLabel
    if ($node.Kind -ne 'Data' -or $node.Name -ine '.db' -or
        $label -notmatch '^interactionOamData[0-9a-f]+$') { continue }
    if ($null -eq $oamDataByLabel[$label]) {
        $oamDataByLabel[$label] = [Collections.Generic.List[object]]::new()
    }
    $oamDataByLabel[$label].Add($node)
}
foreach ($label in $oamDataByLabel.Keys) {
    $dataLines = $oamDataByLabel[$label]
    if ($dataLines.Count -eq 0) { continue }
    $count = Convert-AssemblyInteger $dataLines[0].Operands[0]
    $blocks = [Collections.Generic.List[string]]::new()
    for ($index = 1; $index -le $count -and $index -lt $dataLines.Count; $index++) {
        if ($dataLines[$index].Operands.Count -lt 4) { continue }
        $blocks.Add((Convert-AssemblyOamCell $dataLines[$index]))
    }
    $npcOamBlocks[$label] = $blocks -join ';'
}

    return @{ Tables=$npcAnimationTables; OamTables=$npcOamPointerTables; Starts=$npcOamPointerStarts; Pointers=$npcOamPointers; Definitions=$npcAnimationDefinitions; Blocks=$npcOamBlocks }
}

# All consumers use the same immutable pointer streams and parsed OAM.
$presentations = @{ ages = Build-InteractionPresentation 'ages'; seasons = Build-InteractionPresentation 'seasons' }
function Read-InteractionPresentation([ValidateSet('ages', 'seasons')][string]$game) {
    return $presentations[$game]
}

function Format-NpcAnimationFrame($frame, [string]$oam) {
    $metadata = "$($frame.Duration)"
    if ([int]$frame.Parameter -ne 0) { $metadata += ",$($frame.Parameter)" }
    return "$metadata@$oam"
}

function Join-NpcAnimationFrames($frames, [int]$loopStart) {
    $encoded = $frames -join '|'
    if ($loopStart -gt 0) { $encoded += "~$loopStart" }
    return $encoded
}

function Resolve-InteractionPresentation($data, [int]$interactionId, [int]$animationIndex, [int]$animationTableId = -1) {
    $hex = $interactionId.ToString('x2')
    $tableHex = if ($animationTableId -lt 0) { $hex } else { $animationTableId.ToString('x2') }
    $animationKey = "interaction${tableHex}Animations"
    $pointerKey = "interaction${hex}OamDataPointers"
    if ($null -eq $data.Tables[$animationKey] -or
        $null -eq $data.Starts[$pointerKey]) { return '' }
    $animations = $data.Tables[$animationKey]
    if ($animationIndex -lt 0 -or $animationIndex -ge $animations.Count) { return '' }
    $animationLabel = $animations[$animationIndex]
    if ($null -eq $data.Definitions[$animationLabel]) { return '' }
    $definition = $data.Definitions[$animationLabel]
    $pointerStart = $data.Starts[$pointerKey]
    $resolvedFrames = [Collections.Generic.List[string]]::new()
    foreach ($frame in $definition.Frames) {
        $pointerIndex = [int]($frame.PointerOffset / 2)
        $absolutePointerIndex = $pointerStart + $pointerIndex
        if ($pointerIndex -lt 0 -or
            $absolutePointerIndex -ge $data.Pointers.Count) { continue }
        $oamLabel = $data.Pointers[$absolutePointerIndex]
        $oam = if ($null -ne $data.Blocks[$oamLabel]) { $data.Blocks[$oamLabel] } else { '' }
        $resolvedFrames.Add((Format-NpcAnimationFrame $frame $oam))
    }
    return Join-NpcAnimationFrames $resolvedFrames $definition.LoopStart
}
