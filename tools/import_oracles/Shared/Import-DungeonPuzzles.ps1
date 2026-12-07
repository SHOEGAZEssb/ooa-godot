# Source-owned common dungeon parameters, independent of Ages room catalogs.
$doorControllerSource=Read-ImportText (Join-Path $Disassembly 'object_code/common/interactions/doorController.s')
$commonScriptSource=Read-ImportText (Join-Path $Disassembly 'scripts/common/commonScripts.s')
$commonScriptHelperSource=Read-ImportText (Join-Path $Disassembly 'scripts/common/scriptHelper.s')
$keyOps=[Collections.Generic.HashSet[string]]::new([string[]]@('stopifitemflagset','checknoenemies','spawnitem','scriptend'))
$keyCommands=@(Read-AssemblyCutsceneCommands (Join-Path $Disassembly 'scripts/common/commonScripts.s') 'dropSmallKeyWhenNoEnemiesScript' $keyOps)
if(($keyCommands.Opcode -join ',') -ne 'stopifitemflagset,checknoenemies,spawnitem,scriptend') {
    throw 'commonScripts.s:dropSmallKeyWhenNoEnemiesScript command contract changed.'
}
$keyBindings=@{
    'stopifitemflagset|'=@{Opcode='jumpifroomflagset';Arg0='20';Arg1='3'}
    'checknoenemies|'=@{Opcode='gate';Payload='NoEnemies'}
    'spawnitem|TREASURE_SMALL_KEY, $01'=@{Opcode='nativeyield';Payload='SpawnSmallKey'}
}
$keyRows=ConvertTo-CutsceneCommandRows $keyCommands 'Watcher' -bindings $keyBindings
$torchSource=Read-ImportText (Join-Path $Disassembly 'object_code/common/parts/lightableTorch.s')
$treasureSource=Read-ImportText (Join-Path $Disassembly 'object_code/common/interactions/treasure.s')
if($torchSource -notmatch '(?ms)^@subid0State2:\s+ld hl,wNumTorchesLit\s+inc \(hl\)\s+ld a,SND_LIGHTTORCH\s+call playSound.*?ld a,TILEINDEX_LIT_TORCH.*?call setTile\s+jp partDelete' -or
    $treasureSource -notmatch '(?ms)^@spawnMode2:.*?ld \(hl\),40.*?SND_SOLVEPUZZLE.*?objectGetZAboveScreen.*?ld c,\$10.*?SND_DROPESSENCE.*?ld bc,-\$aa') {
    throw 'Permanent torch or falling-treasure behavior changed.'
}
$chestOps=[Collections.Generic.HashSet[string]]::new([string[]]@(
    'stopifitemflagset','setcollisionradii','checknoenemies','playsound','createpuff','wait','settilehere','incstate','scriptend'))
$chestCommands=@(Read-AssemblyCutsceneCommands (Join-Path $Disassembly 'scripts/common/commonScripts.s') 'createChestWhenNoEnemiesScript' $chestOps)
if (($chestCommands.Opcode -join ',') -ne 'stopifitemflagset,setcollisionradii,checknoenemies,playsound,createpuff,wait,settilehere,incstate,scriptend' -or
    $chestCommands[1].Operands -ne '$04, $06' -or $chestCommands[5].Operands -ne '30') {
    throw 'commonScripts.s:createChestWhenNoEnemiesScript command/radii/wait contract changed.'
}
$chestBindings=@{
    'stopifitemflagset|'=@{Opcode='jumpifroomflagset';Arg0='20';Arg1='8'}
    'checknoenemies|'=@{Opcode='gate';Payload='NoEnemies'}
    'playsound|SND_SOLVEPUZZLE'=@{Opcode='playsound';Arg0='4d'}
    'createpuff|'=@{Opcode='nativeyield';Payload='CreatePuff'}
    'settilehere|TILEINDEX_CHEST'=@{Opcode='native';Payload='WriteChest'}
    'incstate|'=@{Opcode='nativeyield';Payload='IncState'}
}
$chestRows=ConvertTo-CutsceneCommandRows $chestCommands 'Chest' -bindings $chestBindings
foreach($pack in @(
    @{Name='ages';Bytes=$romBytes;Symbols=$agesSymbols;Root=$destination},
    @{Name='seasons';Bytes=$seasonsRomBytes;Symbols=$seasonsSymbols;Root=(Split-Path $previewDestination -Parent)}
)) {
    $rewardSource=Read-ImportText (Join-Path $Disassembly "scripts/$($pack.Name)/dungeonScripts.s")
    $puffWait=[regex]::Match($rewardSource,'(?ms)^spawnChestAfterPuff:\s+playsound SND_SOLVEPUZZLE\s+createpuff\s+wait (?<wait>\d+)\s+settilehere TILEINDEX_CHEST\s+scriptend')
    if(-not $puffWait.Success){throw "$($pack.Name): trigger chest puff/wait/tile command contract changed."}
    if($pack.Name -eq 'seasons') {
        $timerLabel='snakesRemainsScript_timerForChestDisappearing'
        $handlers=@{
            dungeonScript_end='Unbound'; dungeonScript_checkActiveTriggersEq01='TriggerChest'
            dungeonScript_minibossDeath='MinibossReward'; dungeonScript_bossDeath='BossReward'
            snakesRemainsScript_bossDeath='BossReward'; $timerLabel='DisappearingChest'
        }
        $targets=@{}
        foreach ($label in $handlers.Keys) {
            # interactionSetScript uses the mainScripts bank for every pointer.
            $code=Read-MenuRomBytes $pack $label 11 'dungeonScript_end'
            $pointer=0x4000 -bor ($pack.Symbols[$label] -band 0x3fff)
            $y=$x='-'
            if ($handlers[$label] -eq 'BossReward') {
                if ($code[8] -ne 0x88) { throw "${label}: expected setcoords in the heart-container script." }
                $y='{0:x2}' -f $code[9]; $x='{0:x2}' -f $code[10]
            }
            $targets.Add($pointer,"$($handlers[$label])`t$y`t$x`t$label")
        }
        $dispatch=@("# dungeon`tsubid`thandler`theart-y`theart-x`tscript")
        $tables=Read-MenuRomBytes $pack 'interactionCode20@scriptTable' 8
        foreach ($dungeon in 0..2) {
            $label="interactionCode20@dungeon$dungeon"
            $start=[BitConverter]::ToUInt16($tables,2*$dungeon)
            $size=[BitConverter]::ToUInt16($tables,2*$dungeon+2)-$start
            if ($start -ne (0x4000 -bor ($pack.Symbols[$label] -band 0x3fff)) -or $size -le 0 -or $size % 2) {
                throw "${label}: invalid script pointer table bounds."
            }
            $pointers=Read-MenuRomBytes $pack $label $size 'interactionCode20'
            for ($offset=0; $offset -lt $size; $offset+=2) {
                $target=[int][BitConverter]::ToUInt16($pointers,$offset)
                if (!$targets.ContainsKey($target)) { throw ('{0}+{1:x2}: unrecognized mainScripts pointer ${2:x4}.' -f $label,$offset,$target) }
                $dispatch+=('{0:x2}	{1:x2}	{2}' -f $dungeon,($offset -shr 1),$targets[$target])
            }
        }
        Write-GeneratedTable((Join-Path $pack.Root 'objects/dungeon_script_dispatch.tsv'),$dispatch)
        $ops=[Collections.Generic.HashSet[string]]::new([string[]]@('stopifitemflagset','wait','playsound','createpuff','settilehere','scriptend'))
        $timer=@(Read-AssemblyCutsceneCommands (Join-Path $Disassembly 'scripts/seasons/dungeonScripts.s') $timerLabel $ops 'snakesRemainsScript_bossDeath')
        if ($timer[-1].Opcode -ne 'scriptend') { throw "${timerLabel}: missing script terminator." }
        $timerBindings=@{
            'stopifitemflagset|'=@{Opcode='jumpifroomflagset';Arg0='20';Arg1=[string]($timer.Count-1)}
            'playsound|SND_POOF'=@{Opcode='playsound';Arg0='98'}
            'createpuff|'=@{Opcode='nativeyield';Payload='CreatePuff'}
            'settilehere|TILEINDEX_STANDARD_FLOOR'=@{Opcode='native';Payload='WriteFloor'}
        }
        $timerRows=ConvertTo-CutsceneCommandRows $timer 'Chest' -bindings $timerBindings
        Write-CutsceneGeneratedTable((Join-Path $pack.Root 'cutscenes/disappearing_chest.tsv'),$timerRows)
        if ($rewardSource -notmatch '(?ms)^dungeonScript_checkActiveTriggersEq01:\s+stopifitemflagset\s+checkmemoryeq wActiveTriggers, \$01\s+spawnChestAfterPuff:') {
            throw 'Seasons dungeonScript_checkActiveTriggersEq01: unexpected trigger chest script.'
        }
    }
    $minibossWait=[regex]::Match($rewardSource,'(?ms)^dungeonScript_minibossDeath:\s+stopifroomflag80set\s+checknoenemies\s+orroomflag \$80\s+wait (?<wait>\d+)\s+spawninteraction INTERAC_MINIBOSS_PORTAL, \$00, \$00, \$00')
    if(-not $minibossWait.Success){throw "$($pack.Name): miniboss reward script changed."}
    $fallingKeyRows=@(Read-AssemblyMacroInvocations (Join-Path $Disassembly "data/$($pack.Name)/treasureObjectData.s") 'treasureObjectData30' 'm_TreasureSubid')
    if(($fallingKeyRows[1].Operands -join ',') -ne '$28,$01,$ff,$42,TREASURE_OBJECT_SMALL_KEY_01') {
        throw "$($pack.Name): falling Small Key must use mode2/no-change grab and ROOMFLAG_ITEM."
    }
    $torchData=Read-MenuRomBytes $pack 'partData' 56
    $torchMask=Read-ImportText (Join-Path $Disassembly "data/$($pack.Name)/partActiveCollisions.s")
    if(($torchData[48..55] -join ',') -ne '0,130,68,255,64,0,0,0' -or
        $torchMask -notmatch '(?m)^\s*dbrev %00000000 %00000000 %00000000 %00010000 ; 0x06\s*$') {
        throw "$($pack.Name): PART$06 must use radius4/4 and only Ember collision$1b."
    }
    $dark=Read-MenuRomBytes $pack 'darkenRoom' 2
    $partial=Read-MenuRomBytes $pack 'brightenRoomLightly' 2
    if ($dark[0] -ne 6 -or $partial[0] -ne 6) { throw "$($pack.Name): expected dark-room palette targets in ld b,n." }
    Write-GeneratedTable((Join-Path $pack.Root 'objects/lightable_torch_constants.tsv'),@(
        "# key`tvalue","unlit-tile`t8","lit-tile`t9","radius-y`t4","radius-x`t4","item-collision`t27","light-sound`t114",
        "full-dark-parameter`t$($dark[1])","partial-dark-parameter`t$($partial[1])"))
    $treasureSource=Read-ImportText (Join-Path $Disassembly 'object_code/common/interactions/treasure.s')
    $puff=[regex]::Match($treasureSource,'(?ms)^@spawnMode1:.*?ld e,Interaction.counter1\s+ld a,(?<wait>\d+)\s+ld \(de\),a\s+call objectCreatePuff\s+ret nz')
    if(-not $puff.Success){throw 'treasure.s:@spawnMode1 requires its checked puff allocation and native wait.'}
    Write-GeneratedTable((Join-Path $pack.Root 'objects/dungeon_reward_constants.tsv'),@(
        "# key`tvalue","miniboss-wait`t$($minibossWait.Groups['wait'].Value)","treasure-puff-wait`t$($puff.Groups['wait'].Value)"))
    Write-CutsceneGeneratedTable((Join-Path $pack.Root 'cutscenes/enemy_small_key_commands.tsv'),$keyRows)
    [int[]]$enemyStairTiles = Read-MenuRomBytes $pack 'interactionCode12@replacementTiles' 4
    if (($enemyStairTiles -join ',') -ne '70,71,68,69') {
        throw 'dungeonStuff.s:@replacementTiles must map $40..$43 to $46,$47,$44,$45.'
    }
    $doorScriptConstants = [Collections.Generic.List[string]]::new()
    foreach ($entry in [regex]::Matches($doorControllerSource,
        '(?m)^\s*/\* \$(?<subid>1[0-7]) \*/ \.dw mainScripts\.(?<label>\w+)\s*$')) {
        $subid = $entry.Groups['subid'].Value
        $label = $entry.Groups['label'].Value
        $profile = [regex]::Match($commonScriptSource,
            '(?m)^' + [regex]::Escape($label) + ':\s+setcollisionradii \$(?<y>[0-9a-f]{2}), \$(?<x>[0-9a-f]{2})\s+setangle \$(?<angle>[0-9a-f]{2})(?:\s+setspeed \$(?<speed>[0-9a-f]{2}))?')
        if (-not $profile.Success) { throw "commonScripts.s:$label has no supported door radii/angle/speed profile." }
        foreach ($field in @('y','x','angle','speed')) {
            $value = if ($profile.Groups[$field].Success) {
                [Convert]::ToInt32($profile.Groups[$field].Value,16)
            } else { 0 }
            $doorScriptConstants.Add("door-$field-$subid`t$value")
        }
    }
    $torchWait = [regex]::Match($commonScriptSource,
        '(?ms)^doorController_shutUntilTorchesLit:\s+callscript doorController_updateRespawnWhenLinkNotTouching\s+setstate \$03\s+@loop:\s+asm15 scriptHelp\.doorController_checkEnoughTorchesLit\s+jumptable_memoryaddress wTmpcec0\s+\.dw @loop\s+\.dw @torchesLit\s+@torchesLit:\s+wait (?<wait>\d+)\s+playsound SND_SOLVEPUZZLE\s+incstate\s+scriptend')
    $entryFlip = [regex]::Match($commonScriptSource,
        '(?m)^doorController_closeDoorWhenLinkNotTouchingAndFlipcfc0:\s+callscript doorController_updateRespawnWhenLinkNotTouching\s+setstate \$03\s+xorcfc0bit (?<bit>[0-7])\s+scriptend')
    if ($doorScriptConstants.Count -ne 32 -or -not $torchWait.Success -or -not $entryFlip.Success -or
        $commonScriptHelperSource -notmatch '(?ms)^doorController_checkEnoughTorchesLit:\s+ld a,\(wNumTorchesLit\)\s+ld b,a\s+ld e,Interaction.speed\s+ld a,\(de\)\s+cp b\s+ld a,\$01\s+jr z,\+\s+dec a\s+\+\s+ld \(wTmpcec0\),a\s+ret') {
        throw 'INTERAC$1e:$10-$17 entry/torch scripts or exact torch comparison changed.'
    }
    $doorScriptConstants.Add("door-torch-wait`t$($torchWait.Groups['wait'].Value)")
    $doorScriptConstants.Add("door-entry-scratch-mask`t$(1 -shl [int]$entryFlip.Groups['bit'].Value)")
    $rows=@(
        "# key`tvalue"
        $doorScriptConstants
        "enemy-stair-tile-0`t$($enemyStairTiles[0])"
        "enemy-stair-tile-1`t$($enemyStairTiles[1])"
        "enemy-stair-tile-2`t$($enemyStairTiles[2])"
        "enemy-stair-tile-3`t$($enemyStairTiles[3])"
        "pushable-block`t29"
        "push-delay`t30"
        "solve-wait`t8"
        "chest-puff-wait`t$($puffWait.Groups['wait'].Value)"
        "door-frame-wait`t6"
        "open-tile`t160"
        "closed-up`t120"
        "closed-right`t121"
        "closed-down`t122"
        "closed-left`t123"
        "solve-sound`t77"
        "door-sound`t112"
        "button-tile`t12"
        "pressed-button-tile`t13"
        "button-radius-y`t2"
        "button-radius-x`t2"
        "button-object-release-delay`t28"
        "button-sound`t135"
    )
    $cut=Read-MenuRomBytes $pack 'partCode0f' 16
    $regen=Read-MenuRomBytes $pack 'partCode0f@state2' 15
    $ready=Read-MenuRomBytes $pack 'partCode0f@state3' 10
    $attribute=Read-MenuRomBytes $pack 'partData' (0x10*8)
    if ($cut[8] -ne 0x36 -or $cut[14] -ne 0x3e -or $regen[9] -ne 0x36 -or $regen[13] -ne 0x3e -or
        $ready[4] -ne 0x36 -or $ready[8] -ne 0x3e) { throw "$($pack.Name): PART_RESPAWNABLE_BUSH tile and counter instructions changed." }
    $rows+=@("respawning-bush-cut-tile`t$($cut[15])","respawning-bush-regen-tile`t$($regen[14])",
        "respawning-bush-ready-tile`t$($ready[9])","respawning-bush-delay`t$($cut[9])",
        "respawning-bush-regen-wait`t$($regen[10])","respawning-bush-ready-wait`t$($ready[5])",
        "respawning-bush-radius-y`t$($attribute[122] -shr 4)","respawning-bush-radius-x`t$($attribute[122] -band 15)")
    if($rows.Count -ne 65){throw "$($pack.Name): expected 64 common dungeon parameter rows, got $($rows.Count-1)."}
    $shutters=Read-MenuRomBytes $pack 'interactionCode1e@shutterTiles' 24
    if(($shutters -join ',') -ne '160,112,160,113,160,114,160,115,160,116,160,117,160,118,160,119,160,120,160,121,160,122,160,123'){
        throw "$($pack.Name): native key/shutter mapping changed."
    }
    Write-GeneratedTable((Join-Path $pack.Root 'objects/dungeon_puzzle_constants.tsv'),$rows)
    Write-CutsceneGeneratedTable((Join-Path $pack.Root 'cutscenes/enemy_clear_chest_commands.tsv'),$chestRows)
}
