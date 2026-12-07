# PART $11:$01 is spawned by the Ages volcano and by Facade in Seasons.
foreach ($pack in @(
    @{Name='ages'; Defines='ROM_AGES;AGES_ENGINE'; Bytes=$romBytes; Symbols=$agesSymbols; Root=$destination},
    @{Name='seasons'; Defines='ROM_SEASONS;SEASONS_ENGINE'; Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Root=(Split-Path $previewDestination -Parent)}
)) {
    $connection=Start-AssemblySourceHost "$($pack.Defines);REGION_US;BUILD_VANILLA;ENABLE_US_BUGFIXES"
    try {
        $parts=Read-MenuRomBytes $pack 'partData' (0x12*8)
        $part=$parts[(0x11*8)..(0x12*8-1)]
        if (($part -join ',') -ne '0,4,34,254,1,2,10,0') {throw "$($pack.Name): PART $11 launch attributes changed."}
        $path=Join-Path $Disassembly "data/$($pack.Name)/partAnimations.s"
        $poses=Read-NativeObjectPointerLabels $pack $path 'part11Animations' $connection
        $oam=Read-NativeObjectPointerLabels $pack $path 'part11OamDataPointers' $connection
        if ($poses.Count -ne 4) {throw "$($pack.Name): PART $11 requires four native poses."}
        $animations=@(for ($i=0; $i -lt $poses.Count; $i++) {
            (Read-NativeEnemyAnimation $pack $poses[$i] $oam $false ($i -eq 3)).Encoded
        })
        $encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($animations -join "`n"))
        Write-GeneratedTable((Join-Path $pack.Root 'effects/volcano_rock.tsv'), @(
            "# sprite`ttile-base`tpalette`tradius`tdamage-quarters`tanimations-base64`tsource",
            "spr_common_sprites`t$($part[5])`t$($part[6] -band 7)`t$(($part[2] -band 15)*2)`t$(256-$part[3])`t$encoded`tvolcanoRock.s:volcanoRock_subid1"
        ))
        $radii=Read-MenuRomBytes $pack 'volcanoRock_setCollisionSize@data' 10
        $rows=@("# parameter`ty`tx")
        for ($i=0; $i -lt $radii.Count; $i+=2) { $rows+="$i`t$($radii[$i])`t$($radii[$i+1])" }
        Write-GeneratedTable((Join-Path $pack.Root 'effects/volcano_radii.tsv'), $rows)
    }
    finally { [void](Invoke-AssemblySourceHost $connection 'QUIT' ''); $connection.WaitForExit(); $connection.Dispose() }
}
