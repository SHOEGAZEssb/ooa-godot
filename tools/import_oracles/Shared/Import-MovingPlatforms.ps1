# INTERAC $79 selects a two-byte command stream via dungeon, then subid >> 3.
foreach ($pack in @(
    @{Name='ages'; Bytes=$romBytes; Symbols=$agesSymbols; Root=$destination; Dungeons=@(0,1,2,3,4)},
    @{Name='seasons'; Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Root=(Split-Path $previewDestination -Parent); Dungeons=@(2,3)}
)) {
    $scriptRows = @("# dungeon`tscript`tcommands`tsource")
    $directory = Read-MenuRomBytes $pack 'movingPlatform_scriptTable' 18
    foreach ($dungeon in $pack.Dungeons) {
        $table = 'movingPlatform_scriptTable@dungeon' + $dungeon.ToString('x2')
        $address = $pack.Symbols[$table]
        if ([BitConverter]::ToUInt16($directory, 2 * $dungeon) -ne (0x4000 + ($address -band 0x3fff))) {
            throw "$($pack.Name): dungeon $dungeon platform script table pointer changed."
        }
        # consecutive dungeon labels can share the same pointer table.
        $aliases = @($pack.Symbols.Keys | Where-Object { $_ -match '^movingPlatform_scriptTable@dungeon[0-9a-f]{2}$' -and $pack.Symbols[$_] -eq $address })
        $labels = @(foreach ($alias in $aliases) { $pack.Symbols.Keys | Where-Object { $_ -match ("^" + $alias + '@platform[0-9]+$') } })
        $labels = @($labels | Sort-Object { $pack.Symbols[$_] })
        $expected = if ($pack.Name -eq 'seasons' -and $dungeon -eq 3) {3} elseif ($pack.Name -eq 'seasons') {7} elseif ($dungeon -lt 2) {2} else {6}
        if ($labels.Count -ne $expected) { throw "${table}: expected $expected platform programs." }
        $pointers = Read-MenuRomBytes $pack $table ($expected * 2)
        for ($index = 0; $index -lt $labels.Count; $index++) {
            $label = $labels[$index]
            if ([BitConverter]::ToUInt16($pointers, 2 * $index) -ne (0x4000 + ($pack.Symbols[$label] -band 0x3fff))) {
                throw "${label}: native platform pointer order changed."
            }
            $commands = @()
            for ($offset = 0; $offset -lt 128; $offset += 2) {
                $bytes = Read-MenuRomBytes $pack $label ($offset + 2)
                $op = [int]$bytes[$offset]; $arg = [int]$bytes[$offset + 1]
                if ($op -notin @(0,3,4,8,9,10,11)) { throw "${label}+${offset}: unsupported platform command $op." }
                if ($op -eq 4) {
                    $target = $offset + 1 + $arg - 256
                    if ($target -lt 0 -or $target -ge $offset -or ($target -band 1)) { throw "${label}: invalid native loop." }
                    $arg = [int]($target / 2)
                }
                $commands += ('{0:x2}:{1:x2}' -f $op,$arg)
                if ($op -eq 4) { break }
            }
            if ($op -ne 4) { throw "${label}: unterminated platform script." }
            $scriptRows += ("{0:x2}`t{1:x2}`t{2}`tdata/{3}/movingPlatformScriptTable.s:{4}" -f $dungeon,$index,($commands -join ','),$pack.Name,$label)
        }
    }
    Write-GeneratedTable((Join-Path $pack.Root 'objects/moving_platform_scripts.tsv'), $scriptRows)

    $connection = Start-AssemblySourceHost ("ROM_" + $pack.Name.ToUpperInvariant() + ";" + $pack.Name.ToUpperInvariant() + "_ENGINE;REGION_US;BUILD_VANILLA;ENABLE_US_BUGFIXES")
    try {
        $gfxPath = Join-Path $Disassembly "data/$($pack.Name)/objectGfxHeaders.s"
        $headers = @((Invoke-AssemblySourceHost $connection 'MACRO_INVOCATIONS' "$gfxPath`0objectGfxHeaderTable`0m_ObjectGfxHeader" | ConvertFrom-Json) | Where-Object IsActive)
        $path = Join-Path $Disassembly "data/$($pack.Name)/interactionAnimations.s"
        $poses = Read-NativeObjectPointerLabels $pack $path 'interaction79Animations' $connection
        $oam = Read-NativeObjectPointerLabels $pack $path 'interaction79OamDataPointers' $connection
        $records = Read-MenuRomBytes $pack 'interaction79SubidData' 18
        $radii = Read-MenuRomBytes $pack 'interactionCode79@collisionRadii' 12
        $init = Read-MenuRomBytes $pack 'interactionCode79@state0' 27
        if (($init[22..26] -join ',') -ne '30,80,62,20,18') { throw "$($pack.Name): platform initial speed changed." }
        $rows = @("# size`tradius-x`tradius-y`tspeed`tsprite`ttile-base`tpalette`tsource-grayscale-inverted`tanimations-base64")
        for ($size = 0; $size -le 5; $size++) {
            $at = 3 * $size
            $sprite = $headers[$records[$at]].Operands[0]
            $flags = $records[$at + 2]
            $pose = Read-NativeEnemyAnimation $pack $poses[$flags -band 15] $oam $false
            $encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($pose.Encoded))
            Copy-Item -LiteralPath (Find-ImportSpriteSource $sprite $pack.Name).FullName -Destination (Join-Path $pack.Root "gfx/$sprite.png") -Force
            $rows += "$size`t$($radii[2*$size + 1])`t$($radii[2*$size])`t$($init[25])`t$sprite`t$($records[$at + 1] -band 127)`t$(($flags -shr 4) -band 7)`t$([int](Get-ImportSpriteSourceGrayscaleInverted $sprite $pack.Name))`t$encoded"
        }
        Write-GeneratedTable((Join-Path $pack.Root 'objects/moving_platform_sizes.tsv'), $rows)
    }
    finally { [void](Invoke-AssemblySourceHost $connection 'QUIT' ''); $connection.WaitForExit(); $connection.Dispose() }
}
