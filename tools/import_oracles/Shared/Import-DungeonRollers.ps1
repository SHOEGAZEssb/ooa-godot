foreach ($pack in @(
    @{Name='ages'; Bytes=$romBytes; Symbols=$agesSymbols; Root=$destination},
    @{Name='seasons'; Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Root=(Split-Path $previewDestination -Parent)}
)) {
    $connection=Start-AssemblySourceHost ("ROM_" + $pack.Name.ToUpperInvariant() + ";" + $pack.Name.ToUpperInvariant() + "_ENGINE;REGION_US;BUILD_VANILLA;ENABLE_US_BUGFIXES")
    try {
        $path=Join-Path $Disassembly "data/$($pack.Name)/interactionAnimations.s"
        $poses=Read-NativeObjectPointerLabels $pack $path 'interaction7aAnimations' $connection
        $oam=Read-NativeObjectPointerLabels $pack $path 'interaction7aOamDataPointers' $connection
        $records=Read-MenuRomBytes $pack 'interaction7aSubidData' 9
        $gfxPath=Join-Path $Disassembly "data/$($pack.Name)/objectGfxHeaders.s"
        $headers=@((Invoke-AssemblySourceHost $connection 'MACRO_INVOCATIONS' "$gfxPath`0objectGfxHeaderTable`0m_ObjectGfxHeader" | ConvertFrom-Json) | Where-Object IsActive)
        $sprite=$headers[$records[0]].Operands[0]
        if ($poses.Count -ne 6 -or ($records -join ',') -ne "$($records[0]),0,64,$($records[0]),0,66,$($records[0]),0,68") {
            throw "$($pack.Name): INTERAC_ROLLER `$7a requires three two-direction heights."
        }
        $animations=foreach ($pose in $poses) {
            (Read-NativeEnemyAnimation $pack $pose $oam $false $true).Encoded
        }
        $encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($animations -join "`n"))
        Copy-Item -LiteralPath (Find-ImportSpriteSource $sprite $pack.Name).FullName -Destination (Join-Path $pack.Root "gfx/$sprite.png") -Force
        $invert=[int](Get-ImportSpriteSourceGrayscaleInverted $sprite $pack.Name)
        Write-GeneratedTable((Join-Path $pack.Root 'objects/dungeon_roller_visual.tsv'), @(
            "# sprite`ttile-base`tpalette`tsource-grayscale-inverted`tanimations-base64`tsource",
            "$sprite`t0`t4`t$invert`t$encoded`tdata/$($pack.Name)/interactionAnimations.s:interaction7aAnimations"))
    }
    finally { [void](Invoke-AssemblySourceHost $connection 'QUIT' ''); $connection.WaitForExit(); $connection.Dispose() }
}
