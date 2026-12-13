# partCode13 uses the same seed reaction, but assigns a different sparkle subid in Seasons.
foreach ($pack in @(
    @{Name='ages'; Defines='ROM_AGES;AGES_ENGINE'; Bytes=$romBytes; Symbols=$agesSymbols; Root=$destination; Texts=$allTexts; Subids=0..0x13},
    @{Name='seasons'; Defines='ROM_SEASONS;SEASONS_ENGINE'; Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Root=(Split-Path $previewDestination -Parent); Texts=$seasonNpcTexts; Subids=@(0x0d,0x15,0x17,0x18,0x1d)}
)) {
    $connection=Start-AssemblySourceHost "$($pack.Defines);REGION_US;BUILD_VANILLA;ENABLE_US_BUGFIXES"
    try {
        $gfxPath=Join-Path $Disassembly "data/$($pack.Name)/objectGfxHeaders.s"
        $headers=@((Invoke-AssemblySourceHost $connection 'MACRO_INVOCATIONS' "$gfxPath`0objectGfxHeaderTable`0m_ObjectGfxHeader" | ConvertFrom-Json) | Where-Object IsActive)
        $parts=Read-MenuRomBytes $pack 'partData' (0x14*8)
        $part=$parts[(0x13*8)..(0x14*8-1)]
        $sprite=$headers[$part[0]].Operands[0]
        $initial=Read-MenuRomBytes $pack 'partCode13' 22
        $floor=Read-MenuRomBytes $pack 'partCode13@state0' 14
        $solid=Read-MenuRomBytes $pack 'objectMakeTileSolid' 6
        $activate=Read-MenuRomBytes $pack 'partCode13@state2' 40
        $speak=Read-MenuRomBytes $pack 'partCode13@state3' 22
        if ($initial[5] -ne 0xfe -or $initial[20] -ne 0x36 -or $floor[12] -ne 0x36 -or
            $solid[3] -ne 0x36 -or $activate[5] -ne 0x36 -or $speak[13] -ne 0xfe -or
            $speak[19] -ne 6 -or ($activate[34..35] -join ',') -ne '54,132') {
            throw "$($pack.Name): PART $13 activation and text instructions changed."
        }
        $sparkSub=0
        if ($activate[36] -eq 0x2c -and $activate[37] -eq 0x36) { $sparkSub=[int]$activate[38] }
        elseif ($activate[36] -ne 0xc3) { throw "$($pack.Name): unrecognized sparkle spawn." }
        $sparkData=Read-MenuRomBytes $pack 'interaction84SubidData' (3*($sparkSub+1))
        $sparkSprite=$headers[$sparkData[3*$sparkSub]].Operands[0]
        $sparkFlags=$sparkData[3*$sparkSub+2]
        foreach ($sheet in @($sprite,$sparkSprite)) {
            Copy-Item -LiteralPath (Find-ImportSpriteSource $sheet $pack.Name).FullName -Destination (Join-Path $pack.Root "gfx/$sheet.png") -Force
        }
        $path=Join-Path $Disassembly "data/$($pack.Name)/partAnimations.s"
        $poses=Read-NativeObjectPointerLabels $pack $path 'part13Animations' $connection
        $oam=Read-NativeObjectPointerLabels $pack $path 'part13OamDataPointers' $connection
        $idle=(Read-NativeEnemyAnimation $pack $poses[0] $oam $false).Encoded
        $speaking=(Read-NativeEnemyAnimation $pack $poses[1] $oam $false).Encoded
        $path=Join-Path $Disassembly "data/$($pack.Name)/interactionAnimations.s"
        $poses=Read-NativeObjectPointerLabels $pack $path 'interaction84Animations' $connection
        $oam=Read-NativeObjectPointerLabels $pack $path 'interaction84OamDataPointers' $connection
        $sparkle=(Read-NativeEnemyAnimation $pack $poses[$sparkFlags -band 15] $oam $false $true).Encoded
        $offsets=Read-MenuRomBytes $pack 'partCode13@owlStatueSparkleOffset' 12
        $pairs=@(for ($i=0; $i -lt 12; $i+=2) {
            $x=(([int]$offsets[$i+1]+128) -band 255)-128
            $y=(([int]$offsets[$i]+128) -band 255)-128
            "$x,$y"
        }) -join ';'
        $rows=@("# subid`ttext-id`tutf8-base64`tsprite`ttile-base`tpalette`tcollision-mode`tradius-y`tradius-x`tdamage`thealth`tidle-animation`tspeaking-animation`tfloor-tile`tfloor-collision`tmystery-collision`tactivation-counter`tspeaking-counter`ttext-counter`tsparkle-offsets`tsparkle-sprite`tsparkle-tile-base`tsparkle-palette`tsparkle-animation`tsource`tsparkle-subid")
        foreach ($sub in $pack.Subids) {
            $textId=([int]$speak[20] -shl 8) + $sub
            if (!$pack.Texts.ContainsKey($textId)) { throw "$($pack.Name): PART $13 missing text $textId." }
            $msg=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($pack.Texts[$textId]))
            $fields=@($sub.ToString('x2'),$textId.ToString('x4'),$msg,$sprite,$part[5].ToString('x2'),($part[6] -band 7),
                $part[1].ToString('x2'),($part[2] -shr 4),($part[2] -band 15),$part[3].ToString('x2'),$part[4].ToString('x2'),
                $idle,$speaking,$floor[13].ToString('x2'),$solid[4].ToString('x2'),$initial[6].ToString('x2'),
                $initial[21],$activate[6],$speak[14],$pairs,$sparkSprite,($sparkData[3*$sparkSub+1] -band 127).ToString('x2'),
                (($sparkFlags -shr 4) -band 7),$sparkle,"object_code/common/parts/owlStatue.s:partCode13+TX_$($textId.ToString('x4'))",$sparkSub)
            $rows+=($fields -join "`t")
        }
        Write-GeneratedTable((Join-Path $pack.Root 'objects/owl_statues.tsv'),$rows)
    }
    finally { [void](Invoke-AssemblySourceHost $connection 'QUIT' ''); $connection.WaitForExit(); $connection.Dispose() }
}
