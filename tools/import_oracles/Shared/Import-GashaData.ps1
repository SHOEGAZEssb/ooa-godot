# INTERAC $b6 uses the common planting and reward routines, with selected-game
# spot ranks, sprites, and room graphics. dbrel offsets are relative to the byte itself.
foreach ($pack in @(
    @{ Name='ages'; Root=$destination; Bytes=$romBytes; Symbols=$agesSymbols; Texts=$allTexts },
    @{ Name='seasons'; Root=(Split-Path $previewDestination -Parent); Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Texts=$seasonNpcTexts }
)) {
    $game = $pack.Name
    $root = $pack.Root
    $bytes = $pack.Bytes
    function Address([string]$name) {
        if (!$pack.Symbols.ContainsKey($name) -or $pack.Symbols.ContainsKey("ambiguous:$name")) {
            throw "$game Gasha: unresolved native symbol $name."
        }
        return $pack.Symbols[$name]
    }
    $rooms = Address 'gashaSpotRooms'
    $rankTable = Address 'interactionCodeb6@gashaSpotRanks'
    $groundTable = Address 'interactionCodeb6@gfxHeaderToLoadWhenTreeDisappears'
    $ranks = @(0..4 | ForEach-Object { Address "interactionCodeb6@rank${_}Spot" })
    $spotRows = @("# group`troom`tsubid`ty`tx`trank`tground`treplacement")
    $objects = Read-ImportText (Join-Path $Disassembly "objects/$game/mainData.s")
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($line in $objects.Split([char]10)) {
        if ($line -match '^group([0-7])Map([0-9a-f]{2})ObjectData:') {
            $group = [int]$Matches[1]
            $room = $Matches[2]
        } elseif ($line -match '^\s*obj_Interaction\s+\$b6\s+\$([0-9a-f]{2})\s+\$([0-9a-f]{2})\s+\$([0-9a-f]{2})') {
            $subId = [Convert]::ToInt32($Matches[1],16)
            $y = $Matches[2]
            $x = $Matches[3]
            if (!$seen.Add($subId) -or $subId -gt 15 -or $room -ne $bytes[$rooms+$subId].ToString('x2')) {
                throw "$game Gasha: invalid placement $subId in room $room."
            }
            $at = $rankTable+$subId
            $rank = [array]::IndexOf($ranks,($at+$bytes[$at]))
            $ground = switch ($bytes[$groundTable+$subId]) {
                0x3d {'grass'} 0x3e {'sand'} 0x3f {'dirt'} default {throw "$game Gasha: unknown ground header."}
            }
            if ($rank -lt 0) { throw "$game Gasha: spot $subId has unresolved rank." }
            $replacement = if ($game -eq 'ages') { $bytes[(Address 'interactionCodeb6@tileReplacements')+$subId].ToString('x2') } else { '-' }
            $spotRows += ("{0}`t{1}`t{2:x2}`t{3}`t{4}`t{5}`t{6}`t{7}" -f $group,$room,$subId,$y,$x,$rank,$ground,$replacement)
        }
    }
    if ($seen.Count -ne 16) { throw "$game Gasha requires 16 distinct spot subids." }
    Write-GeneratedTable((Join-Path $root 'objects/gasha_spots.tsv'),$spotRows)

    $weights = @("# rank`tclass`tw0`tw1`tw2`tw3`tw4`tw5`tw6`tw7`tw8`tw9")
    for ($rank=0; $rank -lt 5; $rank++) {
        for ($class=0; $class -lt 5; $class++) {
            $at = $ranks[$rank]+10*$class
            $row = $bytes[$at..($at+9)]
            if (($row | Measure-Object -Sum).Sum -ne 256) { throw "$game Gasha rank $rank class ${class}: invalid distribution." }
            $weights += "$rank`t$class`t$($row -join "`t")"
        }
    }
    Write-GeneratedTable((Join-Path $root 'metadata/gasha_probabilities.tsv'),$weights)
    $tiers = @("# tier`tindex`tring")
    for ($tier=0; $tier -lt 5; $tier++) {
        $at = Address "ringTierTable@tier$tier"
        $count = if ($tier -eq 4) { 2 } else { 8 }
        for ($index=0; $index -lt $count; $index++) {
            $tiers += "$tier`t$index`t$($bytes[$at+$index].ToString('x2'))"
        }
    }
    Write-GeneratedTable((Join-Path $root 'metadata/gasha_ring_tiers.tsv'),$tiers)

    $presentation = Read-InteractionPresentation $game
    $gfx = @(Read-AssemblyMacroInvocations (Join-Path $Disassembly "data/$game/objectGfxHeaders.s") '' 'm_ObjectGfxHeader')
    $visuals = @(Read-AssemblyMacroInvocations (Join-Path $Disassembly "data/$game/interactionData.s") 'interactionb6SubidData' 'm_InteractionSubidData')
    if ($visuals.Count -ne 11) { throw "$game Gasha: expected ten rewards and one nut." }
    $rewardTable = Address 'interactionCodeb6@gashaTreasures'
    $textIds = Address 'interactionCodeb6@lowTextIndices'
    $rewards = @("# type`ttreasure-id`tparameter`ttext-id`tsprite`ttile-base`tpalette`tanimation")
    for ($type=0; $type -le 10; $type++) {
        $attr = @($visuals[$type].Operands | ForEach-Object { Convert-AssemblyInteger $_ })
        $sprite = $gfx[$attr[0]].Operands[0]
        $animation = Resolve-InteractionPresentation $presentation 0xb6 ($attr[2] -band 15)
        if (!$animation -or $animation -match '@(?:\||$)') { throw "$game Gasha: missing OAM at subid $type." }
        $visual = "$sprite`t$($attr[1] -band 127)`t$(($attr[2] -shr 4) -band 7)`t$animation"
        Copy-GeneratedFile ([IO.Path]::GetRelativePath($Disassembly,(Find-ImportSpriteSource $sprite $game).FullName)) "gfx/$sprite.png" $root
        if ($type -lt 10) {
            $rewards += ("{0}`t{1:x2}`t{2:x2}`t{3:x4}`t{4}" -f $type,$bytes[$rewardTable+2*$type],$bytes[$rewardTable+2*$type+1],(0x3500+$bytes[$textIds+$type]),$visual)
        } else {
            Write-GeneratedTable((Join-Path $root 'metadata/gasha_nut.tsv'),@("# sprite`ttile-base`tpalette`tanimation",$visual))
        }
    }
    Write-GeneratedTable((Join-Path $root 'metadata/gasha_rewards.tsv'),$rewards)

    $texts = @("# text-id`tmessage-base64")
    foreach ($id in @(0x0049,0x3500,0x3501,0x3503,0x3504,0x3505,0x3506,0x3507,0x3508,0x3509)) {
        if (!$pack.Texts.ContainsKey($id)) { throw "$game Gasha: missing text $id." }
        $message = $pack.Texts[$id] -replace '\\jump\(TX_3502\)$',$pack.Texts[0x3502]
        $texts += "$($id.ToString('x4'))`t$([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($message)))"
    }
    Write-GeneratedTable((Join-Path $root 'metadata/gasha_text.tsv'),$texts)

    $frameTable = Address 'interactionCodeb6@treeDisappearanceFrames'
    $headers = Read-ImportText (Join-Path $Disassembly "data/$game/uncmpGfxHeaders.s")
    $frames = @("# phase`tsource-start`tsource-count`tdestination-start`t$( (0..15 | ForEach-Object {"t$_"}) -join "`t")")
    for ($index=0; $index -lt 9; $index++) {
        $at = $frameTable+$index
        $frame = $at+$bytes[$at]
        $label = 'uncmpGfxHeader'+(0x20+$index).ToString('x2')
        $match = [regex]::Match($headers,"(?m)^"+$label+':\s*(?:\w+:\s*)*m_GfxHeaderRam w7d800\+\$([0-9a-f]+), \$([0-9a-f]+), \$([0-9a-f]+)')
        if (!$match.Success) { throw "$game Gasha: malformed $label." }
        $src = [Convert]::ToInt32($match.Groups[1].Value,16)/16
        $dest = ([Convert]::ToInt32($match.Groups[2].Value,16)-0x9200)/16
        $count = [Convert]::ToInt32($match.Groups[3].Value,16)
        $tiles = ($bytes[$frame..($frame+15)] | ForEach-Object {$_.ToString('x2')}) -join "`t"
        $frames += "$($index+1)`t$src`t$count`t$dest`t$tiles"
    }
    Write-GeneratedTable((Join-Path $root 'metadata/gasha_disappearance.tsv'),$frames)

    $at = Address 'interactionCodeb6@unearthed'
    if ($bytes[$at-3] -ne 0xfe -or $bytes[$at-1] -ne 0xc0) { throw "$game Gasha: soft soil cp/ret nz changed." }
    $softSoil = $bytes[$at-2]
    $plantedSoil = $bytes[(Address 'roomTileChangesAfterLoad08@sproutLayout')+2]
    $treeTopLeft = $bytes[(Address 'roomTileChangesAfterLoad08@treeLayout')+2]
    $constants = @("# key`tvalue","soft-soil`t$softSoil","planted-soil`t$plantedSoil","tree-top-left`t$treeTopLeft",
        "sprout-kills`t20","nut-kills`t40","harvest-maturity-cost`t200","room-load-maturity`t5","nut-speed-raw`t40",
        "nut-speed-z`t-320","nut-gravity`t32","disappearance-period`t8","disappearance-phases`t9")
    Write-GeneratedTable((Join-Path $root 'metadata/gasha_constants.tsv'),$constants)
    foreach ($name in @('gfx_gasha_tree','spr_grass_tuft','gfx_sand','gfx_dirt')) {
        Copy-GeneratedFile "gfx_compressible/common/$name.png" "gfx/$name.png" $root
    }
}
