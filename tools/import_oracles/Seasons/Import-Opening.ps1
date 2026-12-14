# the supported unlinked opening ends with Impa releasing Link in room $00:$b6.
$seasonDestination = Split-Path $previewDestination -Parent
$seasonPalettes = Read-ImportText (Join-Path $Disassembly 'data/seasons/paletteData.s')
$seasonHeaders = Read-ImportText (Join-Path $Disassembly 'data/seasons/paletteHeaders.s')
$seasonGfx = Read-ImportText (Join-Path $Disassembly 'data/seasons/gfxHeaders.s')
$seasonUnique = Read-ImportText (Join-Path $Disassembly 'data/seasons/uniqueGfxHeaders.s')
$copied = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
function Copy-SeasonGraphic([string]$name) {
    if (-not $copied.Add($name)) { return }
    $matches = @(foreach ($kind in @('gfx', 'gfx_compressible')) {
        foreach ($game in @('seasons', 'common')) {
            $relative = "$kind/$game/$name.png"
            if (Test-Path -LiteralPath (Join-Path $Disassembly $relative)) { $relative }
        }
    })
    if ($matches.Count -ne 1) { throw "Seasons graphic ${name}: expected one source, found $($matches.Count)." }
    Copy-GeneratedFile $matches[0] "gfx/$name.png" $seasonDestination
}
function Read-SeasonHeader([string]$source, [string]$label, [string]$macro) {
    $match = [regex]::Match($source, '(?ms)^m_' + $macro + 'Start\s+\$[0-9a-f]+,\s*' + [regex]::Escape($label) + '\s*\r?\n(?<body>.*?)(?=^m_\w+Start|\z)')
    if (-not $match.Success) { throw "data/seasons: missing $macro $label." }
    return $match.Groups['body'].Value
}
function Export-SeasonPalette([string[]]$headers, [string]$path) {
    $background = [byte[]]::new(96)
    $sprites = [byte[]]::new(96)
    foreach ($header in $headers) {
        $body = Read-SeasonHeader $seasonHeaders $header 'PaletteHeader'
        foreach ($entry in [regex]::Matches($body, 'm_PaletteHeader(?<kind>Bg|Spr)\s+(?<first>\d+),\s*(?<count>\d+),\s*(?<label>\w+)')) {
            $first = [int]$entry.Groups['first'].Value; $count = [int]$entry.Groups['count'].Value
            if ($first + $count -gt 8) { throw "Seasons palette $header exceeds eight slots." }
            $bytes = Read-PaletteBytes $entry.Groups['label'].Value ($count * 4) $seasonPalettes
            $target = $background
            if ($entry.Groups['kind'].Value -eq 'Spr') { $target = $sprites }
            [Array]::Copy($bytes, 0, $target, $first * 12, $bytes.Length)
        }
    }
    Write-GeneratedBytes((Join-Path $seasonDestination "$path-bg.bin"), $background)
    Write-GeneratedBytes((Join-Path $seasonDestination "$path-spr.bin"), $sprites)
}
$graphicsRows = [Collections.Generic.List[string]]::new()
$graphicsRows.Add("# header`torder`tasset`taddress`tsource-offset`ttile-count")
function Export-SeasonGfxHeader([string]$label, [bool]$unique = $false) {
    $source = if ($unique) { $seasonUnique } else { $seasonGfx }
    $macro = if ($unique) { 'UniqueGfxHeader' } else { 'GfxHeader' }
    $body = Read-SeasonHeader $source $label $macro
    $order = 0
    foreach ($line in $body -split '\r?\n') {
        $line = ($line -split ';', 2)[0].Trim()
        if ($line -notmatch '^m_GfxHeader\s') { continue }
        if ($line -notmatch '^m_GfxHeader\s+(?<name>\w+),\s*(?<destination>\$[0-9a-f]{4}|\w+)(?:,\s*\$(?<count>[0-9a-f]+)(?:,\s*\$(?<offset>[0-9a-f]+))?)?$') {
            throw "Seasons ${label}: unexpected upload '$line'."
        }
        $name = $Matches.name
        $address = $Matches.destination
        $count = if ($Matches.ContainsKey('count')) { $Matches.count } else { '00' }
        $offset = if ($Matches.ContainsKey('offset')) { $Matches.offset } else { '0000' }
        if (!$address.StartsWith('$')) {
            # UNCMP_GFXH_0e mirrors its VRAM writes into WRAM.
            $expected = if ($address -eq 'w3VramTiles') { '9800' } elseif ($address -eq 'w3VramAttributes') { '9801' } else { $null }
            if (!$expected -or $body -notmatch ('m_GfxHeader\s+' + [regex]::Escape($name) + ',\s*\$' + $expected)) {
                throw "Seasons $label has unsupported graphics destination '$address'."
            }
            continue
        }
        $asset = if ($name.StartsWith('map_') -or $name.StartsWith('flg_')) {
            $relative = "gfx_compressible/seasons/$name.bin"
            if (-not (Test-Path -LiteralPath (Join-Path $Disassembly $relative))) { $relative = "gfx_compressible/common/$name.bin" }
            Copy-GeneratedFile $relative "opening/$name.bin" $seasonDestination
            "opening/$name.bin"
        } else { Copy-SeasonGraphic $name; "gfx/$name.png" }
        $graphicsRows.Add("$label`t$order`t$asset`t$($address.Substring(1))`t$offset`t$count")
        $order++
    }
    if ($order -eq 0 -and $label -ne 'UNIQUE_GFXH_NONE' -and $body -notmatch '(?m)^\s*m_GfxHeaderEnd\s+PALH_\w+\s*$') { throw "Seasons ${label}: no supported graphics or palette uploads." }
}

# overworld navigation and native side-view groups share one world catalog.
$tilesetSource = Read-ImportText (Join-Path $Disassembly 'data/seasons/tilesets.s')
$roomRows = [Collections.Generic.List[string]]::new()
$roomRows.Add("# room`tseason`ttileset`tlayout-group`tunique-header`tgraphics-header`tpalette-header`tanimation`tactive-collisions`tflags`tlayout")
$roomAliases = @{}
$pending = [Collections.Generic.List[string]]::new()
foreach ($node in Read-AssemblyNodes (Join-Path $Disassembly 'data/seasons/roomLayoutData.s')) {
    if ($node.Kind -eq 'Label' -and $node.Name -match '^room0[0-6][0-9a-f]{2}$') { $pending.Add($node.Name) }
    if ($node.Kind -eq 'MacroInvocation' -and $node.Name -eq 'm_RoomLayoutData') {
        $pending.Add($node.Operands[0])
        foreach ($alias in $pending) { $roomAliases[$alias] = $node.Operands[0] }
        $pending.Clear()
    }
}
$exportedHeaders = [Collections.Generic.HashSet[string]]::new()
$unsupportedHeaders = @{}
$mappingSources = @{}
foreach ($group in @(0,1,2,3,4,5,6,7)) {
    # tilesetAssignments.s aliases groups1/2/3, group6/group4 and group7/group5.
    $assignment = if ($group -in @(2,3)) { 1 } elseif ($group -lt 6) { $group } else { $group - 2 }
    $groupTilesets = [IO.File]::ReadAllBytes((Join-Path $Disassembly "rooms/seasons/group${assignment}Tilesets.bin"))
    # room geometry is independent of the narrower object/quest bindings.
foreach ($room in 0..255) {
    $tileset = $groupTilesets[$room] -band 0x7f
    $block = [regex]::Match($tilesetSource, '(?ms)^tileset' + $tileset.ToString('x2') + 'Seasons:\s*(?<body>.*?)(?=^\w+:|\z)')
    if (-not $block.Success) {
        $block = [regex]::Match($tilesetSource, '(?ms)^\s*; 0x' + $tileset.ToString('x2') + '\s*\r?\n(?<body>.*?)(?=^\s*; 0x|^tileset\w+:|\z)')
    }
    if (-not $block.Success) { throw "Seasons room $($room.ToString('x2')): missing tileset $($tileset.ToString('x2'))." }
    $fields = @([regex]::Matches(($block.Groups['body'].Value -replace '(?m);[^\r\n]*',''), '\.db\s+([^\r\n]+)') | ForEach-Object { $_.Groups[1].Value.Split(',').Trim() })
    if ($fields.Count -eq 8) { $fields = @($fields * 4) }
    if ($fields.Count -ne 32) { throw "Seasons tileset ${tileset}: expected one or four eight-byte records." }
    foreach ($season in 0..3) {
        $record = $fields[($season * 8)..($season * 8 + 7)]
        if ($group -ge 6 -and ((Convert-AssemblyInteger $record[1]) -band 0x20) -eq 0) { continue }
        $layoutGroup = Convert-AssemblyInteger $record[6]
        $layoutId = 'room0' + $layoutGroup.ToString('x1') + $room.ToString('x2')
        if (-not $roomAliases.ContainsKey($layoutId)) { throw "Seasons $layoutId has no resolved layout source." }
        $size = if ($layoutGroup -lt 5) { 'small' } else { 'large' }
        Copy-GeneratedFile "rooms/seasons/$size/$($roomAliases[$layoutId]).bin" "world/rooms/$layoutId.bin" $seasonDestination
        foreach ($header in @($record[2], $record[3])) {
            if ($exportedHeaders.Add($header)) {
                $body = Read-SeasonHeader $(if ($header.StartsWith('UNIQUE_')) { $seasonUnique } else { $seasonGfx }) $header $(if ($header.StartsWith('UNIQUE_')) { 'UniqueGfxHeader' } else { 'GfxHeader' })
                $custom = @([regex]::Matches($body,'(?m)^\s*m_GfxHeader\s+\w+,\s*(?<destination>w6\w+)') | ForEach-Object { $_.Groups['destination'].Value })
                if ($custom.Count -gt 0) {
                    $unsupportedHeaders[$header] = "data/seasons/gfxHeaders.s:${header}: custom WRAM renderer destinations $($custom -join ',') are not implemented"
                } else { Export-SeasonGfxHeader $header ($header.StartsWith('UNIQUE_')) }
            }
        }
        Export-SeasonPalette @('PALH_0f', $record[4]) "world/rooms/$layoutId-$season"
        $mapping = (Convert-AssemblyInteger $record[5]).ToString('x2')
        if (-not $mappingSources.ContainsKey($mapping)) {
            $layoutHeaders = @(Read-AssemblyMacroInvocations (Join-Path $Disassembly 'data/seasons/tilesetHeaders.s') "tilesetLayoutGroup$mapping" 'm_TilesetLayoutHeader')
            if ($layoutHeaders.Count -ne 2) { throw "Seasons layout $mapping must resolve mapping and collision headers." }
            $mappingSources[$mapping] = @($layoutHeaders[0].Operands[1], $layoutHeaders[1].Operands[1])
        }
        Copy-GeneratedFile "tileset_layouts/seasons/$($mappingSources[$mapping][0]).bin" "world/rooms/mappings-$mapping.bin" $seasonDestination
        Copy-GeneratedFile "tileset_layouts/seasons/$($mappingSources[$mapping][1]).bin" "world/rooms/collisions-$mapping.bin" $seasonDestination
        $activeCollisions = (Convert-AssemblyInteger $record[0]) -shr 4
        $dungeon = (Convert-AssemblyInteger $record[0]) -band 15
        if ($dungeon -eq 15) { $dungeon = 255 }
        $unsupported = @($record[2],$record[3] | Where-Object { $unsupportedHeaders.ContainsKey($_) } | ForEach-Object { $unsupportedHeaders[$_] })
        if (($group -lt 4) -ne ($layoutGroup -lt 5)) {
            $unsupported += "data/seasons/tilesetAssignments.s: group $group room `$$($room.ToString('x2')) selects incompatible layout group $layoutGroup"
        }
        $support = if ($unsupported.Count -eq 0) { 'navigation' } else { $unsupported -join '; ' }
        $roomRows.Add((@($room.ToString('x2'), $season, $tileset.ToString('x2'), $layoutGroup, $record[2], $record[3], $record[4], $record[7].TrimStart('$'), $activeCollisions.ToString('x2'), $record[1].TrimStart('$'), $layoutId, $mapping, ($groupTilesets[$room] -shr 7),$group,$dungeon.ToString('x2'),"data/seasons/tilesetAssignments.s:group${group}Tilesets/tileset`$$($tileset.ToString('x2'))",$support) -join "`t"))
    }
}
}
# the mapping selector is retained separately from the room identity.
$roomRows[0] += "`tmapping`tpost-scroll-gfx`tgroup`tdungeon`tsource`tsupport"
Write-GeneratedTable((Join-Path $seasonDestination 'world/rooms.tsv'), $roomRows)
Copy-GeneratedFile 'rooms/seasons/roomPacks.bin' 'world/room_packs.bin' $seasonDestination
$packSeasons = @(Read-AssemblyDataDirectives (Join-Path $Disassembly 'data/seasons/roomPackSeasonTable.s') 'roomPackSeasonTable' '.db' | ForEach-Object { $_.Operands | ForEach-Object { Convert-AssemblyInteger $_ } })
Write-GeneratedBytes((Join-Path $seasonDestination 'world/pack_seasons.bin'), [byte[]]$packSeasons)
foreach ($header in @('GFXH_SCENE_OUTSIDE_ONOX_CASTLE', 'GFXH_SCENE_INSIDE_ONOX_CASTLE', 'GFXH_TEMPLEFALL_SCENE1',
        'GFXH_TEMPLEFALL_SCENE2', 'GFXH_TEMPLEFALL_SCENE3', 'GFXH_TEMPLEFALL_SCENE4', 'GFXH_TEMPLEFALL_SCENE5', 'GFXH_TEMPLEFALL_SCENE6', 'GFXH_TEMPLEFALL_SCENE7')) {
    Export-SeasonGfxHeader $header
}
Write-GeneratedTable((Join-Path $seasonDestination 'world/graphics.tsv'), $graphicsRows)
foreach ($palette in @('PALH_SEASONS_97', 'PALH_SEASONS_98', 'PALH_TILESET_ONOX_CASTLE_OUTSIDE_WINTER',
        'PALH_TILESET_SUBROSIA_TEMPLE_VARIANT_UNUSED', 'PALH_TILESET_OVERWORLD_SUMMER_A', 'PALH_TILESET_OVERWORLD_WINTER_A', 'PALH_TILESET_OVERWORLD_AUTUMN_A', 'PALH_SEASONS_99', 'PALH_SEASONS_9a')) {
    $headers = @('PALH_0f', $palette)
    if ($palette -in @('PALH_SEASONS_99', 'PALH_SEASONS_9a')) { $headers = @('PALH_0f', 'PALH_TILESET_ONOX_CASTLE_OUTSIDE_WINTER', $palette) }
    Export-SeasonPalette $headers "opening/$palette"
}
$castleLightning = [Collections.Generic.List[string]]::new()
foreach ($spec in @(@('onox-flash','screenFlashingData@data1'),@('din-height','objectOscillateZ_body@zOffsets'))) {
    $start = $seasonsSymbols[$spec[1]]
    if (!$start) { throw "Missing Seasons cutscene table $($spec[1])." }
    Write-GeneratedBytes((Join-Path $seasonDestination "opening/$($spec[0]).bin"), [byte[]]$seasonsRomBytes[$start..($start+7)])
}
$castleLightning.Add("# duration`tpalette`tsource")
foreach ($entry in @(Read-AssemblyDataDirectives (Join-Path $Disassembly 'object_code/seasons/interactions/88.s') 'seasonsTable_09_7f33' '.db')) {
    if ($entry.Operands[0] -eq '$ff') { break }
    if ($entry.Operands.Count -ne 2) { throw 'INTERAC_88: malformed castle lightning row.' }
    $castleLightning.Add("$(Convert-AssemblyInteger $entry.Operands[0])`t$(Convert-AssemblyInteger $entry.Operands[1])`tobject_code/seasons/interactions/88.s:seasonsTable_09_7f33")
}
Write-GeneratedTable((Join-Path $seasonDestination 'opening/castle_lightning.tsv'), $castleLightning)
foreach ($address in @(0x44e8, 0x49b0, 0x4a10, 0x49e0, 0x4a40)) {
    $colors = [byte[]]::new(72)
    for ($index = 0; $index -lt 24; $index++) {
        $offset = $seasonsSymbols['paletteDataStart'] + ($address - 0x4000) + $index * 2
        $value = [int]$seasonsRomBytes[$offset] -bor ([int]$seasonsRomBytes[$offset + 1] -shl 8)
        foreach ($component in 0..2) { $colors[$index * 3 + $component] = ($value -shr ($component * 5)) -band 31 }
    }
    Write-GeneratedBytes((Join-Path $seasonDestination ('opening/palette-' + $address.ToString('x4') + '.bin')), $colors)
}
foreach ($name in @('spr_link', 'gfx_hud', 'gfx_font', 'gfx_font_jp', 'gfx_font_tradeitems', 'gfx_font_heartpiece', 'spr_item_icons_1', 'spr_item_icons_2', 'spr_item_icons_3', 'spr_din_1', 'spr_din_2', 'spr_impa', 'spr_onox_1', 'spr_onox_2')) { Copy-SeasonGraphic $name }
Write-GeneratedBytes((Join-Path $seasonDestination 'opening/hud_palette.bin'), (Read-PaletteBytes 'paletteData4830' 4 $seasonPalettes))
Write-GeneratedBytes((Join-Path $seasonDestination 'metadata/commonBgPalette0.bin'), (Read-PaletteBytes 'paletteData4830' 4 $seasonPalettes))
Write-GeneratedBytes((Join-Path $seasonDestination 'inventory/palette_sprites.bin'), (Read-PaletteBytes 'standardSpritePaletteData' 24 $seasonPalettes))
foreach ($layout in @('normal', 'extra_hearts', 'biggoron_sword')) {
    foreach ($kind in @('map', 'flg')) { Copy-GeneratedFile "gfx_compressible/common/${kind}_hud_${layout}.bin" "hud/${kind}_hud_${layout}.bin" $seasonDestination }
}
Copy-GeneratedFile 'gfx_compressible/common/spr_biggoron_sword_icon.png' 'hud/spr_biggoron_sword_icon.png' $seasonDestination
Copy-SeasonGraphic 'spr_common_sprites'
$terrainPath = Join-Path $Disassembly 'data/terrainEffects.s'
function Read-SeasonTerrainOam([string]$label) {
    return ((Read-IntroOamParts $terrainPath $label).Split(';') | ForEach-Object {
        (($_.Split(',') | ForEach-Object { [Convert]::ToInt32($_, 16) }) -join ',')
    }) -join ';'
}
Write-GeneratedTable((Join-Path $seasonDestination 'effects/terrain_shadow.tsv'), @(
    "# sprite`ttile-base`tpalette`toam`tsource",
    "spr_common_sprites`t0`t0`t$(Read-SeasonTerrainOam 'shadowAnimation')`tdata/terrainEffects.s:shadowAnimation"))
$terrainRows = [Collections.Generic.List[string]]::new()
$terrainRows.Add("# kind`ttile`tframe`tduration`tsound`tsound-start`tsound-period`tsound-duration`tsprite`ttile-base`tpalette`toam`tsource")
foreach ($frame in 0..1) {
    $label = "greenGrassAnimationFrame$frame"
    $terrainRows.Add("grass`tf8,f9`t$frame`t0`t00`t0`t0`t0`tspr_common_sprites`t0`t0`t$(Read-SeasonTerrainOam $label)`tdata/terrainEffects.s:$label")
}
foreach ($frame in 0..3) {
    $label = "puddleAnimationFrame$frame"
    $terrainRows.Add("puddle`tfa,fb,fc`t$frame`t8`t87`t3`t18`t6`tspr_common_sprites`t0`t0`t$(Read-SeasonTerrainOam $label)`tdata/terrainEffects.s:$label")
}
Write-GeneratedTable((Join-Path $seasonDestination 'effects/link_terrain_effects.tsv'), $terrainRows)
$seedHeader = Read-SeasonHeader $seasonHeaders 'PALH_SEASONS_ab' 'PaletteHeader'
if ($seedHeader -notmatch 'm_PaletteHeaderSpr\s+7,\s*1,\s*(\w+)') { throw 'Maku Seed palette header $ab lost its sprite slot.' }
Write-GeneratedBytes((Join-Path $seasonDestination 'npcs/maku-seed-palette.bin'), [byte[]](Read-PaletteBytes $Matches[1] 4 $seasonPalettes))
if ((Read-SeasonHeader $seasonHeaders 'PALH_SEASONS_9b' 'PaletteHeader') -notmatch 'm_PaletteHeaderSpr\s+6,\s*1,\s*(\w+)') {
    throw 'miscStatusObjects.s: fountain palette header $9b lost OBJ palette 6.'
}
Write-GeneratedBytes((Join-Path $seasonDestination 'npcs/fountain-palette.bin'), [byte[]](Read-PaletteBytes $Matches[1] 4 $seasonPalettes))
if ((Read-SeasonHeader $seasonHeaders 'PALH_SEASONS_86' 'PaletteHeader') -notmatch 'm_PaletteHeaderSpr\s+6,\s*1,\s*\$deb0') {
    throw 'Deku Scrub palette header $86 must copy base tileset BG palette 6 to OBJ palette 6.'
}
$textboxPalettes = [Collections.Generic.List[byte]]::new()
foreach ($header in @('PALH_0e', 'PALH_0d', 'PALH_0e')) {
    $body = Read-SeasonHeader $seasonHeaders $header 'PaletteHeader'
    $match = [regex]::Match($body, 'm_PaletteHeaderBg\s+1,\s*1,\s*(?<label>\w+)')
    if (-not $match.Success) { throw "Seasons $header does not supply textbox BG palette $01." }
    $textboxPalettes.AddRange([byte[]](Read-PaletteBytes $match.Groups['label'].Value 4 $seasonPalettes))
}
Write-GeneratedBytes((Join-Path $seasonDestination 'metadata/textboxBgPalette1.bin'), $textboxPalettes.ToArray())

# full text control streams are resolved before presentation, including aliases,
# calls, jumps and physical fallthrough to the next YAML record.
$yaml = Read-ImportText (Join-Path $Disassembly 'text/seasons/text.yaml')
$rawTexts = @{}; $textOrder = [Collections.Generic.List[int]]::new(); $textEntries = @{}; $fallthroughs = @{}
foreach ($entry in [regex]::Matches($yaml, '(?ms)^  - name:(?<names>[^\r\n]*\r?\n(?:    - TX_[0-9a-f]{4}\r?\n)*)(?<rest>.*?)(?=^  - name:|\z)')) {
    $names = @([regex]::Matches($entry.Groups['names'].Value, 'TX_([0-9a-f]{4})') | ForEach-Object { [Convert]::ToInt32($_.Groups[1].Value, 16) })
    $body = [regex]::Match($entry.Groups['rest'].Value, '(?ms)^    text: \|(?:\d+)?-\r?\n(?<body>(?:      [^\r\n]*(?:\r?\n|\z))+)')
    $raw = if ($body.Success) { (($body.Groups['body'].Value.TrimEnd("`r", "`n") -split '\r?\n') | ForEach-Object { $_.Substring(6) }) -join "`n" } else { '' }
    foreach ($id in $names) {
        $rawTexts[$id] = $raw
        $textEntries[$id] = $textOrder.Count
        $fallthroughs[$id] = $entry.Groups['rest'].Value -match '(?m)^    null_terminator: False\s*$'
    }
    if ($names.Count -gt 0) { $textOrder.Add($names[0]) }
}
$seasonTextFallthroughIds = @{}
foreach ($id in $rawTexts.Keys) {
    if (-not $fallthroughs[$id]) { continue }
    $next = $textEntries[$id] + 1
    if ($next -ge $textOrder.Count) { throw "Seasons TX_$($id.ToString('x4')) falls outside the text table." }
    $seasonTextFallthroughIds[$id] = $textOrder[$next]
}
function Resolve-SeasonText([int]$id, [Collections.Generic.HashSet[int]]$visiting) {
    $message = Resolve-DialogueText $id $rawTexts $seasonTextFallthroughIds @{} $visiting $false 'text/seasons/text.yaml'
    return Normalize-DialogueText $message -preservePosition $true
}
$texts = @{}; $textRows = [Collections.Generic.List[string]]::new(); $textRows.Add("# id`tmessage-base64`tsource")
foreach ($id in @((0x0c00..0x0c18) + @(0x1719,0x171a) + (0x1e00..0x1e06) + (0x2500..0x2505))) {
    if (-not $rawTexts.ContainsKey($id)) { continue }
    $texts[$id] = Resolve-SeasonText $id ([Collections.Generic.HashSet[int]]::new())
    $textRows.Add("$($id.ToString('x4'))`t$([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($texts[$id])))`ttext/seasons/text.yaml:TX_$($id.ToString('x4'))")
}
Write-GeneratedTable((Join-Path $seasonDestination 'opening/text.tsv'), $textRows)

$seasonTreasureTexts = @{}
$seasonNpcTexts = @{}
foreach ($id in @($rawTexts.Keys | Sort-Object)) {
    $seasonNpcTexts[$id] = Resolve-SeasonText $id ([Collections.Generic.HashSet[int]]::new())
}
$seasonFluteTexts = @{}
foreach ($id in @(0x510c,0x510f)) {
    $seasonFluteTexts[$id] = Resolve-SeasonText $id ([Collections.Generic.HashSet[int]]::new())
}
foreach ($id in @($rawTexts.Keys | Where-Object { $_ -lt 0x100 })) {
    $seasonTreasureTexts[$id] = Resolve-SeasonText $id ([Collections.Generic.HashSet[int]]::new())
}

$seasonTileInteractionTexts = @{}
foreach ($id in @($rawTexts.Keys | Where-Object { ($_ -ge 0x2e00 -and $_ -lt 0x2f00) -or ($_ -ge 0x5100 -and $_ -le 0x510a) -or $_ -in @(0x510d, 0x510e, 0x0901) })) {
    $seasonTileInteractionTexts[$id] = Resolve-SeasonText $id ([Collections.Generic.HashSet[int]]::new())
}

$seasonInventoryTexts = @{}
foreach ($id in @($rawTexts.Keys | Where-Object { ($_ -ge 0x0900 -and $_ -lt 0x0a00) -or ($_ -ge 0x3040 -and $_ -lt 0x30c0) })) {
    $seasonInventoryTexts[$id] = Resolve-SeasonText $id ([Collections.Generic.HashSet[int]]::new())
}
$seasonMapTexts = @{}
foreach ($id in @($rawTexts.Keys | Where-Object { ($_ -ge 0x0200 -and $_ -lt 0x0400) -or ($_ -ge 0x1700 -and $_ -lt 0x1800) })) {
    $seasonMapTexts[$id] = Resolve-SeasonText $id ([Collections.Generic.HashSet[int]]::new())
}

# the driver code is shared; its game-specific song pointers/data are not.
Write-GeneratedBytes((Join-Path $seasonDestination 'audio/sound_data.bin'), [byte[]]$seasonsRomBytes[0xe4000..0xfbfff])
foreach ($name in @('waveforms', 'noise_frequencies', 'frequencies', 'envelope_delays')) {
    Write-GeneratedBytes((Join-Path $seasonDestination "audio/$name.bin"), [IO.File]::ReadAllBytes((Join-Path $destination "audio/$name.bin")))
}
$roomMusic = [byte[]]::new(1536)
foreach ($group in 0..5) {
    $sourceGroup = if ($group -in @(2, 3)) { 1 } else { $group }
    $bytes = [IO.File]::ReadAllBytes((Join-Path $Disassembly "audio/seasons/group${sourceGroup}IDs.bin"))
    if ($bytes.Length -ne 256) { throw "Seasons music group ${group}: expected 256 room assignments." }
    [Array]::Copy($bytes, 0, $roomMusic, $group * 256, 256)
}
Write-GeneratedBytes((Join-Path $seasonDestination 'audio/room_music.bin'), $roomMusic)

# actors retain the original graphics, complete chained uploads, animation
# parameters, loop anchors and contiguous OAM pointer domains.
$presentation = Read-InteractionPresentation 'seasons'
$interactionPath = Join-Path $Disassembly 'data/seasons/interactionData.s'
$gfxPath = Join-Path $Disassembly 'data/seasons/objectGfxHeaders.s'
$gfxNodes = @(Read-AssemblyMacroInvocations $gfxPath '' 'm_ObjectGfxHeader')
$actorRows = [Collections.Generic.List[string]]::new()
$actorRows.Add("# id`tsubid`tsprite`ttile-base`tpalette`tdefault-animation`tappend-sprites`tsource-offset`tsource`tsource-inverted")
$animationRows = [Collections.Generic.List[string]]::new()
$animationRows.Add("# id`tindex`tframes`tsource")
foreach ($id in @(0x4e, 0x4f, 0x9d, 0x9f, 0xa5, 0x77, 0x86, 0x88, 0x05, 0x08, 0x84)) {
    $hex = $id.ToString('x2')
    $entry = @(Read-AssemblyMacroInvocations $interactionPath '' 'm_InteractionData' | Where-Object Comment -eq "`$$hex")
    if ($entry.Count -ne 1) { throw "Seasons interaction `$$hex has no unique graphics record." }
    $records = @(if ($entry[0].Operands[0].StartsWith('$')) { $entry } else {
        @(Read-AssemblyMacroInvocations $interactionPath $entry[0].Operands[0] 'm_InteractionSubidData')
    })
    for ($subid = 0; $subid -lt $records.Count; $subid++) {
        $fields = $records[$subid].Operands
        $gfx = Convert-AssemblyInteger $fields[0]
        $tileBase = (Convert-AssemblyInteger $fields[1]) -band 0x7f
        $flags = Convert-AssemblyInteger $fields[2]
        $sprite = if ($gfx -ne 0) { $gfxNodes[$gfx].Operands[0] }
            elseif (($flags -band 0x80) -ne 0) { 'spr_common_sprites' }
            elseif ($id -eq 0x77) { 'spr_templefall' }
            else { throw "Seasons interaction `$$hex has unbound fixed OBJ graphics." }
        Copy-SeasonGraphic $sprite
        $append = [Collections.Generic.List[string]]::new()
        # $4e:$06 selects Din's extra graphics through $cc1d/$cc1e.
        if ($sprite -eq 'spr_din_1') { Copy-SeasonGraphic 'spr_din_2'; $append.Add('spr_din_2') }
        if ($id -eq 0x4f -and $subid -eq 0) { Copy-SeasonGraphic 'spr_din_crystal'; $append.Add('spr_din_crystal') }
        $sourceOffset = if ($gfxNodes[$gfx].Operands.Count -ge 3) { $gfxNodes[$gfx].Operands[2].TrimStart('$') } else { '0000' }
        $appendSources = @($append | ForEach-Object { "${_}:$([int](Get-ImportSpriteSourceGrayscaleInverted $_))" }) -join ','
        $actorRows.Add("$hex`t$($subid.ToString('x2'))`t$sprite`t$tileBase`t$(($flags -shr 4) -band 7)`t$($flags -band 15)`t$appendSources`t$sourceOffset`tdata/seasons/interactionData.s:`$$hex`t$([int](Get-ImportSpriteSourceGrayscaleInverted $sprite))")
    }
    $table = $presentation.Tables["interaction${hex}Animations"]
    if ($null -eq $table) { throw "Seasons interaction `$$hex has no animation table." }
    $animationCount = if ($id -eq 0x9f) { 1 } else { $table.Count }
    for ($index = 0; $index -lt $animationCount; $index++) {
        $animation = Resolve-InteractionPresentation $presentation $id $index
        if (-not $animation -or $animation -match '@(?:\||$)') { throw "Seasons interaction `$$hex animation `$$($index.ToString('x2')) has missing OAM." }
        $animationRows.Add("$hex`t$($index.ToString('x2'))`t$animation`tdata/seasons/interactionAnimations.s:$($table[$index])")
    }
}
$partAnimationPath = Join-Path $Disassembly 'data/seasons/partAnimations.s'
$partOamPath = Join-Path $Disassembly 'data/seasons/partOamData.s'
$partLabel = @(Read-AssemblyDataDirectives $partAnimationPath 'part27Animations' '.dw')[0].Operands[0]
$partDefinitions = Read-AssemblyAnimationDefinitions $partAnimationPath 'partAnimation[0-9a-f]+(?:Loop)?'
$lightningFrames = $partDefinitions[$partLabel].Frames
$partPointers = @(Read-AssemblyDataDirectives $partAnimationPath 'part27OamDataPointers' '.dw' | ForEach-Object { $_.Operands[0] })
$frames = [Collections.Generic.List[string]]::new()
foreach ($frame in $lightningFrames) {
    $oam = Read-IntroOamParts $partOamPath $partPointers[$frame.PointerOffset / 2]
    $decimalOam = (@($oam.Split(';') | ForEach-Object { (@($_.Split(',') | ForEach-Object { [Convert]::ToInt32($_, 16) }) -join ',') }) -join ';')
    $frames.Add((Format-NpcAnimationFrame $frame $decimalOam))
}
# PART $27 has its own dispatch bank; this visual is not an INTERAC $27 record.
Copy-SeasonGraphic 'spr_projectiles_2'
$actorRows.Add("27`t00`tspr_projectiles_2`t14`t4`t0`t`t0000`tdata/seasons/partData.s:PART_LIGHTNING`t$([int](Get-ImportSpriteSourceGrayscaleInverted 'spr_projectiles_2'))")
$animationRows.Add("27`t00`t$(Join-NpcAnimationFrames $frames $partDefinitions[$partLabel].LoopStart)`tdata/seasons/partAnimations.s:$partLabel")
$nativeLightning = @($lightningFrames | ForEach-Object { "$($_.Duration.ToString('x2')):$($_.Parameter.ToString('x2'))" }) -join ','
Write-GeneratedTable((Join-Path $seasonDestination 'effects/lightning_native.tsv'), @('# z-offsets`tframes`tshake`tdebris-offsets', "c0,d0,e0,f0,00`t$nativeLightning`t06`t02:06,00:fb,ff:07,fd:fc,00:05"))
Write-GeneratedTable((Join-Path $seasonDestination 'opening/actors.tsv'), $actorRows)
Write-GeneratedTable((Join-Path $seasonDestination 'opening/animations.tsv'), $animationRows)

# preserve source object-list order, including the scenery/helper slot.
$placements = [Collections.Generic.List[string]]::new()
$placements.Add("# index`tid`tsubid`ty`tx`tsource")
$nodes = @(Read-AssemblyMacroInvocations (Join-Path $Disassembly 'objects/seasons/extraData3.s') 'objectData7e4e' 'obj_Interaction')
if ($nodes.Count -ne 7) { throw 'objects/seasons/extraData3.s:objectData7e4e: expected seven troupe slots.' }
for ($index = 0; $index -lt $nodes.Count; $index++) {
    $placements.Add("$index`t$(($nodes[$index].Operands -replace '^\$', '') -join "`t")`tobjects/seasons/extraData3.s:objectData7e4e")
}
Write-GeneratedTable((Join-Path $seasonDestination 'opening/troupe.tsv'), $placements)

# roomGfxChanges.s writes vertical tile pairs, then an ordered collision list.
Copy-SeasonGraphic 'spr_caravan'
$scenery = [Collections.Generic.List[string]]::new()
$scenery.Add("# room`tkind`tposition`ttile`tattribute`tsource")
foreach ($spec in @(@(0x98, 'dinsTroupeVramAndCollisions'), @(0x97, 'roomTileChangesAfterLoad0e@vramTilesAndCollisions'))) {
    $cursor = $seasonsSymbols[$spec[1]]
    if ($null -eq $cursor) { throw "roomGfxChanges.s: missing $($spec[1])." }
    while ($seasonsRomBytes[$cursor] -ne 0) {
        $position = [int]$seasonsRomBytes[$cursor] -bor ([int]$seasonsRomBytes[$cursor + 1] -shl 8)
        $cursor += 2
        $position -= $seasonsSymbols['w3VramTiles']
        if ($position -lt 0 -or $position -ge 512) { throw "roomGfxChanges.s: invalid troupe VRAM offset $position." }
        while ($seasonsRomBytes[$cursor] -ne 0) {
            $tile = $seasonsRomBytes[$cursor]; $attribute = $seasonsRomBytes[$cursor + 1]; $cursor += 2
            $scenery.Add("$($spec[0].ToString('x2'))`tmapping`t$($position.ToString('x3'))`t$($tile.ToString('x2'))`t$($attribute.ToString('x2'))`tcode/seasons/roomGfxChanges.s:$($spec[1])")
            $position++
        }
        $cursor++
    }
    $cursor++
    while ($seasonsRomBytes[$cursor] -ne 0) {
        $position = [int]$seasonsRomBytes[$cursor++]; $collision = if (($position -band 0x80) -ne 0) { '05' } else { '0f' }
        $scenery.Add("$($spec[0].ToString('x2'))`tcollision`t$(($position -band 0x7f).ToString('x3'))`t$collision`t00`tcode/seasons/roomGfxChanges.s:$($spec[1])")
    }
}
$gateSource=Read-ImportText (Join-Path $Disassembly 'code/seasons/roomSpecificTileChanges.s')
if($gateSource -notmatch '(?s)tileReplacement_group0Mapd9:.*?bit 7,\(hl\).*?ld hl,wRoomLayout\+\$14\s+ld a,\$bf\s+ldi \(hl\),a\s+ld \(hl\),a\s+ld l,\$24\s+ld a,\$a9\s+ldi \(hl\),a\s+inc a\s+ld \(hl\),a'){
    throw 'roomSpecificTileChanges.s: Maku gate room-flag $80 substitutions changed.'
}
foreach($write in @(@(0x14,0xbf),@(0x15,0xbf),@(0x24,0xa9),@(0x25,0xaa))){
    $scenery.Add("d9`tgate-tile`t$($write[0].ToString('x3'))`t$($write[1].ToString('x2'))`t00`tcode/seasons/roomSpecificTileChanges.s:tileReplacement_group0Mapd9")
}
$hollyDoor = $seasonsSymbols['tileReplacement_group0Map7f']
if (!$hollyDoor -or [Convert]::ToHexString($seasonsRomBytes[$hollyDoor..($hollyDoor+11)]) -notmatch '^FA4ECCFE(?<season>03)C021(?<position>[0-9A-F]{2})CF36(?<tile>[0-9A-F]{2})C9$') {
    throw 'roomSpecificTileChanges.s: expected Holly winter door layout write.'
}
$scenery.Add("7f`tseason-tile`t0$($Matches.position.ToLowerInvariant())`t$($Matches.tile.ToLowerInvariant())`t$($Matches.season)`tcode/seasons/roomSpecificTileChanges.s:tileReplacement_group0Map7f")
Write-GeneratedTable((Join-Path $seasonDestination 'world/scenery.tsv'), $scenery)

$roomFlagTiles = [Collections.Generic.List[string]]::new()
$roomFlagTiles.Add("# group`troom`tflag-group`tflag-room`tmask`tposition`ttile`twhen-set`tseason`tsource")

# Mr. Write's house restores the lit tile before the NPC checks the same flag.
$label = 'tileReplacement_group2_3Mapa4'
$at = $seasonsSymbols[$label]
if (!$at -or [Convert]::ToHexString($seasonsRomBytes[$at..($at+11)]) -notmatch '^CD....E640C82136CF3609C9$') {
    throw "${label}: expected the room flag `$40 replacement with TILEINDEX_LIT_TORCH."
}
foreach ($group in 2,3) {
    $roomFlagTiles.Add(("{0}`ta4`t1`ta4`t{1:x2}`t{2:x2}`t{3:x2}`t1`t*`t{4}" -f
        $group,$seasonsRomBytes[$at+4],$seasonsRomBytes[$at+7],$seasonsRomBytes[$at+10],$label))
}

# Horon's indoor portal has two independent PART $0c requests. On return
# the layout handler writes complete tiles even if a part could not spawn.
$label = 'horonVillagePortalBridgeSpawner'
$at = $seasonsSymbols[$label]
if (!$at -or [Convert]::ToHexString($seasonsRomBytes[$at..($at+69)]) -notmatch
    '^CD....200FAFEA32CCCD....E640C2....CD....FA32CCB7C8CD....CBF63E4DCD....0147001E08CD....0114011E06CD....C3....CD....C0360C2EC7732EC9702ECB71C9$') {
    throw "${label}: expected the switch reset, flag `$40 gate and ordered north/east PART requests."
}
$requests = @("# position`tangle`thalf-steps")
foreach ($offset in 36,44) {
    $requests += ("{0:x2}`t{1}`t{2}" -f $seasonsRomBytes[$at+$offset],$seasonsRomBytes[$at+$offset+1],$seasonsRomBytes[$at+$offset+3])
}
Write-GeneratedTable((Join-Path $seasonDestination 'objects/horon_portal_bridge.tsv'), $requests)
$label = 'tileReplacement_group2_3Mapab'
$at = $seasonsSymbols[$label]
if (!$at -or [Convert]::ToHexString($seasonsRomBytes[$at..($at+28)]) -notmatch
    '^CD....E640C82114CF3E6D2222773E6A2E47772E37772E27772E1777C9$') {
    throw "${label}: expected three horizontal and four vertical bridge tiles."
}
foreach ($group in 2,3) {
    foreach ($i in 0..2) {
        $roomFlagTiles.Add(("{0}`tab`t1`tab`t40`t{1:x2}`t{2:x2}`t1`t*`t{3}" -f $group,($seasonsRomBytes[$at+7]+$i),$seasonsRomBytes[$at+10],$label))
    }
    foreach ($offset in 17,20,23,26) {
        $roomFlagTiles.Add(("{0}`tab`t1`tab`t40`t{1:x2}`t{2:x2}`t1`t*`t{3}" -f $group,$seasonsRomBytes[$at+$offset],$seasonsRomBytes[$at+15],$label))
    }
}

# the left cave mouth reads the indoor door's flag. The right mouth uses singleTileChanges.s.
$label = 'tileReplacement_group1Map35'
$at = $seasonsSymbols[$label]
if (!$at -or [Convert]::ToHexString($seasonsRomBytes[$at..($at+11)]) -notmatch '^FA(?<room>..)C9E6(?<mask>..)C821(?<position>..)CF36(?<tile>..)C9$') {
    throw "${label}: expected a group 4 room flag test and one conditional layout write."
}
$roomFlagTiles.Add(("1`t35`t4`t{0}`t{1}`t{2}`t{3}`t1`t*`t{4}" -f
    $Matches.room.ToLowerInvariant(), $Matches.mask.ToLowerInvariant(),
    $Matches.position.ToLowerInvariant(), $Matches.tile.ToLowerInvariant(), $label))

# roomSpecificTileChanges.s applies these initial layout writes while house bit 6 is clear.
$outside = $seasonsSymbols['tileReplacement_group0Map62']
$inside = $seasonsSymbols['tileReplacement_group2_3Mapb5']
$rect = $seasonsSymbols['tileReplacement_group0Map62@rect']
if ([Convert]::ToHexString($seasonsRomBytes[$outside..($outside+18)]) -notmatch '^26C82E(?<room>..)CB76C021....CD....21(?<pos>..)CF36(?<tile>..)C9$') {
    throw 'Unexpected floodgate exterior flag predicate or water layout.'
}
$flagRoom = $Matches.room.ToLowerInvariant()
$waterPosition = $Matches.pos.ToLowerInvariant()
$waterTile = $Matches.tile.ToLowerInvariant()
$origin, $height, $width, $puddle = $seasonsRomBytes[$rect..($rect+3)]
foreach ($y in 0..($height-1)) { foreach ($x in 0..($width-1)) {
    $roomFlagTiles.Add(("0`t62`t1`t{0}`t40`t{1:x2}`t{2:x2}`t0`t*`ttileReplacement_group0Map62" -f $flagRoom,($origin+16*$y+$x),$puddle))
}}
$roomFlagTiles.Add("0`t62`t1`t$flagRoom`t40`t$waterPosition`t$waterTile`t0`t*`ttileReplacement_group0Map62")
if ([Convert]::ToHexString($seasonsRomBytes[$inside..($inside+11)]) -notmatch '^CD....CB76C021(?<pos>..)CF36(?<tile>..)C9$') {
    throw 'Unexpected floodgate interior flag predicate or puddle layout.'
}
foreach ($group in 2,3) {
    $roomFlagTiles.Add("$group`t$flagRoom`t1`t$flagRoom`t40`t$($Matches.pos.ToLowerInvariant())`t$($Matches.tile.ToLowerInvariant())`t0`t*`ttileReplacement_group2_3Mapb5")
}

# the four upstream rooms test the keyhole's flag, not their own. Follow the
# ROM's rectangle pointers in call order. Open rooms use their normal layouts.
function Add-FloodRectangle($roomId, $flagRoomId, $pointerAt, $whenSet, $season, $label) {
    $pointer = [BitConverter]::ToUInt16($seasonsRomBytes, $pointerAt)
    $at = ($pointerAt -band 0xffffc000) + ($pointer -band 0x3fff)
    if ($at -ne $seasonsSymbols[$label]) { throw "${label}: unexpected floodgate rectangle pointer." }
    $origin, $height, $width, $tile = $seasonsRomBytes[$at..($at+3)]
    if (!$height -or !$width -or ($origin -shr 4)+$height -gt 8 -or ($origin -band 15)+$width -gt 10) {
        throw "${label}: rectangle falls outside the overworld layout."
    }
    for ($y=0; $y -lt $height; $y++) {
        for ($x=0; $x -lt $width; $x++) {
            $position = $origin + 16*$y + $x
            $roomFlagTiles.Add(("0`t{0:x2}`t0`t{1:x2}`t80`t{2:x2}`t{3:x2}`t{4}`t{5}`t{6}" -f
                $roomId,$flagRoomId,$position,$tile,$whenSet,$season,$label))
        }
    }
}
$keyholeRoom = 0x81
foreach ($roomId in 0x60,0x61,0x70,0x71) {
    $label = 'tileReplacement_group0Map' + $roomId.ToString('x2')
    $at = $seasonsSymbols[$label]
    $code = [Convert]::ToHexString($seasonsRomBytes[$at..($at+19)])
    if ($code -notmatch '^3E81CD....CB7EC021....(CD....21....)?C3....') {
        throw "${label}: unexpected keyhole flag test or rectangle calls."
    }
    if ($seasonsSymbols.ContainsKey("$label@rect")) {
        Add-FloodRectangle $roomId $keyholeRoom ($at+9) 0 '*' "$label@rect"
    } else {
        Add-FloodRectangle $roomId $keyholeRoom ($at+9) 0 '*' "$label@rect1"
        Add-FloodRectangle $roomId $keyholeRoom ($at+15) 0 '*' "$label@rect2"
    }
}
$label = 'tileReplacement_group0Map81'
$at = $seasonsSymbols[$label]
if ([Convert]::ToHexString($seasonsRomBytes[$at..($at+28)]) -notmatch '^CD....CB7E200621....C3....21....FA4ECCFE03280321....C3....$') {
    throw "${label}: unexpected keyhole flag or winter check."
}
Add-FloodRectangle $keyholeRoom $keyholeRoom ($at+8) 0 '*' "$label@rect1"
foreach ($season in 0..3) {
    if ($season -eq $seasonsRomBytes[$at+20]) {
        Add-FloodRectangle $keyholeRoom $keyholeRoom ($at+14) 1 $season "$label@rect3"
    } else {
        Add-FloodRectangle $keyholeRoom $keyholeRoom ($at+24) 1 $season "$label@rect2"
    }
}
Write-GeneratedTable((Join-Path $seasonDestination 'world/room_flag_tiles.tsv'), $roomFlagTiles)

# native Link and the pregame orb use the same typed sprite-frame presentation
# as Ages, resolved from Seasons' own pointer/animation/OAM tables.
$linkPath = Join-Path $Disassembly 'data/seasons/specialObjectAnimationData.s'
$linkOamPath = Join-Path $Disassembly 'data/seasons/specialObjectOamData.s'
$linkGfx = @(Read-AssemblyMacroInvocations $linkPath 'specialObject08GfxPointers' 'm_SpecialObjectGfxPointer')
$linkOam = @(Read-AssemblyDataDirectives $linkPath 'specialObject09OamDataPointers' '.dw' | ForEach-Object { $_.Operands[0] })
$linkPointers = @(Read-AssemblyDataDirectives $linkPath 'specialObject08AnimationDataPointers' '.dw' | ForEach-Object { $_.Operands[0] })
$linkDefinitions = Read-AssemblyAnimationDefinitions $linkPath 'animation(?:Data|Loop)[A-Za-z0-9_]+' $false
$linkRows = [Collections.Generic.List[string]]::new(); $linkRows.Add("# kind`tindex`tduration`tsource-offset`tbase-palette`toam-parts")
$linkLoopRows = [Collections.Generic.List[string]]::new(); $linkLoopRows.Add("# animation`tloop-start`tparameters`tsource")
foreach ($animation in 0..($linkPointers.Count - 1)) {
    $definition = $linkDefinitions[$linkPointers[$animation]]
    if ($null -eq $definition) { throw "Seasons Link animation $animation has no resolved stream." }
    foreach ($direction in 0..3) {
    $vram = [int[]]::new(256); for ($tile = 0; $tile -lt 256; $tile++) { $vram[$tile] = -1 }
    $index = 0
    foreach ($frame in $definition.Frames) {
        $pointer = $frame.PointerOffset + $(if ($frame.PointerOffset -ge 0x40) { $direction } else { 0 })
        $gfx = $linkGfx[$pointer]
        $sourceTile = (Convert-AssemblyInteger $gfx.Operands[2]) / 16
        $count = Convert-AssemblyInteger $gfx.Operands[3]
        foreach ($tile in 0..($count - 1)) { $vram[$tile] = $sourceTile + $tile }
        $parts = Read-IntroOamParts $linkOamPath $linkOam[(Convert-AssemblyInteger $gfx.Operands[0])]
        $parts = (@($parts.Split(';') | ForEach-Object {
            $fields = $_.Split(','); $tile = [Convert]::ToInt32($fields[2], 16) -band 0xfe
            if ($vram[$tile] -lt 0 -or $vram[$tile + 1] -ne $vram[$tile] + 1) { throw "Seasons Link $animation frame $index references an unresolved partial tile upload." }
            "$($fields[0]),$($fields[1]),$($vram[$tile].ToString('x2')),$($fields[3])"
        }) -join ';')
        $kind = 'link-native-' + $animation.ToString('x2') + '-' + $direction
        $linkRows.Add("$kind`t$index`t$($frame.Duration)`t0000`t0`t$parts")
        if ($direction -eq 0 -and $animation -in @(8, 5)) {
            $kind = if ($animation -eq 8) { 'link-spin' } else { 'link-vanish' }
            $linkRows.Add("$kind`t$index`t$($frame.Duration)`t0000`t0`t$parts")
        }
        $index++
    }
    }
    $parameters = ($definition.Frames | ForEach-Object { $_.Parameter.ToString('x2') }) -join ','
    $linkLoopRows.Add("$($animation.ToString('x2'))`t$($definition.LoopStart)`t$parameters`tdata/seasons/specialObjectAnimationData.s:$($linkPointers[$animation])")
}
$sparkle = @(Read-AssemblyMacroInvocations $interactionPath 'interaction84SubidData' 'm_InteractionSubidData')
$sparkleOam = @(Read-AssemblyDataDirectives (Join-Path $Disassembly 'data/seasons/interactionAnimations.s') 'interaction84OamDataPointers' '.dw' | ForEach-Object { $_.Operands[0] })
foreach ($subid in @(9, 6)) {
    $fields = $sparkle[$subid].Operands
    $flags = Convert-AssemblyInteger $fields[2]
    $baseTile = (Convert-AssemblyInteger $fields[1]) -band 0x7f
    $gfx = $gfxNodes[(Convert-AssemblyInteger $fields[0])]
    $offset = (Convert-AssemblyInteger $gfx.Operands[2]) + $baseTile * 16
    $label = $presentation.Tables['interaction84Animations'][$flags -band 15]
    $index = 0
    foreach ($frame in $presentation.Definitions[$label].Frames) {
        $parts = Read-IntroOamParts (Join-Path $Disassembly 'data/seasons/interactionOamData.s') $sparkleOam[$frame.PointerOffset / 2]
        $kind = if ($subid -eq 9) { 'orb-descend' } else { 'orb-vanish' }
        $linkRows.Add("$kind`t$index`t$($frame.Duration)`t$($offset.ToString('x4'))`t$(($flags -shr 4) -band 7)`t$parts")
        $index++
    }
}
Write-GeneratedTable((Join-Path $seasonDestination 'cutscenes/new_game_intro_sprites.tsv'), @($linkRows[0]) + @($linkRows | Select-Object -Skip 1 | Sort-Object { $parts = $_.Split("`t"); $parts[0] + ([int]$parts[1]).ToString('d4') }))
Write-GeneratedTable((Join-Path $seasonDestination 'opening/link_loops.tsv'), $linkLoopRows)
$spin = $linkDefinitions[$linkPointers[8]].Frames
$vanish = $linkDefinitions[$linkPointers[5]].Frames
$linkNativeSource = Read-ImportText (Join-Path $Disassembly 'object_code/seasons/specialObjects/linkInCutscene.s')
$initialization = [regex]::Match($linkNativeSource, '(?ms)^linkCutsceneA:.*?ld \(hl\),\$(?<lo>[0-9a-f]{2})\s+inc hl\s+ld \(hl\),\$(?<hi>[0-9a-f]{2}).*?ld l,SpecialObject.yh\s+ld \(hl\),\$(?<y>[0-9a-f]{2}).*?ld l,SpecialObject.xh\s+ld \(hl\),\$(?<x>[0-9a-f]{2})')
if (-not $initialization.Success) { throw 'Seasons linkCutsceneA: unresolved initial counters/position.' }
$introHeader = @(Read-ImportLines (Join-Path $destination 'cutscenes/new_game_intro.tsv'))[0]
$values = @(
    (([Convert]::ToInt32($initialization.Groups['hi'].Value, 16) -shl 8) -bor [Convert]::ToInt32($initialization.Groups['lo'].Value, 16)),
    60, 60, 128, [Convert]::ToInt32($initialization.Groups['x'].Value, 16), [Convert]::ToInt32($initialization.Groups['y'].Value, 16),
    '2a', '21', 2, 0x0c16, 4, (($spin | ForEach-Object { $_.PointerOffset.ToString('x2') }) -join ','),
    (($vanish | ForEach-Object { $_.Duration.ToString('x2') }) -join ','), (($vanish | ForEach-Object { $_.PointerOffset.ToString('x2') }) -join ','),
    '02,03,04,03,02,00,ff,00', 'ff,ff,ff,00,01,01,01,00', [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($texts[0x0c16])))
Write-GeneratedTable((Join-Path $seasonDestination 'cutscenes/new_game_intro.tsv'), @($introHeader, ($values -join "`t")))

# select the Seasons branch for common WRAM and file-management declarations.
$seasonHost = Start-AssemblySourceHost 'ROM_SEASONS;REGION_US;SEASONS_ENGINE;BUILD_VANILLA;ENABLE_US_BUGFIXES'
try {
    function Read-SeasonNodes([string]$path, [string]$command = 'NODES', [string]$label = '', [string]$name = '') {
        $fullPath = Join-Path $Disassembly $path
        $json = Invoke-AssemblySourceHost $seasonHost $command "$fullPath`0$label`0$name"
        return @(($json | ConvertFrom-Json) | Where-Object IsActive)
    }
    $registers = @(Read-SeasonNodes 'code/bank0.s' 'DATA_DIRECTIVES' 'gfxRegisterStates' '.db' | ForEach-Object { $_.Operands | ForEach-Object { (Convert-AssemblyInteger $_).ToString('x2') } })
    if ($registers.Count -ne 23 * 12) { throw 'Seasons gfxRegisterStates: expected $17 pairs of six hardware register bytes.' }
    $registerRows = [Collections.Generic.List[string]]::new(); $registerRows.Add("# index`tregisters`tsource")
    foreach ($index in 0..22) { $registerRows.Add("$($index.ToString('x2'))`t$($registers[($index * 12)..($index * 12 + 11)] -join ',')`tcode/bank0.s:gfxRegisterStates") }
    Write-GeneratedTable((Join-Path $seasonDestination 'opening/gfx_registers.tsv'), $registerRows)
    $seasonWram = $seasonsSymbols
    $initial = [Collections.Generic.List[string]]::new()
    $respawnStruct = [regex]::Match((Read-ImportText (Join-Path $Disassembly 'include/structs.s')), '(?ms)^\.STRUCT DeathRespawnStruct\s*(?<body>.*?)^\.ENDST')
    $respawnMembers = @([regex]::Matches($respawnStruct.Groups['body'].Value, '(?m)^\s*(\w+)\s+db\b') | ForEach-Object { $_.Groups[1].Value })
    $initial.Add("# variant`tindex`taddress`tvalue`tsource")
    foreach ($variant in @('common', 'standardGame')) {
        $label = if ($variant -eq 'common') { 'initialFileVariables' } else { 'initialFileVariables_standardGame' }
        $nodes = @(Read-SeasonNodes 'code/fileManagement.s' 'DATA_DIRECTIVES' $label '.db')
        if ($variant -eq 'standardGame') { $nodes += @(Read-SeasonNodes 'code/fileManagement.s' 'DATA_DIRECTIVES' 'initialFileVariables_heroGame' '.db') }
        $index = 0
        foreach ($node in $nodes) {
            if ($node.Operands.Count -eq 1 -and $node.Operands[0] -eq '$00') { continue }
            $name = $node.Operands[0].TrimStart('<')
            $offset = 0
            if ($name -match '^wDeathRespawnBuffer\.(?<member>\w+)$') {
                $offset = [Array]::IndexOf($respawnMembers, $Matches['member'])
                if ($offset -lt 0) { throw "Unknown Seasons respawn member $name." }
                $name = 'wDeathRespawnBuffer'
            }
            if ($name -match '^(?<base>\w+)\+(?<offset>\d+)$') { $name = $Matches['base']; $offset = [int]$Matches['offset'] }
            $key = $name
            if (-not $seasonWram.ContainsKey($key)) { throw "Seasons fileManagement.s:$label references unresolved WRAM $key." }
            $address = $seasonWram[$key] + $offset
            $value = switch ($node.Operands[1]) {
                '1<<TREASURE_PUNCH' { 4 }
                'SPECIALOBJECT_RICKY' { 0x0b }
                default { Convert-AssemblyInteger $_ }
            }
            $initial.Add("$variant`t$index`t$($address.ToString('x4'))`t$(([int]$value).ToString('x2'))`tcode/fileManagement.s:$label")
            $index++
        }
        if ($index -ne $(if ($variant -eq 'common') { 13 } else { 5 })) { throw "Seasons $label has an unexpected write count $index." }
    }
    Write-GeneratedTable((Join-Path $seasonDestination 'metadata/new_file_initialization.tsv'), $initial)
    [void](Invoke-AssemblySourceHost $seasonHost 'ASSERT' '')
}
finally {
    [void](Invoke-AssemblySourceHost $seasonHost 'QUIT' '')
    $seasonHost.WaitForExit()
    $seasonHost.Dispose()
}

# normalize the opening's real interaction scripts into the existing runner.
$symbols = @{}
foreach ($source in @('constants/common/objectSpeeds.s', 'constants/common/music.s', 'constants/common/globalFlags.s')) {
    foreach ($match in [regex]::Matches((Read-ImportText (Join-Path $Disassembly $source)), '(?m)^\s*(?<name>\w+)\s+(?:db|dsb\s+\d+)\s*;\s*(?:\$|0x)(?<value>[0-9a-f]+)')) {
        $symbols[$match.Groups['name'].Value] = [Convert]::ToInt32($match.Groups['value'].Value, 16)
    }
    foreach ($constant in Read-AssemblyConstants (Join-Path $Disassembly $source)) {
        if ($constant.OperandText -match '^\$[0-9a-f]+$') { $symbols[$constant.Name] = Convert-AssemblyInteger $constant.OperandText }
    }
}
$symbols['ANGLE_UP'] = 0; $symbols['ANGLE_RIGHT'] = 8; $symbols['ANGLE_DOWN'] = 16; $symbols['ANGLE_LEFT'] = 24
$symbols['$cfd0'] = 'cfd0'; $symbols['$cfd1'] = 'cfd1'; $symbols['$cfd3'] = 'cfd3'
$symbols['$d00f'] = 'LinkZ'; $symbols['wIsLinkedGame'] = 'IsLinkedGame'
$delayLengths = @(Read-AssemblyLiteralValues (Join-Path $Disassembly 'code/scripting.s') '@delayLengths')
if ($delayLengths.Count -ne 13) { throw 'scripting.s:scriptCmd_delay: expected thirteen native delay lengths.' }
$supported = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($opcode in @('initcollisions','asm15','checkabutton','showloadedtext','ormemory','xorcfc0bit','scriptjump','setdisabledobjectsto11','cplinkx',
        'setanimationfromobjectbyte','enableallobjects','setcollisionradii','makeabuttonsensitive','setanimation','orroomflag',
        'scriptend','checkmemoryeq','delay','setspeed','movedown','writeobjectbyte','callscript','setcounter1','setglobalflag',
        'setzspeed','playsound','wait','jumpifobjectbyteeq','retscript','setcoords','setmusic','setangle','applyspeed','showtext',
        'writememory','disableinput','enableinput','jumpifroomflagset','setangleandanimation','jumpifmemoryeq','jumpifglobalflagset','rungenericnpc')) { [void]$supported.Add($opcode) }
$programs = @(
    @('scripts.s','troupeScript1',0x4e), @('scripts.s','troupeScript2',0x4e), @('scripts.s','troupeScript3',0x4e),
    @('scripts.s','troupeScript4',0x4e), @('scripts.s','troupeScript_Impa',0x4e), @('scripts.s','troupeScript_Din',0x4e),
    @('scripts.s','troupeScript_startDanceScene',0x4e), @('scripts2.s','dinScript_discoverLinkCollapsed_body',0xa5),
    @('scripts2.s','tornadoScript_startDestruction',0x4e), @('scripts2.s','tornadoScript_endDestruction',0x4e),
    @('scripts.s','dinImprisonedScript_setDinCoords',0x4f), @('scripts2.s','dinImprisoned_OnoxExplainsMotive',0x4f),
    @('scripts2.s','dinImprisoned_OnoxSaysComeIfYouDare',0x4f), @('scripts.s','dinImprisonedScript_OnoxSendsTempleDown',0x4f), @('scripts.s','impaScript_afterOnoxTakesDin',0x9d))
$commandRows = [Collections.Generic.List[string]]::new()
$commandRows.Add("# script`tlabel`tindex`tsource-line`topcode`tactor`targ0`targ1`tpayload-base64")
foreach ($spec in $programs) {
    $path = Join-Path $Disassembly "scripts/seasons/$($spec[0])"
    $program = $spec[1]; $id = [int]$spec[2]
    $commands = @(Read-AssemblyCutsceneCommands $path $program $supported)
    if ($program -eq 'dinScript_discoverLinkCollapsed_body') {
        $commands += @(Read-AssemblyCutsceneCommands (Join-Path $Disassembly 'scripts/seasons/scripts.s') 'piratianScript_jump' $supported)
    }
    $expanded = [Collections.Generic.List[object]]::new()
    foreach ($command in $commands) {
        $entries = ,@($command.Opcode, $command.Operands, $command.Label)
        if ($command.Opcode -eq 'setangleandanimation') {
            $angle = if ($symbols.ContainsKey($command.Operands)) { $symbols[$command.Operands] } else { Convert-AssemblyInteger $command.Operands }
            $entries = @(@('setangle', $command.Operands, $command.Label), @('setanimation', ('$' + ([int]($angle / 8)).ToString('x2')), $command.Label))
        }
        elseif ($command.Opcode -eq 'rungenericnpc') {
            $entries = @(@('settextid',$command.Operands,$command.Label), @('entergenericnpc','',$command.Label))
        }
        foreach ($entry in $entries) {
            $expanded.Add([pscustomobject]@{ Path=$command.Path; Script=$program; Label=$entry[2]; Line=$command.Line;
                Index=$expanded.Count; Opcode=$entry[0]; Operands=$entry[1] })
        }
    }
    $targets = @{}; foreach ($command in $expanded) { if (-not $targets.ContainsKey($command.Label)) { $targets[$command.Label] = $command.Index } }
    $bindings = @{}
    foreach ($command in $expanded) {
        $parts = @($command.Operands -split ',\s*')
        $binding = $null
        switch ($command.Opcode) {
            'delay' { $binding = @{ Opcode='wait'; Arg0=[string]$delayLengths[(Convert-AssemblyInteger $parts[0])] } }
            'setcounter1' { $binding = @{ Opcode='wait'; Arg0=[string](Convert-AssemblyInteger $parts[0]) } }
            'setdisabledobjectsto11' { $binding = @{ Opcode='setdisabledobjects'; Arg0='11' } }
            'enableallobjects' { $binding = @{ Opcode='setdisabledobjects'; Arg0='00' } }
            { $_ -in @('asm15','ormemory','cplinkx','setanimationfromobjectbyte','setzspeed') } { $binding = @{ Opcode='native'; Payload=($command.Opcode + ' ' + $command.Operands) } }
            'callscript' { $command.Operands = $command.Operands.Replace('mainScripts.','') }
            { $_ -in @('playsound','setmusic','setglobalflag','orroomflag') } {
                $value = if ($symbols.ContainsKey($parts[0])) { [int]$symbols[$parts[0]] } else { Convert-AssemblyInteger $parts[0] }
                $binding = @{ Opcode=$command.Opcode; Arg0=$value.ToString('x2') }
            }
            'jumpifmemoryeq' {
                $binding = @{ Opcode='jumpifmemoryeq'; Arg0=(Convert-AssemblyInteger $parts[1]).ToString('x2'); Arg1=[string]$targets[$parts[2]]; Payload=[string]$symbols[$parts[0]] }
            }
            'jumpifglobalflagset' {
                $binding = @{ Opcode='jumpifmemoryeq'; Arg0='01'; Arg1=[string]$targets[$parts[1]]; Payload=('flag:' + ([int]$symbols[$parts[0]]).ToString('x2')) }
            }
            'jumpifobjectbyteeq' {
                $binding = @{ Opcode='jumpifmemoryeq'; Arg0=(Convert-AssemblyInteger $parts[1]).ToString('x2'); Arg1=[string]$targets[$parts[2]]; Payload=('object:' + $parts[0].TrimStart('$')) }
            }
            'xorcfc0bit' { $binding=@{Opcode='nativeyield';Payload=('XorSignal '+$command.Operands)} }
            'writeobjectbyte' {
                $address = switch ($parts[0]) { 'Interaction.var38' { 0x78 }; default { Convert-AssemblyInteger $_ } }
                $binding = @{ Opcode='writeobjectbyte'; Actor='Self'; Arg0=$address.ToString('x2'); Arg1=(Convert-AssemblyInteger $parts[1]).ToString('x2') }
            }
        }
        if ($null -ne $binding) { $bindings[$command.Index.ToString() + '|' + $command.Opcode + '|' + $command.Operands] = $binding }
    }
    $animations = @{}
    for ($index = 0; $index -lt $presentation.Tables[('interaction' + $id.ToString('x2') + 'Animations')].Count; $index++) {
        $animations[$index] = Resolve-InteractionPresentation $presentation $id $index
    }
    $rows = @(ConvertTo-CutsceneCommandRows @($expanded) 'Self' -symbols $symbols -texts $texts -animations $animations -bindings $bindings -yieldOnJump $true)
    foreach ($row in $rows | Select-Object -Skip 1) { $commandRows.Add($row) }
}
Write-GeneratedTable((Join-Path $seasonDestination 'opening/commands.tsv'), $commandRows)
