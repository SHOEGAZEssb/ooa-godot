$pack=@{Name='seasons';Bytes=$seasonsRomBytes;Symbols=$seasonsSymbols;Root=(Split-Path $previewDestination -Parent)}
$connection=Start-AssemblySourceHost 'ROM_SEASONS;SEASONS_ENGINE;REGION_US;BUILD_VANILLA;ENABLE_US_BUGFIXES'
try {
    $attacks=Read-MenuRomBytes $pack 'facade_attack_table' 4
    if (($attacks | Sort-Object -Unique) -join ',' -ne '0,1,2') {throw 'facade_attack_table: unknown attack dispatch.'}
    $path=Join-Path $Disassembly 'data/seasons/partAnimations.s'
    $poses=Read-NativeObjectPointerLabels $pack $path 'part2eAnimations' $connection
    $oam=Read-NativeObjectPointerLabels $pack $path 'part2eOamDataPointers' $connection
    $props=Read-MenuRomBytes $pack 'partData' (0x2f*8)
    $part=$props[(0x2e*8)..(0x2f*8-1)]
    $gfxPath=Join-Path $Disassembly 'data/seasons/objectGfxHeaders.s'
    $headers=@((Invoke-AssemblySourceHost $connection 'MACRO_INVOCATIONS' "$gfxPath`0objectGfxHeaderTable`0m_ObjectGfxHeader" | ConvertFrom-Json) | Where-Object IsActive)
    $sprite=$headers[$part[0]].Operands[0]
    if ($poses.Count -ne 1 -or $sprite -ne 'spr_projectiles_3') {throw 'PART_FACADE_HOLE_MAKER $2e: invalid animation or graphics source.'}
    $pose=(Read-NativeEnemyAnimation $pack $poses[0] $oam $false $true).Encoded
    $rows=@("# attacks`tsprite`ttile-base`tpalette`thole-animation`tsource",
        "$($attacks -join ',')`t$sprite`t$($part[5])`t$($part[6] -band 7)`t$pose`tfacade.s:facade_attack_table;facadeHoleMaker.s:partCode2e")
    Write-GeneratedTable((Join-Path $pack.Root 'metadata/facade.tsv'),$rows)
}
finally { [void](Invoke-AssemblySourceHost $connection 'QUIT' ''); $connection.WaitForExit(); $connection.Dispose() }
