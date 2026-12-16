$commonDestination = Join-Path (Split-Path $destination -Parent) 'common'
# these tables come from common assembly. Verify the compiled bytes in both
# supported games before publishing one shared runtime copy.
foreach ($table in @(
    @('objectSpeedTable', 1920, 'metadata/object_speed_vectors.tsv'),
    @('pushDirectionData', 64, 'metadata/object_relative_angles.tsv'),
    @('gbaModePaletteData', 128, 'metadata/gba_palette_components.bin'),
    @('initWaveScrollValues_body@sineWave', 32, 'metadata/screen_wave_sine.tsv'),
    @('calculateAdjacentWallsBitset@overworldOffsets', 32, 'metadata/switch_hook_wall_probes.tsv'),
    @('ecom_sideviewAdjacentWallOffsetTable', 64, 'metadata/enemy_adjacent_wall_offsets.tsv'),
    @('ecom_topDownAdjacentWallOffsetTable', 64, 'metadata/enemy_topdown_adjacent_wall_offsets.tsv'),
    @('ecom_bounceOffScreenBoundary@angleTable', 48, 'metadata/enemy_bounce_angles.tsv')
)) {
    $symbol = $table[0]; $count = $table[1]
    if (-not $agesSymbols.ContainsKey($symbol) -or -not $seasonsSymbols.ContainsKey($symbol)) { throw "Shared engine table $symbol has no game symbols." }
    $agesStart = $agesSymbols[$symbol]; $seasonsStart = $seasonsSymbols[$symbol]
    for ($index = 0; $index -lt $count; $index++) {
        if ($romBytes[$agesStart + $index] -ne $seasonsRomBytes[$seasonsStart + $index]) { throw "Shared engine table $symbol differs between games at byte $index." }
    }
    Write-GeneratedBytes((Join-Path $commonDestination $table[2]), [IO.File]::ReadAllBytes((Join-Path $destination $table[2])))
}
# the common species handlers have identical movement operands. Collision tables
# remain game-specific. Validate Peahat's contiguous frequency/speed/timer tables.
foreach ($label in 'peahat_updatePosition@animFrequencies','peahat_updatePosition@speedVals','peahat_counter1Vals') {
    if (!$agesSymbols.ContainsKey($label) -or !$seasonsSymbols.ContainsKey($label)) { throw "$label missing." }
    $size = if ($label.EndsWith('@speedVals')) {9} else {8}
    for ($i=0; $i -lt $size; $i++) {
        if ($romBytes[$agesSymbols[$label]+$i] -ne $seasonsRomBytes[$seasonsSymbols[$label]+$i]) { throw "$label differs at $i." }
    }
}
$motion = @($enemyBehaviorRows |
    Where-Object { $_ -match '^#|^(arm-mimic|peahat|moldorm|whisp|spiny-beetle)\t(state-profile|speeds|animation-frequencies)\t' })
if ($motion.Count -ne 56) { throw 'Common movement profiles require 55 values.' }
Write-GeneratedTable((Join-Path $commonDestination 'metadata/enemy_motion.tsv'), $motion)
# preserve shared movement operands and decode Seasons collision modes, masks and PART data.
$effects = @{
    'sword-enemy/collision-11'=0x11; 'sword-enemy/collision-55'=0x52
    'sword-enemy/collision-20'=0x1f; 'sword-enemy/collision-56'=0x53; 'enemy-sword/collision-effects'=0x67
    'lynel/effects'=0x12; 'lynel-beam/effects'=0x66
    'wizzrobe/collision-effects'=0x2f; 'wizzrobe-projectile/collision-effects'=0x06
}
$enemyIds = @{'sword-enemy'=0x48; 'lynel'=0x0d; 'wizzrobe'=0x40}
# sword Darknuts and sword Masked Moblins share one active collision mask.
$masks = $seasonsSymbols['enemyActiveCollisions']
if ([BitConverter]::ToUInt32($seasonsRomBytes, $masks + 4 * $enemyIds['sword-enemy']) -ne
    [BitConverter]::ToUInt32($seasonsRomBytes, $masks + 4 * 0x4a)) {
    throw 'Seasons enemyActiveCollisions: ENEMY $48 and $4a masks differ.'
}
$partIds = @{'lynel-beam'=0x1b; 'wizzrobe-projectile'=0x1f}
$weaponRows = [Collections.Generic.List[string]]::new()
$weaponRows.Add($enemyBehaviorRows[0])
foreach ($row in $enemyBehaviorRows) {
    if ($row -notmatch '^(sword-enemy|enemy-sword|lynel|lynel-beam|wizzrobe|wizzrobe-projectile)\t') {continue}
    $fields = $row.Split([char]9)
    $owner, $name, $index = $fields[0], $fields[1], [int]$fields[2]
    $key = "$owner/$name"
    if ($effects.ContainsKey($key)) {
        $mode = $effects[$key]
        $fields[3] = $seasonsRomBytes[$seasonsSymbols['objectCollisionTable']+32*$mode+$index]
        if ($name.StartsWith('collision-') -and $owner -eq 'sword-enemy') { $fields[1]='collision-{0:x2}' -f $mode }
        $fields[5] = 'data/seasons/objectCollisionTable.s:mode${0:x2}+{1:x2}' -f $mode,$index
    } elseif ($name -eq 'active-collisions') {
        if ($enemyIds.ContainsKey($owner)) { $label='enemyActiveCollisions'; $id=$enemyIds[$owner] }
        else { $label='partActiveCollisions'; $id=$partIds[$owner] }
        $mask = $seasonsRomBytes[$seasonsSymbols[$label]+4*$id+($index -shr 3)]
        $fields[3] = ($mask -shr ($index -band 7)) -band 1
        $fields[5] = 'data/seasons/{0}.s:${1:x2}+{2:x2}' -f $label,$id,$index
    } elseif ($name -eq 'part-data') {
        $fields[3] = $seasonsRomBytes[$seasonsSymbols['partData']+8*$partIds[$owner]+$index]
        $fields[5] = 'data/seasons/partData.s:PART${0:x2}+{1:x2}' -f $partIds[$owner],$index
    } elseif ($fields[5] -notmatch '^(object_code/common/|code/collisionEffects.s:)') {
        throw "Unresolved Seasons enemy behavior $key."
    }
    $weaponRows.Add(($fields -join "`t"))
}
Write-GeneratedTable((Join-Path (Split-Path $previewDestination -Parent) 'metadata/enemy_weapon_tables.tsv'),$weaponRows)

# this is the port's normalized command contract, independent of game opcodes.
Write-GeneratedBytes((Join-Path $commonDestination 'cutscenes/script_command_vocabulary.tsv'), [IO.File]::ReadAllBytes((Join-Path $destination 'cutscenes/script_command_vocabulary.tsv')))
