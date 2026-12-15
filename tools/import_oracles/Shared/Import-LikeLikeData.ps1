# enemyCode24 and linkState0d share the capture sequence. Read each game's compiled operands.
$likeLikePath = Join-Path $Disassembly 'object_code/common/enemies/likelike.s'
$likeLikeCode = Read-ImportText $likeLikePath
$likeLikeWalk = [regex]::Match($likeLikeCode,
    '(?ms)^likelike_state9:.*?ldbc \$(?<angle>[0-9a-f]+),\$(?<duration>[0-9a-f]+)\s+call ecom_randomBitwiseAndBCE.*?ld a,\$(?<base>[0-9a-f]+)\s+add c')
$likeLikeCapture = [regex]::Match($likeLikeCode,
    '(?ms)cp \$80\|ITEMCOLLISION_LINK\s+ret nz.*?callab bank5.checkPositionSurroundedByWalls\s+rl b\s+jp c,likelike_releaseLink.*?ld \(hl\),\$00[^\r\n]*\s+inc l\s+ld \(hl\),(?<hold>[0-9]+).*?res 7,\(hl\).*?call objectCopyPosition.*?res 7,\(hl\)')
$likeLikeRelease = [regex]::Match($likeLikeCode,
    '(?ms)^likelike_stateB:\s+call ecom_decCounter2\s+jr z,@releaseLink.*?ld a,\(wGameKeysJustPressed\).*?inc \(hl\).*?^@releaseLink:\s+ld \(hl\),(?<cooldown>[0-9]+).*?cp (?<presses>[0-9]+)\s+jr nc,\+\+.*?call checkTreasureObtained\s+jr nc,\+\+.*?call loseTreasure\s+ld bc,TX_(?<text>[0-9a-f]+)\s+call showText.*?call getRandomNumber_noPreserveVars\s+and \$18')
$likeLikeLinkCode = Read-ImportText (Join-Path $Disassembly 'object_code/common/specialObjects/link.s')
$likeLikeLinkRelease = [regex]::Match($likeLikeLinkCode,
    '(?ms)^linkState0d:.*?^@substate0:.*?ld \(wWarpsDisabled\),a.*?jp linkCancelAllItemUsage.*?^@substate4:\s+ld h,d\s+ld l,SpecialObject.invincibilityCounter\s+ld \(hl\),\$(?<invincibility>[0-9a-f]+)\s+\+\+\s+xor a\s+ld \(wWarpsDisabled\),a\s+jp initLinkStateAndAnimateStanding')
if (-not $likeLikeWalk.Success -or -not $likeLikeCapture.Success -or
    -not $likeLikeRelease.Success -or -not $likeLikeLinkRelease.Success -or
    $likeLikeCode -notmatch '(?ms)^likelike_state_uninitialized:.*?ld a,SPEED_40\s+jp ecom_setSpeedAndState8' -or
    $likeLikeCode -notmatch '(?ms)^likelike_stateA:\s+call ecom_decCounter1\s+jr nz,@move.*?dec \(hl\).*?@move:\s+call ecom_applyVelocityForSideviewEnemyNoHoles\s+jr z,@newDirection' -or
    $likeLikeCode -notmatch '(?ms)^likelike_stateC:\s+call ecom_decCounter2\s+jr nz,\+\+.*?sub \$03.*?set 7,\(hl\).*?call ecom_applyVelocityForSideviewEnemyNoHoles\s+jr nz,likelike_animate.*?call getRandomNumber_noPreserveVars\s+and \$18') {
    throw 'ENEMY_LIKE_LIKE $24: capture, motion, release or Link state $0d source contract changed.'
}
$likeLikeCollisionCode = Read-ImportText (Join-Path $Disassembly 'code/collisionEffects.s')
if ($likeLikeCollisionCode -notmatch '(?ms)^collisionEffect3a:.*?Enemy.knockbackCounter.*?ret nz.*?^collisionEffect3d:.*?w1Link.id.*?ret nz.*?wWarpsDisabled.*?ret nz.*?LINK_STATE_GRABBED.*?wLinkForceState.*?ldhl LINKDMG_2c, ENEMYDMG_1c') {
    throw 'Like Like contact no longer defers LINK_STATE_GRABBED through LINKDMG_2c/ENEMYDMG_1c.'
}

foreach ($pack in @(
    @{Name='ages'; Bytes=$romBytes; Symbols=$agesSymbols; Root=$destination; Texts=$allTexts},
    @{Name='seasons'; Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Root=(Split-Path $previewDestination -Parent); Texts=$seasonNpcTexts}
)) {
    $id = 0x24
    $mode = (Read-MenuRomBytes $pack 'enemyData' (($id + 1) * 4))[$id * 4 + 1]
    $init = Read-MenuRomBytes $pack 'likelike_state_uninitialized' 7
    $walk = Read-MenuRomBytes $pack 'likelike_state9' 18
    $capture = Read-MenuRomBytes $pack 'enemyCode24' 59
    $release = Read-MenuRomBytes $pack 'likelike_stateB@releaseLink' 35
    $link = Read-MenuRomBytes $pack 'linkState0d@substate4' 5
    $textId = [int]$release[26] * 256 + $release[25]
    if ($mode -ne 0x22 -or $init[5] -ne 0x3e -or $walk[3] -ne 1 -or $walk[15] -ne 0x3e -or
        ($capture[54..57] -join ',') -ne '54,0,44,54' -or ($release[0,8,24,33] -join ',') -ne '54,254,1,230' -or
        $link[3] -ne 0x36 -or $release[34] -ne $walk[5] -or $textId -ne 0x510b -or !$pack.Texts.ContainsKey($textId)) {
        throw "$($pack.Name): ENEMY_LIKE_LIKE `$24 movement, capture or TX_510b release contract changed."
    }
    $state = @($init[6], $walk[5], $walk[4], $walk[16], $capture[58], $release[9], $release[1], $textId)
    $effects = Read-MenuRomBytes $pack 'objectCollisionTable' (($mode + 1) * 32)
    $masks = Read-MenuRomBytes $pack 'enemyActiveCollisions' (($id + 1) * 4)
    $active = @(foreach ($bit in 0..31) { ($masks[$id * 4 + ($bit -shr 3)] -shr ($bit -band 7)) -band 1 })
    $linkDamage = Read-MenuRomBytes $pack 'applyDamageToLink@damageTypeTable' 0x30
    $enemyDamage = Read-MenuRomBytes $pack 'applyDamageToEnemyOrPart@damageTypeTable' 0x20
    $rows = @("# owner`ttable`tindex`tvalue-a`tvalue-b`tsource")
    foreach ($entry in @(
        @('state-profile', $state, 'object_code/common/enemies/likelike.s:enemyCode24'),
        @('link-release', @($link[4]), 'object_code/common/specialObjects/link.s:linkState0d/@substate4'),
        @('collision-effects', $effects[($mode * 32)..($mode * 32 + 31)], "data/$($pack.Name)/objectCollisionTable.s:objectCollisionTable+`$0440"),
        @('active-collisions', $active, "data/$($pack.Name)/enemyActiveCollisions.s:enemyActiveCollisions+`$0090"),
        @('linkdmg_2c', $linkDamage[0x2c..0x2f], 'code/collisionEffects.s:LINKDMG_2c'),
        @('enemydmg_1c', $enemyDamage[0x1c..0x1f], 'code/collisionEffects.s:ENEMYDMG_1c')
    )) {
        $name, $values, $source = $entry
        for ($i = 0; $i -lt $values.Count; $i++) {
            $rows += "like-like`t$name`t$i`t$($values[$i])`t0`t$source+$($i.ToString('x2'))"
        }
    }
    Write-GeneratedTable((Join-Path $pack.Root 'metadata/like_like_behavior.tsv'), $rows)
    Write-GeneratedTable((Join-Path $pack.Root 'objects/like_like_text.tsv'), @(
        "# text-id`ttext-base64`tsource",
        "$($textId.ToString('x4'))`t$([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($pack.Texts[$textId])))`tobject_code/common/enemies/likelike.s:likelike_stateB"))
}
