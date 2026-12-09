# Operands from the shared enemy handlers in each compiled game.
foreach ($pack in @(
    @{Name='ages'; Bytes=$romBytes; Symbols=$agesSymbols; Root=$destination},
    @{Name='seasons'; Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Root=(Split-Path $previewDestination -Parent)}
)) {
    $init = Read-MenuRomBytes $pack 'enemyCode30@state_uninitialized' 24
    $wait = Read-MenuRomBytes $pack 'enemyCode30@state8' 21
    $jump = Read-MenuRomBytes $pack 'enemyCode30@stateA' 32
    if (($init[7,11,16,22] -join ',') -ne '54,54,230,62' -or
        $wait[19] -ne 0x36 -or $jump[6] -ne 0xe6 -or $jump[30] -ne 0x3e) {
        throw "$($pack.Name): ENEMY_TEKTITE wait and leap instructions changed."
    }
    $small = Read-MenuRomBytes $pack 'enemyCode30@smallLeap' 3
    $big = Read-MenuRomBytes $pack 'enemyCode30@bigLeap' 3
    $values = @($init[8],$init[12],$init[17],$wait[20],$init[23],$jump[7],$jump[31],
        [BitConverter]::ToInt16($small,0),$small[2],[BitConverter]::ToInt16($big,0),$big[2])
    Write-GeneratedTable((Join-Path $pack.Root 'metadata/tektite.tsv'), @(
        "# even-wait`todd-wait`twait-mask`tcrouch`tspeed`tbig-leap-mask`tjump-sound`tsmall-speed-z`tsmall-gravity`tbig-speed-z`tbig-gravity`tsource",
        (($values + 'object_code/common/enemies/tektite.s:enemyCode30') -join "`t")))

    $angle = Read-MenuRomBytes $pack 'waterTektike_decideNewAngle' 22
    $swim = Read-MenuRomBytes $pack 'waterTektike_state8' 11
    $walls = Read-MenuRomBytes $pack 'waterTektite_getAdjacentWallsBitsetGivenAngle' 41
    $hit = Read-MenuRomBytes $pack 'enemyCode3a' 16
    if (($angle[7,18,20] -join ',') -ne '54,230,198' -or $swim[9] -ne 0x36 -or
        $walls[37] -ne 0xd6 -or $walls[39] -ne 0xfe -or $hit[14] -ne 0x3e) {
        throw "$($pack.Name): ENEMY_WATER_TEKTITE swim, recoil or tile-range instructions changed."
    }
    $values = @($angle[8],$swim[10],$angle[19],$angle[21],$walls[38],$walls[40],$hit[15])
    Write-GeneratedTable((Join-Path $pack.Root 'metadata/water_tektite.tsv'), @(
        "# swim`trest`tangle-mask`tangle-offset`tfirst-water-tile`twater-tile-count`trecoil-speed`tsource",
        (($values + 'object_code/common/enemies/waterTektite.s:enemyCode3a') -join "`t")))
    Write-GeneratedBytes((Join-Path $pack.Root 'metadata/water_tektite_speeds.bin'),
        (Read-MenuRomBytes $pack 'waterTektike_setSpeedFromCounter1@speedVals' 16))

    $init = Read-MenuRomBytes $pack 'enemyCode25@state_uninitialized' 5
    $closed = Read-MenuRomBytes $pack 'enemyCode25@state8' 6
    $open = Read-MenuRomBytes $pack 'enemyCode25@state9' 21
    $repeat = Read-MenuRomBytes $pack 'enemyCode25@counter1Vals' 1
    if ($init[3] -ne 0x36 -or $closed[4] -ne 0x36 -or $open[6] -ne 0xfe -or
        $open[16] -ne 0xe6 -or $open[20] -ne 0x31) {
        throw "$($pack.Name): ENEMY_GOPONGA_FLOWER timer or projectile instructions changed."
    }
    $values = @($init[4],$closed[5],$open[7],$repeat[0],$open[17])
    Write-GeneratedTable((Join-Path $pack.Root 'metadata/goponga_flower.tsv'), @(
        "# first-wait`topen`tfire-counter`trepeat-wait`tfire-mask`tsource",
        (($values + 'object_code/common/enemies/gopongaFlower.s:enemyCode25') -join "`t")))
}
