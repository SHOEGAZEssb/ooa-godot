$pack=@{Name='seasons';Bytes=$seasonsRomBytes;Symbols=$seasonsSymbols;Root=(Split-Path $previewDestination -Parent)}
$rows=@("# profile`tindex`tvalue")
foreach ($spec in @(
    @('turns','mothula_updateCounter1ForCirclingRoom@counterVals',16),
    @('durations','mothula_initializeStateB@var34Vals',4),
    @('heights','mothula_updateZPosAndOamFlagsForStateE@zPositions',8),
    @('flags','mothula_updateZPosAndOamFlagsForStateE@oamFlags',4),
    @('children','enemyCode47@seasonsTable_0d_7017',10),
    @('flames','table_71fc',8), @('palette','paletteData48a0',8),
    @('hops','enemyCode72@table_4c09',8), @('edges','table_4d0c',4)
)) {
    $values=Read-MenuRomBytes $pack $spec[1] $spec[2]
    for ($i=0; $i -lt $values.Count; $i++) { $rows+="$($spec[0])`t$i`t$($values[$i])" }
}
Write-GeneratedTable((Join-Path $pack.Root 'metadata/poison_moth.tsv'),$rows)
$connection=Start-AssemblySourceHost 'ROM_SEASONS;SEASONS_ENGINE;REGION_US;BUILD_VANILLA;ENABLE_US_BUGFIXES'
try {
    $path=Join-Path $Disassembly 'data/seasons/partAnimations.s'
    $poses=Read-NativeObjectPointerLabels $pack $path 'part42Animations' $connection
    $oam=Read-NativeObjectPointerLabels $pack $path 'part42OamDataPointers' $connection
    $data=Read-MenuRomBytes $pack 'partData' (0x43*8)
    $part=$data[(0x42*8)..(0x43*8-1)]
    if ($part[0] -ne 0x73 -or $poses.Count -ne 2) {throw 'PART_MOTHULA_PROJECTILE_2 $42 changed graphics or animation table.'}
    $rows=@("# animation-index`tsprite`ttile-base`tpalette`tradius-y`tradius-x`tdamage-quarters`tanimation`tsource")
    for ($i=0; $i -lt 2; $i++) {
        $pose=(Read-NativeEnemyAnimation $pack $poses[$i] $oam $false ($i -eq 0)).Encoded
        $rows+="$i`tspr_projectiles_1`t$($part[5])`t$($part[6] -band 7)`t$($part[2] -shr 4)`t$($part[2] -band 15)`t$((256-$part[3])/2)`t$pose`tmothulaProjectile2.s:partCode42"
    }
    Write-GeneratedTable((Join-Path $pack.Root 'effects/mothula_flame.tsv'),$rows)
}
finally { [void](Invoke-AssemblySourceHost $connection 'QUIT' ''); $connection.WaitForExit(); $connection.Dispose() }
