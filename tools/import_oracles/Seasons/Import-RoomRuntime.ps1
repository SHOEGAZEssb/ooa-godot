$seasonDestination = Split-Path $previewDestination -Parent
$rows = [Collections.Generic.List[string]]::new()
$rows.Add("# group`troom`tsource")
$path = Join-Path $Disassembly 'objects/seasons/mainData.s'
foreach ($room in @(0x8d, 0x8e, 0x97, 0x98, 0xa7, 0xb6, 0xb5, 0xb4, 0xc4, 0xc3, 0xd3, 0xd4, 0xcb, 0xbb, 0xab, 0x9b, 0x9a)) {
    $label = 'group0Map' + $room.ToString('x2') + 'ObjectData'
    $nodes = @(Read-AssemblyMacroInvocations $path $label)
    if ($nodes.Count -eq 0) {
        if (-not $seasonsSymbols.ContainsKey($label) -or $seasonsRomBytes[$seasonsSymbols[$label]] -ne 0xff) { throw "${label}: unresolved empty-stream alias." }
    } elseif ($nodes[-1].Name -ne 'obj_End') { throw "${label}: missing object-stream terminator." }
    $rows.Add("0`t$($room.ToString('x2'))`tobjects/seasons/mainData.s:$label")
}
# the first four rooms on Poison Moth's Lair B1 use the side-scrolling group.
foreach ($room in @((0x02..0x08) + (0x0a..0x1c) + (0x1f..0x25) + (0x27..0x39) + (0x3e..0x59))) {
    $label = 'group4Map' + $room.ToString('x2') + 'ObjectData'
    $nodes = @(Read-AssemblyMacroInvocations $path $label)
    if ($nodes.Count -eq 0) {
        if (-not $seasonsSymbols.ContainsKey($label) -or $seasonsRomBytes[$seasonsSymbols[$label]] -ne 0xff) { throw "${label}: unresolved empty Hero's Cave stream alias." }
    } elseif ($nodes[-1].Name -ne 'obj_End') { throw "${label}: missing Hero's Cave object-stream terminator." }
    $rows.Add("4`t$($room.ToString('x2'))`tobjects/seasons/mainData.s:$label")
}
foreach ($room in 0x3a..0x3d) {
    $label = 'group4Map' + $room.ToString('x2') + 'ObjectData'
    $nodes = @(Read-AssemblyMacroInvocations $path $label)
    if ($nodes[0].Name -ne 'obj_Interaction' -or $nodes[0].Operands[0] -ne '$a1' -or $nodes[-1].Name -ne 'obj_End') {
        throw "${label}: expected a side-view platform stream."
    }
    $rows.Add("6`t$($room.ToString('x2'))`tobjects/seasons/mainData.s:$label")
}
foreach ($room in @('1d','1e')) {
    $label = "group4Map${room}ObjectData"
    $nodes = @(Read-AssemblyMacroInvocations $path $label)
    if ($nodes.Count -ne 2 -or $nodes[0].Name -ne 'obj_Pointer' -or
        $nodes[0].Operands[0] -ne "group4Map${room}EnemyObjectData" -or $nodes[1].Name -ne 'obj_End') {
        throw "${label}: unexpected Snake's Remains side-view enemy stream."
    }
    $rows.Add("6`t$room`tobjects/seasons/mainData.s:$label")
}
foreach ($placement in @(@('01','$6b,$1f,$48,$88'), @('09','$6b,$20,$58,$68'))) {
    $room, $operands = $placement
    $label = "group4Map${room}ObjectData"
    $nodes = @(Read-AssemblyMacroInvocations $path $label)
    if ($nodes.Count -ne 2 -or $nodes[0].Name -ne 'obj_Interaction' -or
        ($nodes[0].Operands -join ',') -ne $operands -or $nodes[1].Name -ne 'obj_End') {
        throw "${label}: expected the side-view static treasure placement $operands."
    }
    $rows.Add("6`t$room`tobjects/seasons/mainData.s:$label")
}
foreach ($placement in @(@(4, 0x26, 0x57), @(4, 0xb1, 0x57), @(5, 0x6f, 0x67))) {
    $group, $room, $position = $placement
    $label = 'group' + $group.ToString('x1') + 'Map' + $room.ToString('x2') + 'ObjectData'
    $nodes = @(Read-AssemblyMacroInvocations $path $label)
    if ($nodes.Count -ne 2 -or $nodes[0].Name -ne 'obj_Interaction' -or $nodes[1].Name -ne 'obj_End' -or
        ($nodes[0].Operands -join ',') -ne ('$7d,$00,$' + $position.ToString('x2') + ',$01')) {
        throw "${label}: shared spinner-only native room stream changed."
    }
    $rows.Add("$group`t$($room.ToString('x2'))`tobjects/seasons/mainData.s:$label")
}
$label = 'group4Mape7ObjectData'
$nodes = @(Read-AssemblyMacroInvocations $path $label)
$parts = @(Read-AssemblyMacroInvocations (Join-Path $Disassembly 'objects/seasons/enemyData.s') 'group4Mape7EnemyObjectData')
if (($nodes.Name -join ',') -ne 'obj_Interaction,obj_Part,obj_Pointer,obj_End' -or
    ($nodes[0].Operands -join ',') -ne '$dc,$00' -or ($nodes[1].Operands -join ',') -ne '$09,$80,$6b' -or
    $nodes[2].Operands[0] -ne 'group4Mape7EnemyObjectData' -or
    ($parts.Name -join ',') -ne 'obj_Part,obj_EndPointer' -or ($parts[0].Operands -join ',') -ne '$13,$1d,$48') {
    throw "${label}: expected the timed bridge, pressure button and owl statue."
}
$rows.Add("4`te7`tobjects/seasons/mainData.s:$label")
foreach ($room in @('03','05','06','07','08')) {
    $label = "group5Map${room}ObjectData"
    $nodes = @(Read-AssemblyMacroInvocations $path $label)
    if ($nodes.Count -ne 3 -or $nodes[0].Name -ne 'obj_Interaction' -or
        $nodes[0].Operands[0] -ne '$99' -or $nodes[1].Name -ne 'obj_Pointer' -or
        $nodes[1].Operands[0] -ne "group5Map${room}EnemyObjectData" -or $nodes[2].Name -ne 'obj_End') {
        throw "${label}: expected the rupee old man followed by the cave enemy stream."
    }
    $rows.Add("5`t$room`tobjects/seasons/mainData.s:$label")
}
$rows.Add("5`tf0`tobjects/seasons/mainData.s:group5Mapf0ObjectData")
$rows.Add("1`t05`tobjects/seasons/mainData.s:group1Map05ObjectData")
$rows.Add("3`t95`tobjects/seasons/mainData.s:group1Map95ObjectData")
$rows.Add("3`t91`tobjects/seasons/mainData.s:group1Map91ObjectData")
Write-GeneratedTable((Join-Path $seasonDestination 'opening/supported_object_rooms.tsv'), $rows)

# miscPuzzles.s uses the same position table in both directions. Check the
# cp, ld hl, ld b and ld (hl) instructions before reading their operands.
$extend = $seasonsSymbols['interactionCodedc_subid0@state1']
$retract = $seasonsSymbols['interactionCodedc_subid0@state3']
$puff = $seasonsSymbols['func_6744']
$table = $seasonsSymbols['table_675a']
$pointer = ($table -band 0x3fff) + 0x4000
if ($seasonsRomBytes[$extend+7] -ne 0xfe -or $seasonsRomBytes[$extend+12] -ne 0x21 -or
    $seasonsRomBytes[$retract+13] -ne 0x21 -or [BitConverter]::ToUInt16($seasonsRomBytes,$extend+13) -ne $pointer -or
    [BitConverter]::ToUInt16($seasonsRomBytes,$retract+14) -ne $pointer -or
    $seasonsRomBytes[$extend+17] -ne 6 -or $seasonsRomBytes[$retract+18] -ne 6 -or
    $seasonsRomBytes[$puff+19] -ne 0x36 -or $seasonsRomBytes[$extend+26] -ne 0x36 -or
    $seasonsRomBytes[$retract+23] -ne 0x36) {
    throw 'interactionCodedc_subid0: unexpected bridge table, tile or counter instructions.'
}
$length = $seasonsRomBytes[$extend+8]
if ($length -le 0 -or $table + $length -ne $seasonsSymbols['interactionCodedc_subid1']) {
    throw 'interactionCodedc_subid0: bridge length disagrees with table_675a.'
}
$positions = $seasonsRomBytes[$table..($table+$length-1)]
if (@($positions | Where-Object { $_ -ge 0xb0 -or ($_ -band 15) -eq 15 }).Count -ne 0) {
    throw 'table_675a: bridge position outside the playable large room.'
}
$bridge = @("# positions`tbridge-tile`tgap-tile`textend-ticks`thold-ticks`tretract-ticks")
$bridge += (@(($positions -join ','), $seasonsRomBytes[$extend+18], $seasonsRomBytes[$retract+19],
    $seasonsRomBytes[$puff+20], $seasonsRomBytes[$extend+27], $seasonsRomBytes[$retract+24]) -join "`t")
Write-GeneratedTable((Join-Path $seasonDestination 'objects/timed_bridge.tsv'), $bridge)

# $1d and replaceRupeeRoomRupees share the same 8-by-8 saved collection grid.
$gridTable=$seasonsSymbols['interactionCode1d@state0@rupeeRoomTable']
$values=$seasonsSymbols['interactionCode1d@state1@chosenRupeeVal']
$grids=@("# group`troom`tsubid`tposition`tsave-address`trewards`tsource")
foreach($entry in @(@(0,0x2e),@(1,0xbb))) {
    $subId,$room=$entry
    $label='tileReplacement_group4Map'+$room.ToString('x2')
    $at=$seasonsSymbols[$label]
    $pos=[int]$seasonsRomBytes[$gridTable+3*$subId]
    $saveAddress=[BitConverter]::ToUInt16($seasonsRomBytes,$gridTable+3*$subId+1)
    if ($seasonsRomBytes[$at] -ne 0x21 -or [BitConverter]::ToUInt16($seasonsRomBytes,$at+1) -ne (0xcf00+$pos) -or
        ($seasonsRomBytes[($at+3)..($at+6)] -join ',') -ne '1,8,8,17' -or
        [BitConverter]::ToUInt16($seasonsRomBytes,$at+7) -ne $saveAddress -or $saveAddress -lt 0xc800 -or $saveAddress -gt 0xc8f8) {
        throw "${label}: $1d grid origin, dimensions or save pointer disagree with the room layout routine."
    }
    $grids+=("4`t{0:x2}`t{1}`t{2:x2}`t{3:x4}`t{4}`t{5}" -f $room,$subId,$pos,$saveAddress,($seasonsRomBytes[$values..($values+15)] -join ','),$label)
}
Write-GeneratedTable((Join-Path $seasonDestination 'objects/rupee_rooms.tsv'),$grids)

# The fourth Piece of Heart switches text inside the textbox handler, outside treasureObjectData.
$completion = $seasonsSymbols['updateTextbox@standardTextStatef'] + 18
if ($seasonsRomBytes[$completion] -ne 0x3e -or
    ($seasonsRomBytes[($completion+2)..($completion+11)] -join ',') -ne '234,162,203,62,0,198,4,234,163,203') {
    throw 'textbox.s: expected the fourth Piece of Heart to set wTextIndex to a group $00 message.'
}
$completionId = [int]$seasonsRomBytes[$completion+1]
if ([string]::IsNullOrWhiteSpace($seasonTreasureTexts[$completionId])) {
    throw ('textbox.s: missing fourth Piece of Heart text TX_{0:x4}.' -f $completionId)
}
$completionMessage = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($seasonTreasureTexts[$completionId]))

$helper = $seasonsSymbols['misc1_spawnTreasureBCifRoomFlagBit5NotSet']
$dispatch = $seasonsSymbols['interactionCode6b'] + 4
$staticTreasures = [Collections.Generic.List[string]]::new()
$staticTreasures.Add("# subid`ttreasure`ttreasure-subid`tcompletion-text-id`tcompletion-message-base64`tsource")
foreach ($producer in @(@(0x0a,'staticHeartPiece'), @(0x1f,'sidescrollingStaticGashaSeed'), @(0x20,'sidescrollingStaticSeedSatchel'))) {
    $subId, $label = $producer
    $address = $seasonsSymbols[$label]
    $heartPiece = $label -eq 'staticHeartPiece'
    $target = if ($heartPiece) { $address+3 } elseif ($seasonsRomBytes[$address+3] -eq 0xc3) {
        ($address -band 0xffffc000) + ([BitConverter]::ToUInt16($seasonsRomBytes,$address+4) - 0x4000)
    }
    if ($null -eq $address -or $null -eq $helper -or $seasonsRomBytes[$address] -ne 1 -or $target -ne $helper -or
        [BitConverter]::ToUInt16($seasonsRomBytes,$dispatch+2*$subId) -ne (0x4000 -bor ($address -band 0x3fff))) {
        throw "miscellaneous1.s:${label}: expected ld bc,treasure followed by the ROOMFLAG_ITEM-checked allocator."
    }
    $textId = if ($heartPiece) { $completionId } else { 0 }
    $message = if ($heartPiece) { $completionMessage } else { '' }
    $staticTreasures.Add(("{0:x2}`t{1:x2}`t{2:x2}`t{3:x4}`t{4}`tobject_code/seasons/interactions/miscellaneous1.s:{5}" -f
        $subId, $seasonsRomBytes[$address+2], $seasonsRomBytes[$address+1], $textId, $message, $label))
}
Write-GeneratedTable((Join-Path $seasonDestination 'objects/static_treasures.tsv'), $staticTreasures)

$refills = [Collections.Generic.List[string]]::new()
$refills.Add("# index`tgroup`troom`tbit-index")
$start = $seasonsSymbols['seedTreeRefillLocations']
if ($null -eq $start) { throw 'Seasons seedTreeRefillLocations: missing compiled symbol.' }
for ($index = 0; $index -lt 8; $index++) {
    $room = $seasonsRomBytes[$start + $index * 2]
    $offset = $seasonsRomBytes[$start + $index * 2 + 1]
    if ($offset -ne (($seasonsSymbols['wxSeedTreeRefillData'] + $index * 8) -band 0xff)) { throw "Seasons seedTreeRefillLocations: unexpected history offset at index $index." }
    $refills.Add("$index`t0`t$($room.ToString('x2'))`t$(7 - $index)")
}
Write-GeneratedTable((Join-Path $seasonDestination 'metadata/seed_tree_refills.tsv'), $refills)
