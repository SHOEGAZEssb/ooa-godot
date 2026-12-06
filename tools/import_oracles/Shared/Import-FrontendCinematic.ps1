param([string]$game, [string]$destination)
$seasons = $game -eq 'seasons'
$tableSource = if ($seasons) { 'code/bank3Cutscenes.s' } else { 'ages.s' }
$triforceSource = if ($seasons) { 'bank3Cutscenes.data_5951' } else { 'bank3f.data_5951' }
$inputSource = if ($seasons) { $tableSource } else { 'code/ages/cutscenes/bank10.s' }
# The retail frontend is an application-owned state machine, but its actor
# compositions and ordered sequences are ROM data. Export only the records the
# selected US dispatch reaches.
$frontendBank3Path = Join-Path $Disassembly 'code\bank3Cutscenes.s'
$frontendBank0Path = Join-Path $Disassembly 'code\bank0.s'
$frontendBank1Path = Join-Path $Disassembly 'code\bank1.s'
$frontendBank10Path = if ($seasons) { $frontendBank3Path } else { Join-Path $Disassembly 'code\ages\cutscenes\bank10.s' }
$frontendUncmpGfxHeadersPath = Join-Path $Disassembly `
    "data\$game\uncmpGfxHeaders.s"
$frontendTablePath = if ($seasons) { $frontendBank3Path } else { Join-Path $Disassembly 'ages.s' }
$frontendInteractionAnimationPath =
    Join-Path $Disassembly "data\$game\interactionAnimations.s"
$frontendInteractionOamPath =
    Join-Path $Disassembly "data\$game\interactionOamData.s"
$frontendSpecialObjectAnimationPath =
    Join-Path $Disassembly "data\$game\specialObjectAnimationData.s"
$frontendSpecialObjectOamPath =
    Join-Path $Disassembly "data\$game\specialObjectOamData.s"
$frontendBirdPath = Join-Path $Disassembly `
    'object_code\common\interactions\introBird.s'
$frontendCloudPath = Join-Path $Disassembly `
    'object_code\common\interactions\titlescreenClouds.s'
$frontendHorseInteractionPath = Join-Path $Disassembly `
    'object_code\ages\interactions\introSprite.s'
$frontendInteractionDataPath = Join-Path $Disassembly `
    "data\$game\interactionData.s"
$frontendBank3Source = Read-ImportText $frontendBank3Path

function Read-FrontendOamParts([string]$path, [string]$label) {
    $data = @(Read-AssemblyDataDirectives $path $label '.db')
    if ($data.Count -eq 0 -or $data[0].Operands.Count -ne 1) {
        throw "$path`:$label has no single-byte OAM count."
    }
    $count = Convert-AssemblyInteger $data[0].Operands[0]
    $parts = @($data | Select-Object -Skip 1 -First $count)
    if ($parts.Count -ne $count) {
        throw "$path`:$label declares $count OAM parts but contains $($parts.Count)."
    }
    return ($parts | ForEach-Object {
        if ($_.Operands.Count -ne 4) {
            throw "$($_.Path):$($_.Line): malformed frontend OAM part in $label."
        }
        (($_.Operands | ForEach-Object {
            (Convert-AssemblyInteger $_).ToString('x2')
        }) -join ',')
    }) -join ';'
}

$frontendStaticOamRows = [Collections.Generic.List[string]]::new()
$frontendStaticOamRows.Add(
    '# layout`tpart`ty`tx`ttile`tattributes`tsource-label`tsource')
$layouts = @(
    @{ Name = 'closeup-touchup'; Label = 'linkOnHorseCloseupSprites_2' },
    @{ Name = 'castle-touchup'; Label = 'introTempleSprites' })
$layouts += if ($seasons) { @{ Name = 'riding-touchup'; Label = 'linkOnHorseCloseupSprites_1' } } else { @{ Name = 'front-facing-link'; Label = 'linkOnHorseFacingCameraSprite' } }
foreach ($layout in $layouts) {
    $data = @(Read-AssemblyDataDirectives `
        $frontendTablePath $layout.Label '.db')
    if ($data.Count -eq 0) {
        throw "Could not parse frontend static OAM $($layout.Label)."
    }
    $count = Convert-AssemblyInteger $data[0].Operands[0]
    $parts = @($data | Select-Object -Skip 1 -First $count)
    if ($parts.Count -ne $count) {
        throw "$($layout.Label) declares $count parts, parsed $($parts.Count)."
    }
    for ($part = 0; $part -lt $parts.Count; $part++) {
        $values = @($parts[$part].Operands | ForEach-Object {
            Convert-AssemblyInteger $_
        })
        if ($values.Count -ne 4) {
            throw "Malformed static frontend OAM part in $($layout.Label)."
        }
        $frontendStaticOamRows.Add(
            "$($layout.Name)`t$part`t$($values[0].ToString('x2'))`t" +
            "$($values[1].ToString('x2'))`t$($values[2].ToString('x2'))`t" +
            "$($values[3].ToString('x2'))`t$($layout.Label)`t" +
            "${tableSource}:$($layout.Label)")
    }
}
if ($frontendStaticOamRows.Count -ne $(if ($seasons) { 65 } else { 46 })) {
    throw "Unexpected static frontend OAM part count: $($frontendStaticOamRows.Count - 1)."
}
Write-GeneratedTable(
    (Join-Path $destination 'intro\static_oam.tsv'),
    $frontendStaticOamRows)

$frontendAnimationDefinitions = Read-AssemblyAnimationDefinitions `
    $frontendInteractionAnimationPath `
    'interactionAnimation[0-9a-f]+(?:Loop)?' $true
$frontendAnimationRows = [Collections.Generic.List[string]]::new()
$frontendAnimationRows.Add(
    '# kind`tindex`tduration`tloop-start`tparameter`tbase-palette`tsource-tile-offset`tsource-inverted`toam-parts`tsource')

function Add-FrontendInteractionAnimation(
    [string]$kind,
    [string]$animationTable,
    [int]$animationIndex,
    [string]$oamTable,
    [int]$basePalette,
    [int]$sourceTileOffset,
    [bool]$sourceInverted
) {
    $animationLabels = @(Read-AssemblyDataDirectives `
        $frontendInteractionAnimationPath $animationTable '.dw' |
        ForEach-Object { $_.Operands[0] })
    $oamLabels = @(Read-AssemblyDataDirectives `
        $frontendInteractionAnimationPath $oamTable '.dw' |
        ForEach-Object { $_.Operands[0] })
    if ($animationIndex -ge $animationLabels.Count) {
        throw "$animationTable has no animation index $animationIndex for $kind."
    }
    $animationLabel = $animationLabels[$animationIndex]
    if (-not $frontendAnimationDefinitions.ContainsKey($animationLabel)) {
        throw "Could not parse frontend animation $animationLabel for $kind."
    }
    $definition = $frontendAnimationDefinitions[$animationLabel]
    $frames = @($definition.Frames)
    for ($frame = 0; $frame -lt $frames.Count; $frame++) {
        $oamIndex = $frames[$frame].PointerOffset / 2
        if ($oamIndex -ge $oamLabels.Count) {
            throw "$kind frame $frame selects missing $oamTable index $oamIndex."
        }
        $parts = Read-FrontendOamParts `
            $frontendInteractionOamPath $oamLabels[$oamIndex]
        $frontendAnimationRows.Add(
            "$kind`t$frame`t$($frames[$frame].Duration)`t" +
            "$($definition.LoopStart)`t" +
            "$($frames[$frame].Parameter.ToString('x2'))`t$basePalette`t" +
            "$($sourceTileOffset.ToString('x2'))`t$([int]$sourceInverted)`t$parts`t" +
            "data/$game/interactionAnimations.s:$animationLabel")
    }
}

$frontendSpecialObjectAnimationSource =
    Read-ImportText $frontendSpecialObjectAnimationPath
$frontendLinkGfxBlock = [regex]::Match(
    $frontendSpecialObjectAnimationSource,
    '(?ms)^specialObject00GfxPointers:(?<body>.*?)(?=^specialObject00AnimationDataPointers:)')
$frontendLinkGfxEntries = if ($frontendLinkGfxBlock.Success) {
    @([regex]::Matches(
        $frontendLinkGfxBlock.Groups['body'].Value,
        'm_SpecialObjectGfxPointer \$(?<oam>[0-9a-f]{2}) spr_link \$(?<offset>[0-9a-f]{4}) \$(?<size>[0-9a-f]{2})'))
} else { @() }
$frontendLinkAnimationPointers = @(Read-AssemblyDataDirectives `
    $frontendSpecialObjectAnimationPath `
    'specialObject08AnimationDataPointers' '.dw' |
    ForEach-Object { $_.Operands[0] })
$frontendLinkOamPointers = @(Read-AssemblyDataDirectives `
    $frontendSpecialObjectAnimationPath `
    'specialObject09OamDataPointers' '.dw' |
    ForEach-Object { $_.Operands[0] })
if ($frontendLinkGfxEntries.Count -lt $(if ($seasons) { 0xf8 } else { 0x100 }) -or
    $frontendLinkAnimationPointers.Count -ne 23 -or
    $frontendLinkOamPointers.Count -ne 48) {
    throw 'Could not resolve the shared Link/cutscene graphics, animation, and OAM tables.'
}

function Read-FrontendSpecialObjectAnimation([string]$label) {
    $definition = [regex]::Match(
        $frontendSpecialObjectAnimationSource,
        "(?ms)^$([regex]::Escape($label)):\s*(?<body>.*?)(?=^animationData[0-9a-f]+:|^specialObject00OamDataPointers:)")
    if (-not $definition.Success) {
        throw "Could not parse frontend special-object animation $label."
    }
    $body = $definition.Groups['body'].Value
    $matches = @([regex]::Matches(
        $body,
        '(?m)^\s*\.db \$(?<duration>[0-9a-f]{2}) \$(?<graphics>[0-9a-f]{2}) \$(?<parameter>[0-9a-f]{2})'))
    if ($matches.Count -eq 0) {
        throw "Frontend special-object animation $label has no frames."
    }
    $loopStart = 0
    $loop = [regex]::Match(
        $body,
        '(?m)^\s*m_AnimationLoop\s+(?<target>[A-Za-z0-9_]+)\s*$')
    if ($loop.Success -and $loop.Groups['target'].Value -ne $label) {
        $target = [regex]::Match(
            $body,
            "(?m)^$([regex]::Escape($loop.Groups['target'].Value)):\s*$")
        if (-not $target.Success) {
            throw "$label loops to missing local label $($loop.Groups['target'].Value)."
        }
        $loopStart = @($matches | Where-Object { $_.Index -lt $target.Index }).Count
    } elseif (-not $loop.Success -and
        $matches[-1].Groups['parameter'].Value -eq 'ff') {
        # Terminal special-object frames retain their last loaded graphics.
        $loopStart = $matches.Count - 1
    }
    return @{
        Frames = @($matches | ForEach-Object {
            @{
                Duration = [Convert]::ToInt32($_.Groups['duration'].Value, 16)
                Graphics = [Convert]::ToInt32($_.Groups['graphics'].Value, 16)
                Parameter = [Convert]::ToInt32($_.Groups['parameter'].Value, 16)
            }
        })
        LoopStart = $loopStart
    }
}

function Add-FrontendLinkAnimation([string]$kind, [int]$animationIndex) {
    if ($animationIndex -ge $frontendLinkAnimationPointers.Count) {
        throw "SPECIALOBJECT_LINK_CUTSCENE has no animation $animationIndex for $kind."
    }
    $animationLabel = $frontendLinkAnimationPointers[$animationIndex]
    $definition = Read-FrontendSpecialObjectAnimation $animationLabel
    $frames = @($definition.Frames)
    for ($frame = 0; $frame -lt $frames.Count; $frame++) {
        $graphicsIndex = $frames[$frame].Graphics
        if ($graphicsIndex -ge $frontendLinkGfxEntries.Count) {
            throw "$kind frame $frame selects missing Link graphics index $graphicsIndex."
        }
        $graphics = $frontendLinkGfxEntries[$graphicsIndex]
        $oamIndex = [Convert]::ToInt32(
            $graphics.Groups['oam'].Value, 16)
        $byteOffset = [Convert]::ToInt32(
            $graphics.Groups['offset'].Value, 16)
        if (($byteOffset -band 0x0f) -ne 0 -or
            $oamIndex -ge $frontendLinkOamPointers.Count) {
            throw "$kind frame $frame has an invalid source offset or OAM index."
        }
        $parts = Read-FrontendOamParts `
            $frontendSpecialObjectOamPath $frontendLinkOamPointers[$oamIndex]
        $frontendAnimationRows.Add(
            "$kind`t$frame`t$($frames[$frame].Duration)`t" +
            "$($definition.LoopStart)`t" +
            "$($frames[$frame].Parameter.ToString('x2'))`t0`t" +
            "$(($byteOffset / 16).ToString('x3'))`t1`t$parts`t" +
            "data/$game/specialObjectAnimationData.s:$animationLabel")
    }
}

foreach ($subid in 0..$(if ($seasons) { 5 } else { 6 })) {
    Add-FrontendInteractionAnimation `
        "horse-$subid" 'interaction75Animations' $subid `
        'interaction75OamDataPointers' 0 0x00 $true
}
$introOamTable = if ($seasons) { 'interaction4aOamDataPointers' } else { 'interaction73OamDataPointers' }
Add-FrontendInteractionAnimation `
    'triforce' 'interaction4aAnimations' 0 $introOamTable 6 0x00 $true
Add-FrontendInteractionAnimation `
    'triforce-glow' 'interaction4aAnimations' 5 $introOamTable 4 0x06 $true
Add-FrontendInteractionAnimation `
    'tree-branches' 'interaction4aAnimations' 6 $introOamTable 4 0x00 $false
foreach ($subid in 0..3) {
    Add-FrontendInteractionAnimation `
        "cloud-$subid" 'interactiond2Animations' $subid `
        'interactiond2OamDataPointers' 2 0x00 $false
}
foreach ($animation in 0..1) {
    Add-FrontendInteractionAnimation `
        "bird-$animation" 'interactiond3Animations' $animation `
        'interactiond3OamDataPointers' 3 0x1a $false
}
Add-FrontendLinkAnimation 'temple-link-walk' 0
Add-FrontendLinkAnimation 'temple-link-rise' 4
Add-FrontendLinkAnimation 'temple-link-fall' 5
# INTERAC_SPARKLE $06: header $3a at spr_link+$1c00, tile $14,
# palette 4, animation 2. Keep the subid dispatch checked at import time.
$templeSparkleRows = @(Read-AssemblyMacroInvocations `
    $frontendInteractionDataPath 'interaction84SubidData' 'm_InteractionSubidData')
if ($templeSparkleRows.Count -ne $(if ($seasons) { 11 } else { 16 }) -or
    ($templeSparkleRows[6].Operands -join ',') -ine $(if ($seasons) { '$2e,$14,$52' } else { '$3a,$14,$42' })) {
    throw "Unexpected $game temple INTERAC_SPARKLE `$06 graphics, tile or palette."
}
Add-FrontendInteractionAnimation `
    'temple-orb' $(if ($seasons) { 'interaction84Animations' } else { 'interactiondeAnimations' }) 2 'interaction84OamDataPointers' $(if ($seasons) { 5 } else { 4 }) 0x1d4 $true
if ($frontendAnimationRows.Count -lt 50) {
    throw "Expected at least 49 frontend animation frames, got $($frontendAnimationRows.Count - 1)."
}
Write-GeneratedTable(
    (Join-Path $destination 'intro\animations.tsv'),
    $frontendAnimationRows)

$frontendSequenceRows = [Collections.Generic.List[string]]::new()
$frontendSequenceRows.Add(
    '# sequence`tindex`tvalue-a`tvalue-b`tsource')
$templeAnimationSetup = [regex]::Match(
    $frontendBank3Source,
    '(?ms)^introCinematic_inTemple_state0:.*?\.ifdef ROM_AGES\s+ld a,\$(?<group>[0-9a-f]{2})\s+\.else\s+ld a,\$(?<seasons>[0-9a-f]{2})\s+\.endif\s+ld \(wTilesetAnimation\),a\s+call loadAnimationData')
if (-not $templeAnimationSetup.Success) {
    throw "Could not parse the $game temple background-animation load."
}
$templeAnimationGroup = [Convert]::ToInt32(
    $templeAnimationSetup.Groups[$(if ($seasons) { 'seasons' } else { 'group' })].Value, 16)
$frontendSequenceRows.Add(
    "temple-background-animation`t0`t$templeAnimationGroup`t0`t" +
    'code/bank3Cutscenes.s:introCinematic_inTemple_state0/loadAnimationData')
$templeInput = @(Read-AssemblyMacroInvocations `
    $frontendBank10Path 'templeIntro_simulatedInput' 'dwb')
if ($templeInput.Count -ne 18) {
    throw "Expected 18 temple simulated-input records, got $($templeInput.Count)."
}
for ($index = 0; $index -lt $templeInput.Count; $index++) {
    $duration = Convert-AssemblyInteger $templeInput[$index].Operands[0]
    $pressed = if ($templeInput[$index].Operands[1] -ieq 'BTN_UP') { 1 } else { 0 }
    if ($pressed -eq 0 -and $templeInput[$index].Operands[1] -ne '$00') {
        throw "Unsupported temple simulated input '$($templeInput[$index].Operands[1])'."
    }
    $frontendSequenceRows.Add(
        "temple-input`t$index`t$duration`t$pressed`t" +
        "${inputSource}:templeIntro_simulatedInput")
}

$triforceTimingData = @(Read-AssemblyDataDirectives `
    $frontendTablePath 'data_5951' '.db' |
    ForEach-Object { $_.Operands } |
    ForEach-Object { Convert-AssemblyInteger $_ })
if ($triforceTimingData.Count -ne 12) {
    throw "Expected 12 Triforce timing bytes, got $($triforceTimingData.Count)."
}
for ($index = 0; $index -lt $triforceTimingData.Count; $index++) {
    $frontendSequenceRows.Add(
        "triforce-timing`t$index`t$($triforceTimingData[$index])`t0`t${tableSource}:data_5951")
}
$templeLinkSource = Join-Path $Disassembly "object_code\$game\specialObjects\linkInCutscene.s"
foreach ($oscillation in 0..1) {
    $deltas = @(Read-AssemblyDataDirectives `
        $templeLinkSource "linkCutscene_zOscillation$oscillation" '.db' |
        ForEach-Object { $_.Operands } |
        ForEach-Object { Convert-AssemblyInteger $_ })
    if ($deltas.Count -ne 8) { throw "Expected eight Link Z deltas for table $oscillation." }
    for ($index = 0; $index -lt $deltas.Count; $index++) {
        $frontendSequenceRows.Add(
            "temple-link-z-$oscillation`t$index`t$($deltas[$index])`t0`t" +
            "object_code/$game/specialObjects/linkInCutscene.s:linkCutscene_zOscillation$oscillation")
    }
}
# introCinematic_inTemple_state0 spawns subids 2, 1, 0 at X $30, $50,
# $70 respectively. The interaction dispatch then selects data_5951 indices
# 10/11 for the outer pieces and 0/1 for the center piece.
$triforcePositions = @(@(0x19, 0x70), @(0x19, 0x50), @(0x19, 0x30))
$triforceDelayIndices = @(10, 0, 10)
$triforceMoveIndices = @(11, 1, 11)
$triforceAngles = @(0x18, 0x00, 0x08)
for ($subid = 0; $subid -lt 3; $subid++) {
    $frontendSequenceRows.Add(
        "triforce-position`t$subid`t$($triforcePositions[$subid][0])`t" +
        "$($triforcePositions[$subid][1])`t" +
        'code/bank3Cutscenes.s:introCinematic_inTemple_state0@nextTriforce')
    $delay = $triforceTimingData[$triforceDelayIndices[$subid]]
    $move = $triforceTimingData[$triforceMoveIndices[$subid]]
    $packedMotion = $triforceAngles[$subid] -bor ($move -shl 8)
    $frontendSequenceRows.Add(
        "triforce-motion`t$subid`t$delay`t$packedMotion`t" +
        'object_code/common/interactions/introSprites1.s:introSpriteTriforceSubid/' +
        $triforceSource)
}

$waveSineData = @(Get-MenuLocalData `
    $frontendBank1Path 'initWaveScrollValues_body' '@sineWave' '.db' |
    ForEach-Object { $_.Operands } |
    ForEach-Object { Convert-AssemblyInteger $_ })
if ($waveSineData.Count -ne 32) {
    throw "Expected 32 source wave coefficients, got $($waveSineData.Count)."
}
for ($index = 0; $index -lt $waveSineData.Count; $index++) {
    $frontendSequenceRows.Add(
        "temple-wave-sine`t$index`t$($waveSineData[$index])`t0`t" +
        'code/bank1.s:initWaveScrollValues_body@sineWave')
}

$titleSizes = @(Read-AssemblyDataDirectives `
    $frontendBank3Path 'introCinematic_preTitlescreen_titleSizeData' '.db')
$titleSizeValues = @($titleSizes | ForEach-Object { $_.Operands } |
    ForEach-Object { Convert-AssemblyInteger $_ })
if ($titleSizeValues.Count -ne 8) {
    throw "Expected eight pre-title reveal sizes, got $($titleSizeValues.Count)."
}
for ($index = 0; $index -lt $titleSizeValues.Count; $index++) {
    $frontendSequenceRows.Add(
        "title-size`t$index`t$($titleSizeValues[$index])`t0`t" +
        'code/bank3Cutscenes.s:introCinematic_preTitlescreen_titleSizeData')
}

$birdRecords = @(Get-MenuLocalData `
    $frontendBirdPath 'interactionCoded3' `
    '@birdPositionsAndAppearanceDelays' '.db')
if ($birdRecords.Count -ne 8 -or
    $birdRecords.Where({ $_.Operands.Count -ne 3 }).Count -ne 0) {
    throw 'Expected eight three-byte intro-bird position/delay records.'
}
for ($index = 0; $index -lt $birdRecords.Count; $index++) {
    $record = @($birdRecords[$index].Operands | ForEach-Object {
        Convert-AssemblyInteger $_
    })
    $frontendSequenceRows.Add(
        "bird-position`t$index`t$($record[0])`t" +
        "$($record[1] -bor ($record[2] -shl 8))`t" +
        'object_code/common/interactions/introBird.s:@birdPositionsAndAppearanceDelays')
}
$cloudRecords = @(Get-MenuLocalData `
    $frontendCloudPath 'interactionCoded2' '@positions' '.db')
if ($cloudRecords.Count -ne 4 -or
    $cloudRecords.Where({ $_.Operands.Count -ne 2 }).Count -ne 0) {
    throw 'Expected four two-byte title-cloud position records.'
}
for ($index = 0; $index -lt $cloudRecords.Count; $index++) {
    $record = @($cloudRecords[$index].Operands | ForEach-Object {
        Convert-AssemblyInteger $_
    })
    $frontendSequenceRows.Add(
        "cloud-position`t$index`t$($record[0])`t$($record[1])`t" +
        'object_code/common/interactions/titlescreenClouds.s:@positions')
}

if (-not $seasons) {
    & (Join-Path $PSScriptRoot '../Ages/Add-FrontendHorseSequences.ps1')
} else {
    # Interaction $75 subids $01/$02 share position, speed, and the five-event horse stop.
    $source = 'object_code/seasons/interactions/75.s'
    $frontendSequenceRows.Add("castle-actor-position`t0`t112`t128`t$source")
    $frontendSequenceRows.Add("castle-actor-motion`t0`t5`t24`t$source")
    $frontendSequenceRows.Add("castle-animation`t0`t4`t5`t$source")
    $frontendSequenceRows.Add("castle-animation`t1`t5`t0`t$source")
}
Write-GeneratedTable(
    (Join-Path $destination 'intro\sequences.tsv'),
    $frontendSequenceRows)

$frontendTimingRows = @(
    '# key`tvalue`tsource',
    "capcom-hold`t208`tcode/bank3Cutscenes.s:intro_capcomScreen@state0",
    "palette-fade`t32`tcode/bank1.s:paletteFadeHandler01/02",
    "horse-sunset`t350`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state0",
    "horse-fade-divisor`t11`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state0",
    "horse-ground-step`t6`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state2",
    "horse-ground-target`t72`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state2",
    "horse-pause`t126`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state2",
    "horse-front`t288`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state3",
    "horse-face-linger`t24`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state5",
    "horse-closeup-scroll`t112`tcode/bank0.s:gfxRegisterStates+`$78",
    "horse-closeup-linger`t204`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state7",
    "castle-hold`t400`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state8",
    "castle-scroll`t180`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state8",
    "temple-fade-input-block`t33`tcode/bank0.s:getSimulatedInput/paletteFadeHandler02",
    "triforce-converge`t377`t$triforceSource/retail WRAM trace",
    "triforce-link-rise`t360`t${triforceSource}:indices 4,5,7",
    "temple-wave-hold`t120`tcode/bank3Cutscenes.s:introCinematic_inTemple_state4",
    "temple-flash`t15`tcode/bank3Cutscenes.s:screenFlashingData@data0",
    "temple-link-fall`t62`tdata/$game/specialObjectAnimationData.s:linkCutscene0/60 animation + 2 observer updates",
    "temple-wait`t60`t${triforceSource}:indices 8-9",
    "tree-scroll-step`t3`tcode/bank3Cutscenes.s:introCinematic_preTitlescreen_state0",
    "tree-scroll-count`t232`tcode/bank3Cutscenes.s:introCinematic_preTitlescreen_updateScrollingTree",
    "title-sound-wait`t16`tcode/bank3Cutscenes.s:introCinematic_preTitlescreen_state1",
    "title-idle`t2400`tcode/bank3Cutscenes.s:intro_titlescreen_state0")
if ($seasons) {
    # Read the little-endian wait writes from the compiled Seasons routines.
    # LD HL,$cbb3; LD (HL),low; INC HL; LD (HL),high.
    $waits = foreach ($state in 0..1) {
        $label = "introCinematic_ridingHorse_state$state"
        $start = $seasonsSymbols[$label]
        $end = $seasonsSymbols["introCinematic_ridingHorse_state$($state + 1)"]
        $bytes = [BitConverter]::ToString($seasonsRomBytes, $start, $end - $start)
        $wait = [regex]::Matches($bytes, '21-B3-CB-36-([0-9A-F]{2})-23-36-([0-9A-F]{2})')
        if ($wait.Count -ne 1) { throw "Expected one 16-bit wait write in Seasons $label." }
        [Convert]::ToInt32($wait[0].Groups[2].Value + $wait[0].Groups[1].Value, 16)
    }
    $start = $seasonsSymbols['introCinematic_ridingHorse_state0']
    $bytes = [BitConverter]::ToString($seasonsRomBytes, $start, $seasonsSymbols['introCinematic_ridingHorse_state1'] - $start)
    $fadeAddress = $seasonsSymbols['fadeinFromWhiteWithDelay'] -band 0xffff
    $fadeCall = '3E-([0-9A-F][0-9A-F])-CD-{0:X2}-{1:X2}' -f ($fadeAddress -band 255), ($fadeAddress -shr 8)
    $fade = [regex]::Matches($bytes, $fadeCall)
    if ($fade.Count -ne 1) { throw 'Expected one fadeinFromWhiteWithDelay call in Seasons ridingHorse_state0.' }
    $divisor = [Convert]::ToInt32($fade[0].Groups[1].Value, 16)
    $frontendTimingRows = @($frontendTimingRows | Where-Object { $_ -notmatch '^horse-(sunset|fade-divisor|ground-step|ground-target|pause|front|face-linger)\s' })
    $frontendTimingRows += "horse-riding`t$($waits[0])`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state0"
    $frontendTimingRows += "horse-fade-divisor`t$divisor`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state0"
    $frontendTimingRows += "horse-bobbing`t$($waits[1])`tcode/bank3Cutscenes.s:introCinematic_ridingHorse_state1"
}
Write-GeneratedTable(
    (Join-Path $destination 'intro\timing.tsv'),
    $frontendTimingRows)
