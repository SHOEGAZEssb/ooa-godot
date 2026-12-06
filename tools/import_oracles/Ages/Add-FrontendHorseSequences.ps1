$frontendHorseInteractionSource = Read-ImportText `
    $frontendHorseInteractionPath
$frontendGfxRegisterRows = @(Read-AssemblyDataDirectives `
    $frontendBank0Path 'gfxRegisterStates' '.db')
# Native dialogue screens retain the hardware SCY byte independently of
# wScreenOffsetY. In particular, gfx state $09 has no 16-pixel HUD offset.
$dialogueScreenRows = [Collections.Generic.List[string]]::new()
$dialogueScreenRows.Add('# state`tscroll-y`tsource')
foreach ($state in @(0x02, 0x04, 0x09, 0x13)) {
    $registerRow = $frontendGfxRegisterRows[$state * 2]
    if ($registerRow.Operands.Count -ne 6) {
        throw "gfxRegisterStates state $state must contain six bytes per phase."
    }
    $scrollY = Convert-AssemblyInteger $registerRow.Operands[1]
    $dialogueScreenRows.Add(
        "$($state.ToString('x2'))`t$($scrollY.ToString('x2'))`tcode/bank0.s:gfxRegisterStates+$($state.ToString('x2'))")
}
Write-GeneratedTable(
    (Join-Path $destination 'menu\dialogue_screen_registers.tsv'),
    $dialogueScreenRows)
$faceRegisterRows = @($frontendGfxRegisterRows |
    Select-Object -Skip (0x19 * 2) -First 2)
$faceRegisters = @($faceRegisterRows | ForEach-Object {
    if ($_.Operands.Count -ne 6) {
        throw "$($_.Path):$($_.Line): gfx register state `$19 must contain six bytes per phase."
    }
    ,@($_.Operands | ForEach-Object { Convert-AssemblyInteger $_ })
})
$faceStateSetup = [regex]::Match(
    $frontendBank3Source,
    '(?ms)^introCinematic_ridingHorse_state4:.*?ld a,UNCMP_GFXH_AGES_36.*?ld a,\$19\s+call loadGfxRegisterStateIndex.*?ld a,\$(?<split>[0-9a-f]{2})\s+ld \(wGfxRegs1\.LYC\),a\s+ld \(wGfxRegs2\.WINY\),a\s+jp intro_incState')
$faceBarMotion = [regex]::Match(
    $frontendBank3Source,
    '(?ms)^introCinematic_moveBlackBarsOut:\s+ld hl,wGfxRegs1\.LYC\s+dec \(hl\)\s+dec \(hl\).*?cp \$(?<topLimit>[0-9a-f]{2}).*?ld hl,wGfxRegs2\.WINY\s+inc \(hl\)\s+inc \(hl\).*?cp \$(?<bottomBase>[0-9a-f]{2})-\$(?<bottomInset>[0-9a-f]{2})')
$facePanMotion = [regex]::Match(
    $frontendBank3Source,
    '(?ms)^introCinematic_ridingHorse_state5:.*?ld hl,wGfxRegs2\.SCX\s+ld a,\(hl\)\s+add \$(?<step>[0-9a-f]{2})\s+ld \(hl\),a\s+cp \$(?<target>[0-9a-f]{2})')
$faceClear = [regex]::Match(
    (Read-ImportText $frontendUncmpGfxHeadersPath),
    '(?ms)^uncmpGfxHeader36:\s+m_GfxHeaderRam w4TileMap,\s*\$(?<tileDestination>[0-9a-f]{4}),\s*\$(?<blocks>[0-9a-f]{2})\s+m_GfxHeaderRam w4AttributeMap,\s*\$(?<flagDestination>[0-9a-f]{4}),\s*\$\k<blocks>')
if ($faceRegisters.Count -ne 2 -or
    -not $faceStateSetup.Success -or
    -not $faceBarMotion.Success -or
    -not $facePanMotion.Success -or
    -not $faceClear.Success) {
    throw 'Could not parse the Ages face-pan register, bar, scroll, and cleared-window lifecycle.'
}
$faceTopRegisters = $faceRegisters[0]
$faceBottomRegisters = $faceRegisters[1]
$faceTopMap = ($faceTopRegisters[0] -shr 3) -band 1
$faceBottomMap = ($faceBottomRegisters[0] -shr 3) -band 1
$faceWindowMap = ($faceBottomRegisters[0] -shr 6) -band 1
$faceClearDestination = [Convert]::ToInt32(
    $faceClear.Groups['tileDestination'].Value, 16)
$faceFlagDestination = [Convert]::ToInt32(
    $faceClear.Groups['flagDestination'].Value, 16)
$faceClearBytes = [Convert]::ToInt32(
    $faceClear.Groups['blocks'].Value, 16) * 0x10
if ($faceTopMap -ne 1 -or $faceBottomMap -ne 0 -or
    $faceWindowMap -ne 1 -or
    ($faceTopRegisters[0] -band 0x20) -eq 0 -or
    ($faceBottomRegisters[0] -band 0x20) -eq 0 -or
    $faceClearDestination -ne 0x9c00 -or
    $faceFlagDestination -ne 0x9c01 -or
    $faceClearBytes -ne 0x120) {
    throw 'The face pan no longer uses a cleared `$9c00 window around the `$9800 face layer.'
}
$faceInitialSplit = [Convert]::ToInt32(
    $faceStateSetup.Groups['split'].Value, 16)
$faceTopLimit = [Convert]::ToInt32(
    $faceBarMotion.Groups['topLimit'].Value, 16)
$faceBottomLimit =
    [Convert]::ToInt32($faceBarMotion.Groups['bottomBase'].Value, 16) -
    [Convert]::ToInt32($faceBarMotion.Groups['bottomInset'].Value, 16)
$faceBarStep = 2
$facePanStep = [Convert]::ToInt32(
    $facePanMotion.Groups['step'].Value, 16)
$facePanTarget = [Convert]::ToInt32(
    $facePanMotion.Groups['target'].Value, 16)
$frontendSequenceRows.Add(
    "horse-face-registers`t0`t$($faceTopRegisters[1])`t$faceTopMap`t" +
    'code/bank0.s:gfxRegisterStates `$19 phase 1')
$frontendSequenceRows.Add(
    "horse-face-registers`t1`t$($faceBottomRegisters[1])`t$faceBottomMap`t" +
    'code/bank0.s:gfxRegisterStates `$19 phase 2')
$frontendSequenceRows.Add(
    "horse-face-bars`t0`t$faceInitialSplit`t$faceInitialSplit`t" +
    'code/bank3Cutscenes.s:introCinematic_ridingHorse_state4')
$frontendSequenceRows.Add(
    "horse-face-bars`t1`t$faceTopLimit`t$faceBottomLimit`t" +
    'code/bank3Cutscenes.s:introCinematic_moveBlackBarsOut')
$frontendSequenceRows.Add(
    "horse-face-motion`t0`t$faceBarStep`t$facePanStep`t" +
    'code/bank3Cutscenes.s:introCinematic_moveBlackBarsOut/state5')
$frontendSequenceRows.Add(
    "horse-face-motion`t1`t$facePanTarget`t$faceClearBytes`t" +
    'code/bank3Cutscenes.s:introCinematic_ridingHorse_state5/uncmpGfxHeader36')
$castleHorseInit = [regex]::Match(
    $frontendHorseInteractionSource,
    '(?ms)^@subid1Init:.*?Interaction\.counter1\s+ld \(hl\),\$(?<cycles>[0-9a-f]{2}).*?^@initSpeedToScrollLeft:.*?Interaction\.angle\s+ld \(hl\),ANGLE_LEFT\s+ld l,Interaction\.speed\s+ld \(hl\),SPEED_20\s+ld bc,\$(?<position>[0-9a-f]{4})')
$castleHorseStop = [regex]::Match(
    $frontendHorseInteractionSource,
    '(?ms)^@runSubid1:.*?Interaction\.animParameter.*?ld \(hl\),\$00.*?Interaction\.counter1\s+dec \(hl\).*?Interaction\.substate\s+inc \(hl\)\s+ld a,\$(?<animation>[0-9a-f]{2})\s+call interactionSetAnimation')
$faceSparkleInit = [regex]::Match(
    $frontendHorseInteractionSource,
    '(?ms)^@subid4Init:\s+ld bc,\$(?<position>[0-9a-f]{4})\s+jp interactionSetPosition')
$frontendInteractionDataSource = Read-ImportText $frontendInteractionDataPath
$interaction75Data = [regex]::Match(
    $frontendInteractionDataSource,
    '(?ms)^interaction75SubidData:(?<body>.*?m_InteractionSubidDataEnd)')
$interaction75Entries = if ($interaction75Data.Success) {
    @([regex]::Matches(
        $interaction75Data.Groups['body'].Value,
        'm_InteractionSubidData\s+\$[0-9a-f]{2}\s+\$[0-9a-f]{2}\s+\$(?<animation>[0-9a-f]{2})'))
} else { @() }
if (-not $castleHorseInit.Success -or
    -not $castleHorseStop.Success -or
    -not $faceSparkleInit.Success -or
    $interaction75Entries.Count -ne 7) {
    throw 'Could not parse the Ages face-pan/castle intro-sprite lifecycle.'
}
$faceSparklePosition = [Convert]::ToInt32(
    $faceSparkleInit.Groups['position'].Value, 16)
$faceSparkleAnimation = [Convert]::ToInt32(
    $interaction75Entries[4].Groups['animation'].Value, 16) -band 0x0f
$castleHorseCycles = [Convert]::ToInt32(
    $castleHorseInit.Groups['cycles'].Value, 16)
$castleActorPosition = [Convert]::ToInt32(
    $castleHorseInit.Groups['position'].Value, 16)
$castleHorseAnimation = [Convert]::ToInt32(
    $interaction75Entries[1].Groups['animation'].Value, 16) -band 0x0f
$castleStaticAnimation = [Convert]::ToInt32(
    $interaction75Entries[2].Groups['animation'].Value, 16) -band 0x0f
$castleResetAnimation = [Convert]::ToInt32(
    $castleHorseStop.Groups['animation'].Value, 16)
if ($castleHorseCycles -le 0 -or
    $castleHorseAnimation -ne $castleResetAnimation) {
    throw 'The castle horse no longer resets its initial animation after a positive cycle count.'
}
$frontendSequenceRows.Add(
    "horse-face-sparkle`t0`t$(($faceSparklePosition -shr 8) -band 0xff)`t" +
    "$(($faceSparklePosition) -band 0xff)`t" +
    'object_code/ages/interactions/introSprite.s:@subid4Init')
$frontendSequenceRows.Add(
    "horse-face-sparkle`t1`t$faceSparkleAnimation`t0`t" +
    'data/ages/interactionData.s:interaction75SubidData subid `$04')
$frontendSequenceRows.Add(
    "castle-actor-position`t0`t$(($castleActorPosition -shr 8) -band 0xff)`t" +
    "$(($castleActorPosition) -band 0xff)`t" +
    'object_code/ages/interactions/introSprite.s:@initSpeedToScrollLeft')
$frontendSequenceRows.Add(
    "castle-actor-motion`t0`t5`t24`t" +
    'object_code/ages/interactions/introSprite.s:SPEED_20/ANGLE_LEFT')
$frontendSequenceRows.Add(
    "castle-animation`t0`t$castleHorseAnimation`t$castleHorseCycles`t" +
    'object_code/ages/interactions/introSprite.s:@runSubid1')
$frontendSequenceRows.Add(
    "castle-animation`t1`t$castleStaticAnimation`t0`t" +
    'object_code/ages/interactions/introSprite.s:@runSubid2')
