$spikedBeetleCodeSource = Read-ImportText (
    Join-Path $Disassembly 'object_code\common\enemies\spikedBeetle.s')
if ($spikedBeetleCodeSource -notmatch
        '(?ms)^@state_uninitialized:.*?call @setRandomAngleAndCounter1.*?' +
        'ld a,SPEED_40.*?ecom_setSpeedAndState8AndVisible' -or
    $spikedBeetleCodeSource -notmatch
        '(?ms)^@state8:.*?ld b,\$08.*?objectCheckCenteredWithLink.*?' +
        'ecom_applyVelocityForSideviewEnemyNoHoles' -or
    $spikedBeetleCodeSource -notmatch
        '(?ms)^@state9:.*?ecom_decCounter2.*?@incSpeed.*?' +
        'ecom_applyVelocityForSideviewEnemyNoHoles.*?ld \(hl\),30' -or
    $spikedBeetleCodeSource -notmatch
        '(?ms)^@stateB:.*?ld \(hl\),SPEED_c0.*?' +
        'ENEMYCOLLISION_SPIKED_BEETLE.*?inc \(hl\).*?-\$180.*?' +
        'cp 60.*?and \$06' -or
    $spikedBeetleCodeSource -notmatch
        '(?ms)^@stateC:.*?ecom_applyVelocityForSideviewEnemyNoHoles.*?' +
        'ld c,\$18.*?objectUpdateSpeedZ_paramC.*?ld b,\$10' -or
    $spikedBeetleCodeSource -notmatch
        '(?ms)^@setRandomAngleAndCounter1:.*?ldbc \$18,\$30.*?' +
        'ecom_randomBitwiseAndBCE.*?add c' -or
    $spikedBeetleCodeSource -notmatch
        '(?ms)^@chargeLink:.*?ld \(hl\),\$09.*?' +
        'ld \(hl\),150.*?ld \(hl\),SPEED_40' -or
    $spikedBeetleCodeSource -notmatch
        '(?ms)^@incSpeed:.*?and \$03.*?cp SPEED_180.*?' +
        'add SPEED_20' -or
    $spikedBeetleCodeSource -notmatch
        '(?ms)^@knockback:.*?ld c,\$18.*?' +
        'objectUpdateSpeedZAndBounce.*?ld b,SPEED_e0' -or
    $spikedBeetleCodeSource -notmatch
        '(?ms)ENEMYCOLLISION_SPIKED_BEETLE_FLIPPED.*?ld \(hl\),180') {
    throw 'Spiked Beetle movement, combat, flip, or recovery path changed.'
}

foreach ($pack in @(
    @{Name='ages'; Bytes=$romBytes; Symbols=$agesSymbols; Root=$destination},
    @{Name='seasons'; Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Root=(Split-Path $previewDestination -Parent)}
)) {
    # The flip and recovery handlers write different collision rows in each game.
    $enemyData = Read-MenuRomBytes $pack 'enemyData' ((0x14 + 1) * 4)
    $flip = Read-MenuRomBytes $pack 'enemyCode14' 70
    $recoil = Read-MenuRomBytes $pack 'enemyCode14@knockback' 26
    $init = Read-MenuRomBytes $pack 'enemyCode14@state_uninitialized' 5
    $wander = Read-MenuRomBytes $pack 'enemyCode14@state8' 2
    $wall = Read-MenuRomBytes $pack 'enemyCode14@state9' 18
    $recover = Read-MenuRomBytes $pack 'enemyCode14@stateB' 31
    $landing = Read-MenuRomBytes $pack 'enemyCode14@stateC' 19
    $charge = Read-MenuRomBytes $pack 'enemyCode14@chargeLink' 16
    $accel = Read-MenuRomBytes $pack 'enemyCode14@incSpeed' 14
    $shake = Read-MenuRomBytes $pack 'enemyCode14@xOscillationOffsets' 4
    $damageTypes = Read-MenuRomBytes $pack 'applyDamageToEnemyOrPart@damageTypeTable' 56
    $armoredHitOffset = 0x34 # ENEMYDMG_34
    $initialSpeedZ = [BitConverter]::ToInt16($flip,53)
    if ($flip[64] -ne 0x36 -or $recover[13] -ne 0x36 -or
        $recover[14] -ne ($enemyData[0x14 * 4 + 1] -band 0x7f) -or $flip[65] -eq $recover[14] -or
        $flip[52] -ne 0x01 -or $flip[68] -ne 0x36 -or $recoil[24] -ne 0x06 -or
        $init[3] -ne 0x3e -or $wander[0] -ne 0x06 -or $wall[16] -ne 0x36 -or
        $recover[9] -ne 0x36 -or $recover[18] -ne 0x01 -or $recover[29] -ne 0xfe -or
        $landing[6] -ne 0x0e -or $landing[17] -ne 0x06 -or $charge[10] -ne 0x36 -or $charge[14] -ne 0x36 -or
        $accel[3] -ne 0xe6 -or $accel[9] -ne 0xfe -or $accel[12] -ne 0xc6 -or
        $initialSpeedZ -ne [BitConverter]::ToInt16($recover,19) -or $recoil[8] -ne $landing[7] -or
        $damageTypes[$armoredHitOffset] -ne 0x60 -or ($shake -join ',') -ne '1,255,255,1') {
        throw "$($pack.Name): Spiked Beetle state, shake or armored collision operands changed."
    }
    $rows = [Collections.Generic.List[string]]::new()
    $rows.Add("# field`tvalue`tsource")
    $fields = [ordered]@{
        'wander-speed' = $init[4]
        'approach-radius' = $wander[1]
        'charge-speed' = $charge[15]
        'acceleration-mask' = $accel[4]
        'speed-step' = $accel[13]
        'maximum-speed' = $accel[10]
        'charge-counter' = $charge[11]
        'wall-rest' = $wall[17]
        'flipped-wait' = $flip[69]
        'shake-threshold' = $recover[30]
        'gravity' = $landing[7]
        'initial-speed-z' = $initialSpeedZ
        'recoil-speed' = $recoil[25]
        'flip-back-speed' = $recover[10]
        'landing-radius' = $landing[18]
        'flipped-mode' = $flip[65]
    }
    foreach ($field in $fields.GetEnumerator()) {
        $rows.Add("$($field.Key)`t$($field.Value)`tobject_code/common/enemies/spikedBeetle.s:enemyCode14")
    }
    $rows.Add("armored-invincibility`t$(256 - $damageTypes[$armoredHitOffset + 1])`tcode/collisionEffects.s:ENEMYDMG_34")
    for ($i = 0; $i -lt $shake.Count; $i++) {
        $offset = if ($shake[$i] -ge 128) { $shake[$i] - 256 } else { $shake[$i] }
        $rows.Add("shake-$i`t$offset`tobject_code/common/enemies/spikedBeetle.s:@xOscillationOffsets")
    }
    Write-GeneratedTable((Join-Path $pack.Root 'metadata/spiked_beetle.tsv'), $rows)
}
