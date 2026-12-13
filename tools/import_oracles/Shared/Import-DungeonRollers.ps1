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
        if ($pack.Name -eq 'seasons') {
            foreach ($spec in @(@('a1','side_platform',4),@('7c','trampoline',1))) {
                $id,$key,$count=$spec
                $poses=Read-NativeObjectPointerLabels $pack $path "interaction${id}Animations" $connection
                $oam=Read-NativeObjectPointerLabels $pack $path "interaction${id}OamDataPointers" $connection
                $gfx=Read-MenuRomBytes $pack "interaction${id}SubidData" 3
                if ($poses.Count -ne $count) { throw "INTERAC `${id}: animation table changed." }
                $sprite=$headers[$gfx[0]].Operands[0]
                $stop=if($id -eq 'a1'){0}else{255}
                $animations=foreach ($pose in $poses) {
                    (Read-NativeEnemyAnimation $pack $pose $oam $false $false $stop).Encoded
                }
                $encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($animations -join "`n"))
                Copy-Item -LiteralPath (Find-ImportSpriteSource $sprite $pack.Name).FullName -Destination (Join-Path $pack.Root "gfx/$sprite.png") -Force
                $invert=[int](Get-ImportSpriteSourceGrayscaleInverted $sprite $pack.Name)
                Write-GeneratedTable((Join-Path $pack.Root "objects/dungeon_${key}_visual.tsv"), @(
                    "# sprite`ttile-base`tpalette`tsource-grayscale-inverted`tanimations-base64`tsource",
                    "$sprite`t$($gfx[1])`t$($gfx[2] -shr 4)`t$invert`t$encoded`tdata/seasons/interactionAnimations.s:interaction${id}Animations"))
            }
            $rows=@("# subid`tspeed`tdirection`tradius-y`tradius-x`tcommands")
            $directory=Read-MenuRomBytes $pack 'movingSidescrollPlatformScriptTable' 42
            $radii=Read-MenuRomBytes $pack 'interactionCodea1@collisionRadii' 10
            foreach ($index in @((3..7)+0x13+0x14)) {
                $label='movingSidescrollPlatformScriptTable@subid'+$index.ToString('x2')
                $addr=0x4000 -bor ($pack.Symbols[$label] -band 0x3fff)
                $code=Read-MenuRomBytes $pack $label 9
                if ([BitConverter]::ToUInt16($directory,2*$index) -ne $addr -or $code[1] -ne 0 -or
                    $code[6] -ne 0 -or [BitConverter]::ToUInt16($code,7) -ne $addr+2) { throw "${label}: unexpected platform program." }
                $commands=foreach ($at in 2,4) {
                    if ($code[$at] -notin 1,2,3,4) { throw "${label}: unsupported direction." }
                    '{0}:{1:x2}' -f @('up','right','down','left')[$code[$at]-1],$code[$at+1]
                }
                $rows+="$($index.ToString('x2'))`t$($code[0])`t$($code[1])`t$($radii[0])`t$($radii[1])`t$($commands -join ',')"
            }
            Write-GeneratedTable((Join-Path $pack.Root 'objects/moving_side_scroll_platforms.tsv'),$rows)
            $rows=@("# room`tceiling-masks`tsource")
            foreach($room in '3e','3f','43') {
                $label="trampoline_group4Room$room"
                $bytes=Read-MenuRomBytes $pack $label 22
                $mask=foreach ($y in 0..10) { [BitConverter]::ToUInt16($bytes,2*$y) }
                $rows+="$room`t$($mask -join ',')`t$label"
            }
            Write-GeneratedTable((Join-Path $pack.Root 'objects/trampoline_ceilings.tsv'),$rows)
        }
    }
    finally { [void](Invoke-AssemblySourceHost $connection 'QUIT' ''); $connection.WaitForExit(); $connection.Dispose() }
}
