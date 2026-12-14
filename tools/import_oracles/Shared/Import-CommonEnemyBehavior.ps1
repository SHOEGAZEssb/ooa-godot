# shared enemy mechanics must not depend on a game's species or boss bundle.
# Check selected source and compiled instruction operands before sharing data.
$commonEnemyRows = $null
$shooterPath = Join-Path $Disassembly 'object_code\common\enemies\fireballShooter.s'
$shooterCode = Read-ImportText $shooterPath
$shooterCooldown = [regex]::Match($shooterCode,
    '(?ms)^fireballShooter_state9:\s+call fireballShooter_checkAllEnemiesKilled.*?ld c,\$(?<range>[0-9a-f]+)\s+call objectCheckLinkWithinDistance\s+ret c.*?call ecom_decCounter1\s+ret nz\s+ld b,PART_GOPONGA_PROJECTILE\s+call ecom_spawnProjectile.*?call getRandomNumber_noPreserveVars\s+and \$(?<mask>[0-9a-f]+)\s+add \$(?<base>[0-9a-f]+)')
$shooterPosition = [regex]::Match($shooterCode,
    '(?ms)ld a,c\s+and \$f0\s+add \$(?<y>[0-9a-f]+)\s+ld l,Enemy.yh\s+ldi \(hl\),a\s+ld a,c\s+and \$0f\s+swap a\s+add \$(?<x>[0-9a-f]+)')
$shooterShutdown = [regex]::Match($shooterCode,
    '(?ms)^fireballShooter_checkAllEnemiesKilled:\s+ld e,Enemy.subid\s+ld a,\(de\)\s+cp \$(?<subid>[0-9a-f]+)\s+ret nz\s+ld a,\(wNumEnemies\)\s+or a\s+ret nz\s+\.ifdef ENABLE_BUGFIXES.*?pop bc\s+\.endif\s+jp enemyDelete')
if (-not $shooterCooldown.Success -or -not $shooterPosition.Success -or -not $shooterShutdown.Success -or
    $shooterCode -notmatch '(?ms)^fireballShooter_state1:.*?ld e,Enemy.yh.*?ld b,LARGE_ROOM_HEIGHT<<4.*?call ecom_spawnUncountedEnemyWithSubid01\s+jr nz,@delete.*?ld e,l\s+ld a,\(de\)\s+set 7,a\s+ldi \(hl\),a.*?ldh a,\(<hFF8D\)\s+inc a\s+and \$03' -or
    $shooterCode -notmatch '(?ms)^fireballShooter_state_uninitialized:.*?inc \(hl\).*?ld e,Enemy.subid.*?bit 7,a\s+ret z\s+ld \(hl\),\$08' -or
    $shooterCode -notmatch '(?ms)^fireballShooter_state8:\s+ld a,\$09.*?ld e,Enemy.var03.*?ld hl,fireballShooter_timingOffsets.*?ld e,Enemy.counter1') {
    throw 'ENEMY_FIREBALL_SHOOTER $50: source scanner, cooldown or clean-US deletion fallthrough changed.'
}
foreach ($pack in @(
    @{ Name = 'ages'; Bytes = $romBytes; Symbols = $agesSymbols; Defines = 'ROM_AGES;AGES_ENGINE' },
    @{ Name = 'seasons'; Bytes = $seasonsRomBytes; Symbols = $seasonsSymbols; Defines = 'ROM_SEASONS;SEASONS_ENGINE' }
)) {
    $connection = Start-AssemblySourceHost "$($pack.Defines);REGION_US;BUILD_VANILLA;ENABLE_US_BUGFIXES"
    try {
        $path = Join-Path $Disassembly 'object_code/common/enemies/commonCode.s'
        # Index bank-qualified labels once, retaining every compiled copy.
        $copiesByLabel = [hashtable]::new([StringComparer]::Ordinal)
        foreach ($symbol in ($pack.Symbols.Keys -clike 'bank:??:ecom_*')) {
            $name = $symbol.Substring('bank:00:'.Length)
            if (!$copiesByLabel.ContainsKey($name)) { $copiesByLabel[$name] = [Collections.Generic.List[string]]::new() }
            $copiesByLabel[$name].Add($symbol)
        }
        foreach ($spec in @(
            @('ecom_updateKnockback_common','ld b,SPEED_200[\s\S]*ld b,SPEED_300'),
            @('ecom_checkHazardsCommon','ld bc,\$05ff[\s\S]*ld bc,\$0501[\s\S]*ld \(hl\),60'),
            @('ecom_fallingInHole','and \$07[\s\S]*ld b,SPEED_80[\s\S]*sub \$03'),
            @('ecom_checkScentSeedActive','bit 4,a[\s\S]*and \$f8[\s\S]*ld a,\$04'),
            @('ecom_updateAngleToScentSeed','ld l,Enemy.var3d[\s\S]*dec \(hl\)[\s\S]*and \$0f'),
            @('ecom_updateCardinalAngleTowardTarget','add \$04[\s\S]*and \$18'),
            @('ecom_updateAnimationFromAngle','cp \$04[\s\S]*sub \(hl\)[\s\S]*cp \$07[\s\S]*sub \$03[\s\S]*cp \$02')
        )) {
            $nodes = @((Invoke-AssemblySourceHost $connection 'LABEL_NODES' "$path`0$($spec[0])`0") | Where-Object { $_.Kind -eq 'Instruction' })
            if (($nodes.Code -join "`n") -notmatch $spec[1]) { throw "$($pack.Name): commonCode.s:$($spec[0]) native enemy contract changed." }
        }
        foreach ($spec in @(
            @('ecom_updateKnockback_common',6,[byte[]]@(0x06,0x50,0x30,0x0e,0x06,0x78)),
            @('ecom_checkHazardsCommon',13,[byte[]]@(0x01,0xff,0x05)),
            @('ecom_checkHazardsCommon',29,[byte[]]@(0x01,0x01,0x05)),
            @('ecom_checkHazardsCommon',70,[byte[]]@(0x2e,0x86,0x36,60)),
            @('ecom_fallingInHole',6,[byte[]]@(0xe6,7)),
            @('ecom_fallingInHole',19,[byte[]]@(0x06,0x14)),
            @('ecom_fallingInHole',33,[byte[]]@(0xd6,3)),
            @('ecom_checkScentSeedActive',17,[byte[]]@(0x3e,4,0x12,0xc9)),
            @('ecom_updateAngleToScentSeed',5,[byte[]]@(0xe6,15,0xc0)),
            @('ecom_updateCardinalAngleTowardTarget',3,[byte[]]@(0xc6,4,0xe6,0x18))
        )) {
            # commonCode.s is assembled into every enemy bank; prove each copy.
            $copies = $copiesByLabel[$spec[0]]
            if($copies.Count -eq 0){throw "$($pack.Name): missing compiled enemy common-code copies for $($spec[0])."}
            foreach($copy in $copies){
                $bytes = Read-MenuRomBytes $pack $copy ($spec[1] + $spec[2].Length)
                for ($index = 0; $index -lt $spec[2].Length; $index++) {
                    if ($bytes[$spec[1] + $index] -ne $spec[2][$index]) { throw "$($pack.Name): compiled ${copy}+$($spec[1]) enemy operand differs from selected source." }
                }
            }
        }
        $damage = Read-MenuRomBytes $pack 'applyDamageToEnemyOrPart@damageTypeTable' 16
        if (($damage -join ',') -ne '241,16,8,0,241,21,11,0,241,26,15,0,241,32,0,0') { throw "$($pack.Name): native collisionEffects.s sword response rows changed." }
        $rows = [Collections.Generic.List[string]]::new()
        $rows.Add("# profile`tindex`tvalue-a`tvalue-b`tsource")
        $angleCopies = $copiesByLabel['ecom_updateAnimationFromAngle@angleToAnimIndex']
        if($angleCopies.Count -eq 0){throw "$($pack.Name): missing common enemy angle-animation tables."}
        $armoredHit=Read-MenuRomBytes $pack 'applyDamageToLink@damageTypeTable' 28
        for($index=0;$index -lt 3;$index++) {
            $offset=16+4*$index
            $rows.Add("armored-sword-recoil`t$index`t$($armoredHit[$offset+2])`t0`tcode/collisionEffects.s:applyDamageToLink@damageTypeTable+$($offset.ToString('x2'))")
        }
        $angles=Read-MenuRomBytes $pack $angleCopies[0] 32
        foreach($copy in $angleCopies) {
            if(-not [Linq.Enumerable]::SequenceEqual([byte[]]$angles,[byte[]](Read-MenuRomBytes $pack $copy 32))){throw "$($pack.Name): common angle-animation tables differ."}
        }
        for($index=0;$index -lt 32;$index++) {
            $rows.Add("angle-animation`t$index`t$($angles[$index])`t0`tobject_code/common/enemies/commonCode.s:ecom_updateAnimationFromAngle@angleToAnimIndex")
        }
        for ($index = 0; $index -lt 4; $index++) {
            $offset = $index * 4
            $rows.Add("sword-damage-profiles`t$index`t$($damage[$offset + 1])`t$($damage[$offset + 2])`tcode/collisionEffects.s:applyDamageToEnemyOrPart@damageTypeTable+$($offset.ToString('x2'))")
        }
        foreach ($spec in @(
            @('knockback-speeds',@(80,120),@('ecom_updateKnockback_common+$07','ecom_updateKnockback_common+$0b')),
            @('hazard-profile',@(5,-1,1,60,7,20,3),@('ecom_checkHazardsCommon+$0f','ecom_checkHazardsCommon+$0e','ecom_checkHazardsCommon+$1e','ecom_checkHazardsCommon+$49','ecom_fallingInHole+$07','ecom_fallingInHole+$14','ecom_fallingInHole+$22')),
            @('scent-attraction-profile',@(4,15,4,24),@('ecom_checkScentSeedActive+$12','ecom_updateAngleToScentSeed+$06','ecom_updateCardinalAngleTowardTarget+$04','ecom_updateCardinalAngleTowardTarget+$06'))
        )) {
            for ($index = 0; $index -lt $spec[1].Length; $index++) {
                $rows.Add("$($spec[0])`t$index`t$($spec[1][$index])`t0`tobject_code/common/enemies/commonCode.s:$($spec[2][$index])")
            }
        }
        $partPath = Join-Path $Disassembly 'object_code/common/parts/commonCode.s'
        $partCode = (@((Invoke-AssemblySourceHost $connection 'NODES' $partPath) |
            Where-Object { $_.IsActive -and $_.Kind -eq 'Instruction' } | ForEach-Object Code)) -join "`n"
        if ($partCode -notmatch 'ld bc,-\$e0[\s\S]*ld \(hl\),\$20[\s\S]*ld \(hl\),SPEED_40' -or
            $partCode -notmatch 'ld c,\$0e\s+call objectUpdateSpeedZ') { throw "$($pack.Name): native common projectile bounce changed." }
        $bounce = Read-MenuRomBytes $pack 'partCommon_bounceWhenCollisionsEnabled' 32
        $advance = Read-MenuRomBytes $pack 'partCommon_updateSpeedAndDeleteWhenCounter1Is0' 16
        if (($bounce[11..13] -join ',') -ne '1,32,255' -or
            ($bounce[17..24] -join ',') -ne '46,198,54,32,46,208,54,10' -or
            ($bounce[25..31] -join ',') -ne '46,201,126,238,16,119,201' -or
            ($advance[6..7] -join ',') -ne '14,14') { throw "$($pack.Name): compiled common projectile bounce operands changed." }
        $values = @($bounce[20],$advance[6],$bounce[24],([BitConverter]::ToUInt16($bounce,12) - 0x10000))
        $sources = @('partCommon_bounceWhenCollisionsEnabled+$14','partCommon_updateSpeedAndDeleteWhenCounter1Is0+$06',
            'partCommon_bounceWhenCollisionsEnabled+$18','partCommon_bounceWhenCollisionsEnabled+$0c')
        for ($index = 0; $index -lt 4; $index++) {
            $rows.Add("projectile-bounce-profile`t$index`t$($values[$index])`t0`tobject_code/common/parts/commonCode.s:$($sources[$index])")
        }
        $boundary = Read-MenuRomBytes $pack 'partCommon_anglePositionOffsets' 16
        if (($boundary -join ',') -ne '251,0,251,4,0,4,4,4,4,0,4,251,0,251,251,251') {
            throw "$($pack.Name): native common PART boundary offsets changed."
        }
        for ($index = 0; $index -lt 8; $index++) {
            $y = [int]$boundary[$index * 2]; $x = [int]$boundary[$index * 2 + 1]
            if ($y -ge 128) { $y -= 256 }; if ($x -ge 128) { $x -= 256 }
            $rows.Add("projectile-boundary-offsets`t$index`t$y`t$x`tobject_code/common/parts/commonCode.s:partCommon_anglePositionOffsets+$($index * 2)")
        }
        $scanner=Read-MenuRomBytes $pack 'fireballShooter_state1' 55
        $firing=Read-MenuRomBytes $pack 'fireballShooter_state9' 26
        $shutdown=Read-MenuRomBytes $pack 'fireballShooter_checkAllEnemiesKilled' 6
        if ($scanner[43] -ne 0xc6 -or $scanner[53] -ne 0xc6 -or $firing[3] -ne 0x0e -or
            $firing[21] -ne 0xe6 -or $firing[23] -ne 0xc6 -or $shutdown[3] -ne 0xfe) {
            throw "$($pack.Name): ENEMY_FIREBALL_SHOOTER scanner, range, cooldown or shutdown operands moved."
        }
        $operands=@($firing[4],$firing[22],$firing[24],$scanner[44],$scanner[54],$shutdown[4])
        $timings=Read-MenuRomBytes $pack 'fireballShooter_timingOffsets' 4
        for ($i=0; $i -lt $operands.Count; $i++) {
            $rows.Add("fireball-shooter`t$i`t$($operands[$i])`t0`tobject_code/common/enemies/fireballShooter.s:enemyCode50")
        }
        for ($i=0; $i -lt $timings.Count; $i++) {
            $rows.Add("fireball-timings`t$i`t$($timings[$i])`t0`tobject_code/common/enemies/fireballShooter.s:fireballShooter_timingOffsets")
        }
        # Ages checks the harmless beetle's palette before the common ld a,SPEED_60.
        $speedCode=if($pack.Name -eq 'ages'){Read-MenuRomBytes $pack 'enemyCode5f@state_uninitialized' 15}
            else{Read-MenuRomBytes $pack 'enemyCode4d@state_uninitialized' 5}
        if ($speedCode[-5] -ne 0x3e -or $speedCode[-3] -ne 0xc3) {throw "$($pack.Name): hardhat beetle initialization changed."}
        $rows.Add("hardhat-speed`t0`t$($speedCode[-4])`t0`tobject_code/common/enemies/hardhatBeetle.s:state-entry-operands")
        $spark=Read-MenuRomBytes $pack 'spark_state_uninitialized' 9
        if ($spark[6] -ne 0x3e -or $spark[8] -ne 0xcd) {throw "$($pack.Name): Spark speed operand moved."}
        $rows.Add("spark-speed`t0`t$($spark[7])`t0`tobject_code/common/enemies/spark.s:spark_state_uninitialized")

        $init=Read-MenuRomBytes $pack 'polsVoice_state_uninitialized' 14
        $jump=Read-MenuRomBytes $pack 'polsVoice_state8' 50
        $land=Read-MenuRomBytes $pack 'polsVoice_state9' 19
        $speeds=Read-MenuRomBytes $pack 'polsVoice_state8@jumpSpeeds1' 8
        if ($init[8] -ne 0xe6 -or $init[10] -ne 0x3c -or $jump[6] -ne 0x01 -or
            $jump[43] -ne 0xc6 -or $jump[45] -ne 0xe6 -or $land[17] -ne 0x36 -or
            $pack.Symbols['polsVoice_state8@jumpSpeeds2'] -ne $pack.Symbols['polsVoice_state8@jumpSpeeds1']+4) {
            throw "$($pack.Name): Pols Voice wait, jump or landing operands moved."
        }
        $values=@($init[9],1,$jump[8],$jump[7],[BitConverter]::ToInt16($speeds,0),$speeds[2],$speeds[3],
            [BitConverter]::ToInt16($speeds,4),$speeds[6],$speeds[7],$jump[44],$jump[46],$land[18])
        for ($i=0; $i -lt $values.Count; $i++) {
            $rows.Add("pols-voice`t$i`t$($values[$i])`t0`tobject_code/common/enemies/polsVoice.s:state-entry-operands")
        }
        $angles = Read-MenuRomBytes $pack 'dragonfly_state1@angleVals' 4
        if (($angles -join ',') -ne '8,2,18,24' -or
            $pack.Symbols['dragonfly_state2'] -ne $pack.Symbols['dragonfly_state1@angleVals'] + $angles.Length) {
            throw "$($pack.Name): ENEMY_DRAGONFLY `$53 quadrant angles changed."
        }
        for ($i = 0; $i -lt $angles.Length; $i++) {
            $rows.Add("dragonfly-angles`t$i`t$($angles[$i])`t0`tobject_code/common/enemies/dragonfly.s:dragonfly_state1@angleVals")
        }
        if ($rows.Count -ne 94) { throw "$($pack.Name): incomplete common enemy profiles." }
        if ($null -eq $commonEnemyRows) { $commonEnemyRows = $rows.ToArray() }
        elseif (-not [Linq.Enumerable]::SequenceEqual([string[]]$commonEnemyRows,[string[]]$rows.ToArray())) { throw 'Common enemy behavior differs between the supported games.' }
    }
    finally {
        [void](Invoke-AssemblySourceHost $connection 'QUIT' '')
    }
}
Write-GeneratedTable((Join-Path (Split-Path $destination -Parent) 'common/metadata/enemy_common_behavior.tsv'),$commonEnemyRows)
