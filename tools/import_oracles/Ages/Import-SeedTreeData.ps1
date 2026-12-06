# ENEMY_SEEDS_ON_TREE ($5a) locates the room's mystical-tree top-left
# metatile, creates three PART_SEED_ON_TREE ($10) children, and consumes one
# of sixteen session-local refill bits when any child is collected. Export
# every Ages placement and the common refill/part tables so the runtime does
# not special-case room 0:78.
$seedTreeEnemySource = Read-ImportText (
    Join-Path $Disassembly 'object_code\common\enemies\seedsOnTree.s')
$seedTreePartSource = Read-ImportText (
    Join-Path $Disassembly 'object_code\common\parts\seedOnTree.s')
$seedTreeRefillSource = Read-ImportText (
    Join-Path $Disassembly 'data\ages\seedTreeRefillData.s')
$seedTreeBank1Source = Read-ImportText (
    Join-Path $Disassembly 'code\bank1.s')
$seedTreeTileSource = Read-ImportText (
    Join-Path $Disassembly 'constants\common\tileIndices.s')
$seedTreeSpeedSource = Read-ImportText (
    Join-Path $Disassembly 'constants\common\objectSpeeds.s')
$seedTreeMusicSource = Read-ImportText (
    Join-Path $Disassembly 'constants\common\music.s')

if ($seedTreeEnemySource -notmatch
        '(?ms)^enemyCode5a:.*?TILEINDEX_MYSTICAL_TREE_TL.*?wSeedTreeRefilledBitset.*?PART_SEED_ON_TREE.*?@positionOffsets:\s+\.db \$f8 \$00\s+\.db \$00 \$f8\s+\.db \$00 \$08.*?unsetFlag' -or
    $seedTreePartSource -notmatch
        '(?ms)^partCode10:.*?@oamData:\s+\.db \$12 \$02\s+\.db \$14 \$03\s+\.db \$16 \$01\s+\.db \$18 \$01\s+\.db \$1a \$00.*?objectUpdateSpeedZAndBounce.*?TREASURE_EMBER_SEEDS.*?@textIndices:\s+\.db <TX_0029\s+\.db <TX_0029\s+\.db <TX_002b\s+\.db <TX_002c\s+\.db <TX_002a.*?TREASURE_SEED_SATCHEL.*?TX_0035.*?-\$140.*?SPEED_100' -or
    $seedTreeBank1Source -notmatch
        '(?ms)^updateSeedTreeRefillData:.*?TILESETFLAG_OUTDOORS.*?seedTreeRefillLocations.*?NUM_SEED_TREES.*?^@treeScreen:.*?ld c,\$08.*?setFlag.*?clearMemory.*?^initializeSeedTreeRefillData:.*?ld \(hl\),\$f0.*?ld \(hl\),\$ff' -or
    $seedTreeTileSource -notmatch
        '(?m)^\.define TILEINDEX_MYSTICAL_TREE_TL\s+\$6e' -or
    $seedTreeSpeedSource -notmatch
        '(?m)^\s*SPEED_100\s+dsb\s+5\s*;\s*0x28' -or
    $seedTreeMusicSource -notmatch
        '(?m)^\s*SND_GETSEED\s+db\s+;\s*\$5e') {
    throw 'Seed-tree controller, collectible part, refill, tile, speed, or sound behavior changed.'
}

$seedTreeRefillMatches = @([regex]::Matches(
    $seedTreeRefillSource,
    '(?m)^\s*m_TreeRefillData \$(?<location>[0-9a-f]{3}), \(<wxSeedTreeRefillData\+\$(?<offset>[0-9a-f]{2})\)'))
if ($seedTreeRefillMatches.Count -ne 16) {
    throw "Expected sixteen Ages seed-tree refill locations, parsed $($seedTreeRefillMatches.Count)."
}
$seedTreeRefillRows = [Collections.Generic.List[string]]::new()
$seedTreeRefillRows.Add("# index`tgroup`troom`tbit-index")
for ($index = 0; $index -lt $seedTreeRefillMatches.Count; $index++) {
    $match = $seedTreeRefillMatches[$index]
    $location = [Convert]::ToInt32($match.Groups['location'].Value, 16)
    $offset = [Convert]::ToInt32($match.Groups['offset'].Value, 16)
    if ($offset -ne $index * 8) {
        throw "Seed-tree refill index $index uses unexpected buffer offset `$$($offset.ToString('x2'))."
    }
    $seedTreeRefillRows.Add(
        "$index`t$(($location -shr 8) -band 1)`t$(($location -band 0xff).ToString('x2'))`t$index")
}

$seedTreeConstantsRows = @(
    "# key`tvalue",
    "tree-top-left-tile`t110",
    "seed-count`t3",
    "collision-radius-y`t3",
    "collision-radius-x`t3",
    "link-radius`t6",
    "initial-speed-z`t-320",
    "speed-raw`t40",
    "gravity`t32",
    "collision-delay`t2",
    "treasure-parameter`t6",
    "collection-sound`t94",
    "no-satchel-text-id`t53",
    "initial-refill-byte-0`t240",
    "initial-refill-byte-1`t255")
Write-GeneratedTable((Join-Path $destination 'metadata/seed_tree_refills.tsv'), $seedTreeRefillRows)
Write-GeneratedTable((Join-Path (Split-Path $destination -Parent) 'common/metadata/seed_tree_constants.tsv'), $seedTreeConstantsRows)
