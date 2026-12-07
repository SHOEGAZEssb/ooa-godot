$pack=@{Name='seasons';Bytes=$seasonsRomBytes;Symbols=$seasonsSymbols;Root=(Split-Path $previewDestination -Parent)}
$profiles=[ordered]@{}
foreach ($spec in @(
    @('walk-waits','dodongo_state9@counter1Vals',8), @('radii','dodongo_state9@collisionRadii',4),
    @('walk-probes','dodongo_checkTileInFront@positionOffsets',8), @('mouth','dodongo_checkEatBomb@positionOffsets',8),
    @('attacks','dodongo_initiateNextAttack@attackPattern',2), @('slimming','dodongo_updateAnimationWhileSlimmingDown@counter2Vals',7),
    @('projectile-offsets','table_70f3',4)
)) { $profiles[$spec[0]]=Read-MenuRomBytes $pack $spec[1] $spec[2] }
$paletteSource=Read-ImportText (Join-Path $Disassembly 'data/seasons/paletteHeaders.s')
if ($paletteSource -notmatch 'm_PaletteHeaderStart \$81, PALH_SEASONS_81\s+m_PaletteHeaderSpr 6, 1, paletteData4898') {throw 'Dodongo palette header $81 changed.'}
$colors=Read-MenuRomBytes $pack 'paletteData4898' 8
$profiles['palette']=@(0..3|ForEach-Object{[int]$colors[2*$_] -bor ([int]$colors[2*$_+1] -shl 8)})
$reward=Read-MenuRomBytes $pack 'snakesRemainsScript_bossDeath' 11
if ($reward[8] -ne 0x88) {throw 'snakesRemainsScript_bossDeath: expected setcoords after stopifitemflagset.'}
$profiles['heart-position']=$reward[9..10]
$rows=@("# profile`tindex`tvalue")
foreach ($key in $profiles.Keys) {
    for ($i=0; $i -lt $profiles[$key].Count; $i++) { $rows+="$key`t$i`t$($profiles[$key][$i])" }
}
Write-GeneratedTable((Join-Path $pack.Root 'metadata/dodongo.tsv'),$rows)
$connection=Start-AssemblySourceHost 'ROM_SEASONS;SEASONS_ENGINE;REGION_US;BUILD_VANILLA;ENABLE_US_BUGFIXES'
try {
    $path=Join-Path $Disassembly 'data/seasons/partAnimations.s'
    $poses=Read-NativeObjectPointerLabels $pack $path 'part41Animations' $connection
    $oam=Read-NativeObjectPointerLabels $pack $path 'part41OamDataPointers' $connection
    $data=Read-MenuRomBytes $pack 'partData' (0x42*8)
    $part=$data[(0x41*8)..(0x42*8-1)]
    if ($part[0] -ne 0x8f -or $poses.Count -lt 4) {throw 'PART_DODONGO_FIREBALL $41 changed graphics header or cardinal pose table.'}
    $rows=@("# animation-index`tsprite`ttile-base`tpalette`tradius-y`tradius-x`tdamage-quarters`tanimation`tsource")
    for ($i=0; $i -lt 4; $i++) {
        $pose=(Read-NativeEnemyAnimation $pack $poses[$i] $oam $false).Encoded
        $rows+="$i`tspr_projectiles_3`t$($part[5])`t$($part[6] -band 7)`t$($part[2] -shr 4)`t$($part[2] -band 15)`t$((256-$part[3])/2)`t$pose`tdodongoFireball.s:partCode41"
    }
    Write-GeneratedTable((Join-Path $pack.Root 'effects/dodongo_fireball.tsv'),$rows)
}
finally { [void](Invoke-AssemblySourceHost $connection 'QUIT' ''); $connection.WaitForExit(); $connection.Dispose() }
