# source-owned common dungeon parameters, independent of Ages room catalogs.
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
function Read-DungeonImmediate($pack, [string]$label, [int]$offset, [byte]$opcode, [byte]$expected) {
    $bytes = Read-MenuRomBytes $pack $label ($offset + 2)
    if ($bytes[$offset] -ne $opcode -or $bytes[$offset + 1] -ne $expected) {
        throw ('{0} {1}+${2:x2}: expected instruction ${3:x2} ${4:x2}.' -f $pack.Name,$label,$offset,$opcode,$expected)
    }
    return $bytes[$offset + 1]
}
$solveWait = [regex]::Match($commonScriptSource, '(?m)^doorController_shutUntilEnemiesDead:\s+callscript \w+\s+jumpifnoenemies @end\s+setstate \$03\s+checknoenemies\s+playsound SND_SOLVEPUZZLE\s+wait (?<frames>\d+)\s+incstate')
if (!$solveWait.Success -or $solveWait.Groups['frames'].Value -ne '8') { throw 'Unexpected enemy-clear shutter script.' }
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
            $timerLabel='Program'
        }
        $programs=[ordered]@{
            dungeonScript_minibossDeath='dungeonScript_checkActiveTriggersEq01'
            dungeonScript_bossDeath=$timerLabel
            snakesRemainsScript_bossDeath='poisonMothsLairScript_hallwayTrapRoom'
            poisonMothsLairScript_hallwayTrapRoom='poisonMothsLairScript_checkStatuePuzzle'
            poisonMothsLairScript_checkStatuePuzzle='poisonMothsLairScript_minibossDeath'
            poisonMothsLairScript_minibossDeath='poisonMothsLairScript_bossDeath'
            poisonMothsLairScript_bossDeath='poisonMothsLairScript_openEssenceDoorIfBossBeat'
            poisonMothsLairScript_openEssenceDoorIfBossBeat='dancingDragonScript_spawnStairsToB1'
        }
        foreach ($label in $programs.Keys) { $handlers[$label]='Program' }
        $tails=@{enableLinkAndMenu='dungeonScript_checkActiveTriggersEq01'; spawnHeartContainerHere='poisonMothsLairScript_hallwayTrapRoom'}
    } else {
        $programs=[ordered]@{
            spiritsGraveScript_spawnBracelet='dungeonScript_minibossDeath'
            dungeonScript_minibossDeath='dungeonScript_bossDeath'
            dungeonScript_bossDeath='wingDungeonScript_bossDeath'
            wingDungeonScript_bossDeath='spiritsGraveScript_stairsToBraceletRoom'
        }
        $tails=@{spawnHeartContainer='wingDungeonScript_bossDeath'; enableLinkAndMenu='dungeonScript_bossDeath'}
    }
    $scriptPath=Join-Path $Disassembly "scripts/$($pack.Name)/dungeonScripts.s"
    $ops=[Collections.Generic.HashSet[string]]::new([string[]]@(
        'asm15','checkmemoryeq','wait','scriptjump','stopifroomflag80set','checknoenemies',
        'orroomflag','createpuff','settilehere','spawninteraction','jumpifroomflagset',
        'stopifitemflagset','setcoords','spawnitem','writememory','scriptend'))
    $memory=@{wActiveTriggers='wActiveTriggers'; wDisableLinkCollisionsAndMenu='wDisableLinkCollisionsAndMenu'}
    $bindings=@{
        'checknoenemies|'=@{Opcode='gate';Payload='NoEnemies'}
        'createpuff|'=@{Opcode='nativeyield';Payload='CreatePuff'}
        'spawninteraction|INTERAC_MINIBOSS_PORTAL, $00, $00, $00'=@{Opcode='nativeyield';Payload='SpawnMinibossPortal'}
        'spawnitem|TREASURE_HEART_CONTAINER, $00'=@{Opcode='nativeyield';Payload='SpawnHeartContainer'}
    }
    if ($pack.Name -eq 'ages') {
        $bindings['spawnitem|TREASURE_BRACELET, $00']=@{Opcode='nativeyield';Payload='SpawnBracelet'}
        $bindings['settilehere|$19']=@{Opcode='native';Payload='WriteWingStair'}
    } else {
        $bindings+=@{
            'asm15|scriptHelp.D3spawnPitSpreader'=@{Opcode='native';Payload='D3spawnPitSpreader'}
            'asm15|scriptHelp.D3StatuePuzzleCheck'=@{Opcode='native';Payload='D3StatuePuzzleCheck'}
            'asm15|scriptHelp.D3openEssenceDoorIfBossBeat_body'=@{Opcode='native';Payload='D3openEssenceDoorIfBossBeat_body'}
            'asm15|scriptHelp.D3hallToMiniboss_buttonStepped'=@{Opcode='writememory';Payload='PitSpreaderStart';Arg0='01'}
            'settilehere|TILEINDEX_INDOOR_UPSTAIRCASE'=@{Opcode='native';Payload='WriteUpstairs'}
            'settilehere|$45'=@{Opcode='native';Payload='WriteDownstairs'}
        }
    }
    $rows=@()
    foreach ($label in $programs.Keys) {
        $commands=@(Read-AssemblyCutsceneCommands $scriptPath $label $ops $programs[$label])
        # keep branch targets local to the program, including shared ROM tails.
        $appended=@{}
        while ($commands[-1].Opcode -eq 'scriptjump' -and $tails.ContainsKey($commands[-1].Operands)) {
            $tail=$commands[-1].Operands
            if ($appended.ContainsKey($tail)) { throw "${label}: cyclic script tail $tail." }
            $appended[$tail]=$true
            $commands+=@(Read-AssemblyCutsceneCommands $scriptPath $tail $ops $tails[$tail])
        }
        for ($i=0; $i -lt $commands.Count; $i++) {
            $commands[$i].Script=$label
            $commands[$i].Index=$i
            if ($commands[$i].Opcode -in @('stopifitemflagset','stopifroomflag80set')) {
                if ($commands[-1].Opcode -ne 'scriptend') { throw "${label}: missing script terminator." }
                $mask=if ($commands[$i].Opcode -eq 'stopifitemflagset') { '20' } else { '80' }
                $bindings["$($commands[$i].Opcode)|"]=@{Opcode='jumpifroomflagset';Arg0=$mask;Arg1=[string]($commands.Count-1)}
            }
        }
        $program=ConvertTo-CutsceneCommandRows $commands 'DungeonScript' -symbols $memory -bindings $bindings
        if ($rows.Count -eq 0) { $rows+=$program[0] }
        $rows+=$program[1..($program.Count-1)]
    }
    Write-CutsceneGeneratedTable((Join-Path $pack.Root 'cutscenes/dungeon_scripts.tsv'),$rows)

    if ($pack.Name -eq 'seasons') {
        # D3StatuePuzzleCheck compares consecutive tiles with ldi a,(hl) / cp n / ret nz.
        $check=Read-MenuRomBytes $pack 'D3StatuePuzzleCheck' 38
        if ([BitConverter]::ToString($check) -notmatch '^AF-EA-BA-CC-2E-..-26-CF-(2A-FE-..-C0-){6}3E-01-EA-BA-CC-C9$' -or
            [BitConverter]::ToString((Read-MenuRomBytes $pack 'D3hallToMiniboss_buttonStepped' 6)) -ne '3E-01-EA-BF-CC-C9' -or
            [BitConverter]::ToString((Read-MenuRomBytes $pack 'D3spawnPitSpreader' 6)) -notmatch '^01-72-00-C3-' -or
            [BitConverter]::ToString((Read-MenuRomBytes $pack 'D3openEssenceDoorIfBossBeat_body' 24)) -notmatch '^FA-59-CC-47-0E-53-0A-CB-7F-C8-CD-..-..-36-1E-2E-49-36-10-2E-4B-36-07-C9$') {
            throw 'Seasons INTERAC $20: unrecognized D3 script helper operands.'
        }
        $statues=@("# position`ttile")
        for ($i=0; $i -lt 6; $i++) { $statues+=("{0:x2}`t{1:x2}" -f ($check[5]+$i),$check[10+4*$i]) }
        Write-GeneratedTable((Join-Path $pack.Root 'objects/poison_moth_statues.tsv'),$statues)
        $targets=@{}
        foreach ($label in $handlers.Keys) {
            # interactionSetScript uses the mainScripts bank for every pointer.
            [void](Read-MenuRomBytes $pack $label 1 'dungeonScript_end')
            $pointer=0x4000 -bor ($pack.Symbols[$label] -band 0x3fff)
            $targets.Add($pointer,"$($handlers[$label])`t$label")
        }
        $dispatch=@("# dungeon`tsubid`thandler`tscript")
        $tables=Read-MenuRomBytes $pack 'interactionCode20@scriptTable' 10
        foreach ($dungeon in 0..3) {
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
    $fallingKeyRows=@(Read-AssemblyMacroInvocations (Join-Path $Disassembly "data/$($pack.Name)/treasureObjectData.s") 'treasureObjectData30' 'm_TreasureSubid')
    if(($fallingKeyRows[1].Operands -join ',') -ne '$28,$01,$ff,$42,TREASURE_OBJECT_SMALL_KEY_01') {
        throw "$($pack.Name): falling Small Key must use mode2/no-change grab and ROOMFLAG_ITEM."
    }
    $torchData=Read-MenuRomBytes $pack 'partData' 56
    $torchMasks=Read-MenuRomBytes $pack 'partActiveCollisions' (7*4)
    $torchMask=[BitConverter]::ToUInt32($torchMasks,6*4)
    $lit=Read-MenuRomBytes $pack 'partCode06@subid0State2' 23
    $scan=Read-MenuRomBytes $pack 'partCode08@state0' 14
    if(($torchData[48..55] -join ',') -ne '0,130,68,255,64,0,0,0' -or
        $torchMask -ne (1 -shl 0x1b) -or $scan[12] -ne 0xfe -or $scan[13] -ne 8 -or
        $lit[4] -ne 0x3e -or $lit[5] -ne 0x72 -or $lit[21] -ne 0x3e -or $lit[22] -ne 9) {
        throw "$($pack.Name): unexpected PART`$06 collision, sound or dungeon torch tile operands."
    }
    $dark=Read-MenuRomBytes $pack 'darkenRoom' 2
    $partial=Read-MenuRomBytes $pack 'brightenRoomLightly' 2
    if ($dark[0] -ne 6 -or $partial[0] -ne 6) { throw "$($pack.Name): expected dark-room palette targets in ld b,n." }
    Write-GeneratedTable((Join-Path $pack.Root 'objects/lightable_torch_constants.tsv'),@(
        "# key`tvalue","unlit-tile`t$($scan[13])","lit-tile`t$($lit[22])",
        "radius-y`t$($torchData[50] -shr 4)","radius-x`t$($torchData[50] -band 15)",
        "item-collision`t$([System.Numerics.BitOperations]::TrailingZeroCount($torchMask))","light-sound`t$($lit[5])",
        "full-dark-parameter`t$($dark[1])","partial-dark-parameter`t$($partial[1])"))
    $treasureSource=Read-ImportText (Join-Path $Disassembly 'object_code/common/interactions/treasure.s')
    $puff=[regex]::Match($treasureSource,'(?ms)^@spawnMode1:.*?ld e,Interaction.counter1\s+ld a,(?<wait>\d+)\s+ld \(de\),a\s+call objectCreatePuff\s+ret nz')
    if(-not $puff.Success){throw 'treasure.s:@spawnMode1 requires its checked puff allocation and native wait.'}
    Write-GeneratedTable((Join-Path $pack.Root 'objects/dungeon_reward_constants.tsv'),@(
        "# key`tvalue","treasure-puff-wait`t$($puff.Groups['wait'].Value)"))
    Write-CutsceneGeneratedTable((Join-Path $pack.Root 'cutscenes/enemy_small_key_commands.tsv'),$keyRows)
    [int[]]$enemyStairTiles = Read-MenuRomBytes $pack 'interactionCode12@replacementTiles' 4
    if (($enemyStairTiles -join ',') -ne '70,71,68,69') {
        throw 'dungeonStuff.s:@replacementTiles must map $40..$43 to $46,$47,$44,$45.'
    }
    $doorScriptConstants = [Collections.Generic.List[string]]::new()
    # only Ages assembles the one-torch handlers for subids $16 and $17.
    $doorProfiles = if ($pack.Name -eq 'ages') { 8 } else { 6 }
    foreach ($entry in [regex]::Matches($doorControllerSource,
        '(?m)^\s*/\* \$(?<subid>1[0-7]) \*/ \.dw mainScripts\.(?<label>\w+)\s*$')) {
        $subid = $entry.Groups['subid'].Value
        if ([Convert]::ToInt32($subid,16) -ge 0x10 + $doorProfiles) { continue }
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
    if ($doorScriptConstants.Count -ne 4 * $doorProfiles -or -not $torchWait.Success -or -not $entryFlip.Success -or
        $commonScriptHelperSource -notmatch '(?ms)^doorController_checkEnoughTorchesLit:\s+ld a,\(wNumTorchesLit\)\s+ld b,a\s+ld e,Interaction.speed\s+ld a,\(de\)\s+cp b\s+ld a,\$01\s+jr z,\+\s+dec a\s+\+\s+ld \(wTmpcec0\),a\s+ret') {
        throw 'INTERAC$1e:$10-$17 entry/torch scripts or exact torch comparison changed.'
    }
    $doorScriptConstants.Add("door-torch-wait`t$($torchWait.Groups['wait'].Value)")
    $doorScriptConstants.Add("door-entry-scratch-mask`t$(1 -shl [int]$entryFlip.Groups['bit'].Value)")
    $shutters=Read-MenuRomBytes $pack 'interactionCode1e@shutterTiles' 24
    if(($shutters -join ',') -ne '160,112,160,113,160,114,160,115,160,116,160,117,160,118,160,119,160,120,160,121,160,122,160,123'){
        throw "$($pack.Name): native key/shutter mapping changed."
    }
    # native instruction offsets are relative to the selected build's handler labels.
    $pushTile = Read-DungeonImmediate $pack 'interactionCode13@state0' 17 0x3e 0x1d
    $pushDelay = Read-DungeonImmediate $pack 'interactionCode13@state2' 17 0x3e 0x1e
    $solveSound = Read-DungeonImmediate $pack 'interactionCode12@subid04' 16 0x3e 0x4d
    $doorSound = Read-DungeonImmediate $pack 'interactionCode1e@interleaveDoorTile' 0 0x3e 0x70
    $doorWait = Read-DungeonImmediate $pack 'interactionCode1e@interleaveDoorTile' 37 0x36 6
    $buttonTile = Read-DungeonImmediate $pack 'partCode09@updateTileBeforeDeletion' 12 0xfe 0x0c
    $pressedTile = Read-DungeonImmediate $pack 'partCode09@updateTileBeforeDeletion' 4 0x06 0x0d
    $releaseDelay = Read-DungeonImmediate $pack 'partCode09@somethingOnButton' 14 0x36 0x1c
    $buttonSound = Read-DungeonImmediate $pack 'partCode09@setTriggerAndPlaySound' 14 0x3e 0x87
    $partAttributes = Read-MenuRomBytes $pack 'partData' (0x10 * 8)
    $buttonRadii = $partAttributes[9 * 8 + 2]
    if ($buttonRadii -ne 0x22) { throw "$($pack.Name): unexpected PART_BUTTON collision radii." }
    $rows=@(
        "# key`tvalue"
        $doorScriptConstants
        "enemy-stair-tile-0`t$($enemyStairTiles[0])"
        "enemy-stair-tile-1`t$($enemyStairTiles[1])"
        "enemy-stair-tile-2`t$($enemyStairTiles[2])"
        "enemy-stair-tile-3`t$($enemyStairTiles[3])"
        "pushable-block`t$pushTile"
        "push-delay`t$pushDelay"
        "solve-wait`t$($solveWait.Groups['frames'].Value)"
        "chest-puff-wait`t$($puffWait.Groups['wait'].Value)"
        "door-frame-wait`t$doorWait"
        "open-tile`t$($shutters[16])"
        "closed-up`t$($shutters[17])"
        "closed-right`t$($shutters[19])"
        "closed-down`t$($shutters[21])"
        "closed-left`t$($shutters[23])"
        "solve-sound`t$solveSound"
        "door-sound`t$doorSound"
        "button-tile`t$buttonTile"
        "pressed-button-tile`t$pressedTile"
        "button-radius-y`t$($buttonRadii -shr 4)"
        "button-radius-x`t$($buttonRadii -band 15)"
        "button-object-release-delay`t$releaseDelay"
        "button-sound`t$buttonSound"
    )
    $cut=Read-MenuRomBytes $pack 'partCode0f' 16
    $regen=Read-MenuRomBytes $pack 'partCode0f@state2' 15
    $ready=Read-MenuRomBytes $pack 'partCode0f@state3' 10
    if ($cut[8] -ne 0x36 -or $cut[14] -ne 0x3e -or $regen[9] -ne 0x36 -or $regen[13] -ne 0x3e -or
        $ready[4] -ne 0x36 -or $ready[8] -ne 0x3e) { throw "$($pack.Name): PART_RESPAWNABLE_BUSH tile and counter instructions changed." }
    $rows+=@("respawning-bush-cut-tile`t$($cut[15])","respawning-bush-regen-tile`t$($regen[14])",
        "respawning-bush-ready-tile`t$($ready[9])","respawning-bush-delay`t$($cut[9])",
        "respawning-bush-regen-wait`t$($regen[10])","respawning-bush-ready-wait`t$($ready[5])",
        "respawning-bush-radius-y`t$($partAttributes[122] -shr 4)","respawning-bush-radius-x`t$($partAttributes[122] -band 15)")
    if($rows.Count -ne 33 + 4 * $doorProfiles){throw "$($pack.Name): incomplete dungeon parameter rows, got $($rows.Count-1)."}
    Write-GeneratedTable((Join-Path $pack.Root 'objects/dungeon_puzzle_constants.tsv'),$rows)
    Write-CutsceneGeneratedTable((Join-Path $pack.Root 'cutscenes/enemy_clear_chest_commands.tsv'),$chestRows)
}
