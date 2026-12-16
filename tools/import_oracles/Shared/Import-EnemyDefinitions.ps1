# ENEMY_GREAT_FAIRY $38 is a shared fountain actor, despite its enemy dispatch.
# Preserve source text and PART_GREAT_FAIRY_HEART $30 graphics independently
# of INTERAC_GREAT_FAIRY $d5 (the linked-game and sea-cleaning cutscenes).
$fountainSource = Read-ImportText (Join-Path $Disassembly 'object_code\common\enemies\greatFairy.s')
$fountainHeartSource = Read-ImportText (Join-Path $Disassembly 'object_code\common\parts\greatFairyHeart.s')
foreach ($pattern in @(
    'greatFairy_state_uninitialized:.*?Enemy.zh\s+ld \(hl\),\$f0',
    'greatFairy_state1:.*?greatFairy_createPuff.*?Enemy.counter1\s+ld \(hl\),\$11.*?MUS_FAIRY_FOUNTAIN',
    'greatFairy_state2:.*?Object.animParameter.*?bit 7,\(hl\).*?greatFairy_state3:',
    'greatFairy_state3:.*?\$80.*?wMenuDisabled.*?DISABLE_COMPANION\|DISABLE_LINK.*?wDisabledObjects.*?wLinkHealth.*?\$04.*?TX_4100.*?ld a,30.*?\$08.*?TX_4105',
    'greatFairy_state4:.*?\$0c.*?\$09.*?greatFairy_state5:.*?\$0c.*?greatFairy_spawnCirclingHeart.*?ld \(hl\),30',
    'greatFairy_state6:.*?ecom_decCounter1.*?TREASURE_HEART_REFILL.*?MAX_LINK_HEALTH.*?greatFairy_state7:.*?Enemy.var31.*?ld \(hl\),30',
    'greatFairy_state8:.*?ecom_decCounter1.*?ld \(hl\),60.*?wDisabledObjects.*?wMenuDisabled.*?SND_FAIRYCUTSCENE.*?greatFairy_state9:.*?ecom_decCounter1.*?enemyDelete.*?bit 0,\(hl\)',
    'greatFairy_checkLinkApproached:.*?checkLinkVulnerable.*?sub \$10\s+cp \$21.*?add \$18\s+cp \$31',
    'greatFairy_updateZPosition:.*?dec \(hl\).*?and \$07.*?and \$18.*?sub \$02.*?bit 5,\(hl\).*?cpl\s+inc a.*?sub \$10',
    'greatFairy_playSoundEvery8Frames:.*?and \$07.*?SND_FAIRY_HEAL'
)) {
    if ($fountainSource -notmatch "(?s)$pattern") { throw "greatFairy.s: source state contract changed: $pattern" }
}
if ($fountainHeartSource -notmatch '(?s)ld \(hl\),\$03.*?ld a,\$20.*?objectSetPositionInCircleArc.*?partCommon_decCounter1IfNonzero.*?ld \(hl\),\$03.*?dec a\s+and \$1f.*?wLinkMaxHealth.*?wDisplayedHearts.*?ld a,\$31.*?dec \(hl\).*?partDelete') {
    throw 'greatFairyHeart.s: orbit, counter, or displayed-health gate changed.'
}

# native properties and animation streams, independent of species producers.
foreach ($pack in @(
    @{ Name = 'ages'; Bytes = $romBytes; Symbols = $agesSymbols; Root = $destination; Defines = 'ROM_AGES;AGES_ENGINE' },
    @{ Name = 'seasons'; Bytes = $seasonsRomBytes; Symbols = $seasonsSymbols; Root = (Split-Path $previewDestination -Parent); Defines = 'ROM_SEASONS;SEASONS_ENGINE' }
)) {
    $connection = Start-AssemblySourceHost "$($pack.Defines);REGION_US;BUILD_VANILLA;ENABLE_US_BUGFIXES"
    try {
        $enemyData = Read-MenuRomBytes $pack 'enemyData' 512
        $rows = [Collections.Generic.List[string]]::new()
        $rows.Add('# id`tsubid`tsprites`ttile-base`tpalette`tsource-grayscale-inverted`tradius-y`tradius-x`tdamage-quarters`thealth`tanimations-base64`traw-damage')
        $dataPath = Join-Path $Disassembly "data/$($pack.Name)/enemyData.s"
        $dataRows = @(Invoke-AssemblySourceHost $connection 'MACRO_INVOCATIONS' "$dataPath`0enemyData`0m_EnemyData")
        $extraRows = @(Invoke-AssemblySourceHost $connection 'DATA_DIRECTIVES' "$dataPath`0extraEnemyData`0.db")
        if ($dataRows.Count -ne 128 -or $extraRows.Count -eq 0 -or @($extraRows | Where-Object { $_.Operands.Count -ne 4 }).Count -ne 0) {
            throw "$($pack.Name): invalid native enemy property-table extent."
        }
        $extra = Read-MenuRomBytes $pack 'extraEnemyData' ($extraRows.Count * 4)
        # enemyCode58 mimics a metatile and shares the parent's extraEnemyData row.
        $covers = Read-MenuRomBytes $pack 'enemyCode58@collisionAndTileData' 8
        $expected = if ($pack.Name -eq 'ages') { '40-C5-40-20-52-10-52-C0' } else { '3E-C4-3E-20-4F-10-4F-C0' }
        if ([BitConverter]::ToString($covers) -ne $expected -or
            $enemyData[0x58 * 4 + 2] -ne $enemyData[0x1b * 4 + 2] -or $enemyData[0x1b * 4 + 2] -ne 0x0a -or
            [BitConverter]::ToString((Read-MenuRomBytes $pack 'enemyCode58@zVals' 4)) -ne '00-FC-F8-F4' -or
            [BitConverter]::ToString((Read-MenuRomBytes $pack 'enemyCode58@debrisTypes' 4)) -ne '00-00-06-06') {
            throw "$($pack.Name): ENEMY `$1b/`$58 cover properties, tile, mode, height or debris changed."
        }
        $coverRows = @("# subid`tmode`ttile`tsource")
        foreach ($variant in 0..3) {
            $coverRows += ("{0:x2}`t{1:x2}`t{2:x2}`tobject_code/common/enemies/bushOrRock.s:enemyCode58@collisionAndTileData+{3:x2}" -f
                $variant, $covers[2*$variant], $covers[2*$variant+1], (2*$variant))
        }
        Write-GeneratedTable((Join-Path $pack.Root 'metadata/spiny_beetle_covers.tsv'), $coverRows)
        $gfxPath = Join-Path $Disassembly "data/$($pack.Name)/objectGfxHeaders.s"
        $gfxRows = @(Invoke-AssemblySourceHost $connection 'MACRO_INVOCATIONS' "$gfxPath`0objectGfxHeaderTable`0m_ObjectGfxHeader")
        $specs=@(@(0x10,@(0,1,2,3)),@(0x51,$(if ($pack.Name -eq 'seasons') {@(1,2,3)} else {@(2,3)})),@(0x2d,@(0)),@(0x16,@(0)),@(0x0a,@(0)),@(0x0c,$(if ($pack.Name -eq 'seasons') {@(0,1,2)} else {@(0,1)})),@(0x20,@(0,1)),@(0x22,@(0,1)),@(0x17,@(0,1,2)),@(0x34,@(0,1)),@(0x43,@(0)),@(0x08,@(0)))
        $specs+=,@(0x0e,$(if($pack.Name -eq 'seasons'){@(0,1,2,3,5)}else{@(0,1,5)}))
        $specs += ,@(0x14,@(0))
        $specs += ,@(0x18,@(0))
        $specs += ,@(0x1b,@(0,1,3))
        $specs += ,@(0x24,@(0))
        $specs += ,@(0x37,@(0))
        $specs += ,@(0x38,@(0))
        $specs += ,@(0x4a,@(0,1))
        if ($pack.Name -eq 'seasons') {
            $specs += ,@(0x0d,@(0,1))
            $specs += ,@(0x40,@(1,2))
            $specs += ,@(0x48,@(0,1))
            $specs += ,@(0x25,@(0))
            $specs += ,@(0x19,@(0))
            $specs += ,@(0x3e,@(0))
            $specs += ,@(0x4e,@(0))
            $specs += ,@(0x4f,@(0..3))
            $specs += ,@(0x53,@(0,2))
            $specs += ,@(0x72,@(0))
            $specs += ,@(0x7a,@(0))
            $specs += ,@(0x47,@(0))
            $specs += ,@(0x30,@(0,1))
            $specs += ,@(0x3a,@(0))
            $specs += ,@(0x45,@(0..4))
            # The Lynel beam and Wizzrobe shot use the parent's sheet with their own part OAM.
            $partPath = Join-Path $Disassembly 'data/seasons/partAnimations.s'
            $parts = Read-MenuRomBytes $pack 'partData' (0x40 * 8)
            # King Moblin's exterior cannons. Only Seasons dispatches PART $2d here.
            $mask = Read-MenuRomBytes $pack 'partActiveCollisions' (0x2e * 4)
            $effects = Read-MenuRomBytes $pack 'objectCollisionTable' (3 * 32)
            if (($mask[(0x2d*4)..(0x2e*4-1)] -join ',') -ne '0,0,128,0' -or
                $parts[0x2d*8+1] -ne 0x82 -or $effects[2*32+0x17] -ne 0x1c -or $parts[0x3f*8+1] -ne 0x6d) {
                throw 'Seasons PART $2d/$3f bomb-only notification or disabled projectile collision changed.'
            }
            $visuals = @("# actor`tsprite`ttile-base`tpalette`tinverted`tradius-y`tradius-x`tdamage-quarters`tanimations-base64`tsource")
            foreach ($part in 0x2d,0x3f) {
                $prefix = 'part{0:x2}' -f $part
                $poses = Read-NativeObjectPointerLabels $pack $partPath ($prefix+'Animations') $connection
                $cells = Read-NativeObjectPointerLabels $pack $partPath ($prefix+'OamDataPointers') $connection
                $offset = $part * 8
                $sheet = $gfxRows[$parts[$offset]].Operands[0]
                Copy-GeneratedAsset -LiteralPath (Find-ImportSpriteSource $sheet $pack.Name).FullName -Destination (Join-Path $pack.Root "gfx/$sheet.png")
                $inversion = [int](Get-ImportSpriteSourceGrayscaleInverted $sheet $pack.Name)
                $sequences = foreach ($index in 0..($poses.Count-1)) {
                    (Read-NativeEnemyAnimation $pack $poses[$index] $cells $false ($part -eq 0x3f -and $index -eq 1)).Encoded
                }
                $encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($sequences -join "`n"))
                $visuals += "$prefix`t$sheet`t$($parts[$offset+5])`t$($parts[$offset+6] -band 7)`t$inversion`t$($parts[$offset+2] -shr 4)`t$($parts[$offset+2] -band 15)`t$(((256-$parts[$offset+3]) -band 255)/2)`t$encoded`tdata/seasons/partAnimations.s:${prefix}Animations"
            }
            $explosionPath = Join-Path $Disassembly 'data/seasons/interactionAnimations.s'
            $poses = Read-NativeObjectPointerLabels $pack $explosionPath 'interaction56Animations' $connection
            $cells = Read-NativeObjectPointerLabels $pack $explosionPath 'interaction56OamDataPointers' $connection
            $gfx = Read-MenuRomBytes $pack 'interactionData' (0x57*3)
            if (($gfx[-3..-1] -join ',') -ne '0,12,160') { throw 'Seasons INTERAC_EXPLOSION $56 graphics changed.' }
            $sequence = (Read-NativeEnemyAnimation $pack $poses[0] $cells $false $true).Encoded
            $encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($sequence))
            $visuals += "interaction56`tspr_common_sprites`t$($gfx[-2])`t$(($gfx[-1] -shr 4) -band 7)`t1`t0`t0`t0`t$encoded`tdata/seasons/interactionAnimations.s:interaction56Animations"
            Write-GeneratedTable((Join-Path $pack.Root 'effects/moblin_cannon.tsv'),$visuals)
            Write-GeneratedBytes((Join-Path $pack.Root 'effects/moblin_cannon_offsets.bin'),(Read-MenuRomBytes $pack 'table_67f0' 8))
            foreach ($shot in @(@(0x1b,'lynel_beam'),@(0x1f,'wizzrobe_projectile'))) {
                $part, $file = $shot
                $prefix = 'part{0:x2}' -f $part
                $poses = Read-NativeObjectPointerLabels $pack $partPath ($prefix+'Animations') $connection
                $cells = Read-NativeObjectPointerLabels $pack $partPath ($prefix+'OamDataPointers') $connection
                $offset = $part * 8
                $sheet = $gfxRows[$parts[$offset]].Operands[0]
                $inversion = [int](Get-ImportSpriteSourceGrayscaleInverted $sheet)
                $shots = @("# animation-index`tsprite`ttile-base`tpalette`tsource-grayscale-inverted`tanimation`tsource")
                foreach ($index in 0..3) {
                    $frame = Read-NativeEnemyAnimation $pack $poses[$index] $cells $false $false 0
                    $shots += "$index`t$sheet`t$($parts[$offset+5])`t$($parts[$offset+6] -band 7)`t$inversion`t$($frame.Encoded)`tdata/seasons/partAnimations.s:$($poses[$index])"
                }
                Write-GeneratedTable((Join-Path $pack.Root "effects/$file.tsv"),$shots)
            }
        }
        $specs+=,@(0x35,@(0,1,2))
        if ($pack.Name -eq 'seasons') { $specs+=,@(0x71,@(0)); $specs+=,@(0x13,@(0)); $specs+=,@(0x23,@(0)); $specs+=,@(0x4d,@(0)); $specs+=,@(0x2a,@(2,3)) }
        if ($pack.Name -eq 'seasons') { $specs+=,@(0x79,@(0));$specs+=,@(0x54,@(0));$specs+=,@(0x5f,@(0));$specs+=,@(0x31,@(0));$specs+=,@(0x70,@(0,1));$specs+=,@(0x78,@(0,1,2,3)) }
        if ($pack.Name -eq 'seasons') { $specs+=,@(0x2e,@(0)); $specs+=,@(0x2f,@(0)) }
        $subidLabels = $pack.Symbols.Keys -match '^enemy[0-9a-f]{2}SubidData$'
        foreach ($spec in $specs) {
            $id = $spec[0]; $hex = $id.ToString('x2'); $at = $id * 4
            $nativeRow = $dataRows[$id]
            if ($nativeRow.Operands.Count -notin @(3,4)) { throw "$($pack.Name): ENEMY `$$hex has an unsupported property row." }
            if ((Convert-AssemblyInteger $nativeRow.Operands[0]) -ne $enemyData[$at] -or
                (Convert-AssemblyInteger $nativeRow.Operands[1]) -ne $enemyData[$at + 1]) {
                throw "$($pack.Name): ENEMY `$$hex graphics/collision row differs from configured source."
            }
            $propertyRows = $null
            if (($enemyData[$at + 2] -band 0x80) -ne 0) {
                $label = $nativeRow.Operands[2]
                $pointer = (($enemyData[$at + 2] -band 0x7f) -shl 8) -bor $enemyData[$at + 3]
                if ($nativeRow.Operands.Count -ne 3 -or -not $pack.Symbols.ContainsKey($label) -or
                    $pointer -ne (($pack.Symbols[$label] -band 0x3fff) + 0x4000)) {
                    throw "$($pack.Name): ENEMY `$$hex subid pointer differs from configured source."
                }
                $sourceRows = @()
                foreach ($alias in @($subidLabels | Where-Object { $pack.Symbols[$_] -eq $pack.Symbols[$label] })) {
                    $sourceRows = @(Invoke-AssemblySourceHost $connection 'MACRO_INVOCATIONS' "$dataPath`0$alias`0m_EnemySubidData")
                    if ($sourceRows.Count -eq 0) { continue }
                    $ends = @(Invoke-AssemblySourceHost $connection 'MACRO_INVOCATIONS' "$dataPath`0$alias`0m_EnemySubidDataEnd")
                    if ($ends.Count -eq 0) { throw "$($pack.Name): ${label}: aliased subid rows require a native terminator." }
                    # unlabelled unused tables may follow the first terminator.
                    $endLine = ($ends | Sort-Object Line | Select-Object -First 1).Line
                    $sourceRows = @($sourceRows | Where-Object { $_.Line -lt $endLine })
                    break
                }
                if ($sourceRows.Count -eq 0) { throw "$($pack.Name): ${label}: no configured native subid rows, including aliases." }
                $propertyRows = Read-MenuRomBytes $pack $label (2 * $sourceRows.Count)
                for ($index = 0; $index -lt $sourceRows.Count; $index++) {
                    $operands = $sourceRows[$index].Operands
                    if ($operands.Count -ne 2) { throw "$($pack.Name): ${label}: unsupported subid row $index." }
                    $continuation = if ($index + 1 -lt $sourceRows.Count) { 0x80 } else { 0 }
                    if (((Convert-AssemblyInteger $operands[0]) -bor $continuation) -ne $propertyRows[$index * 2] -or
                        (Convert-AssemblyInteger $operands[1]) -ne $propertyRows[$index * 2 + 1]) {
                        throw "$($pack.Name): ${label}: compiled subid continuation/properties differ from configured row $index."
                    }
                }
            } elseif ($nativeRow.Operands.Count -ne 4 -or
                (Convert-AssemblyInteger $nativeRow.Operands[2]) -ne $enemyData[$at + 2] -or
                (Convert-AssemblyInteger $nativeRow.Operands[3]) -ne $enemyData[$at + 3]) {
                throw "$($pack.Name): ENEMY `$$hex inline properties differ from configured source."
            }
            $gfxId = $enemyData[$at]; $gfx = $gfxRows[$gfxId]
            if ($gfx.Operands.Count -ne 1 -and !($id -eq 0x47 -and $gfx.Operands[1] -eq '1')) { throw "$($pack.Name): ENEMY `$$hex has an unsupported composite graphics header." }
            $sprite = $gfx.Operands[0]
            $sprites=@($sprite)
            $header = Read-MenuRomBytes $pack 'objectGfxHeaderTable' (($gfxId + 1) * 3)
            if (($header[$gfxId * 3] -band 0x3f) -ne [int][Math]::Floor($pack.Symbols[$sprite] / 0x4000) -or
                (([int]$header[$gfxId * 3 + 1] -shl 8) -bor $header[$gfxId * 3 + 2]) -ne ((($pack.Symbols[$sprite] -band 0x3fff) + 0x4000) -bor $(if ($id -eq 0x47) {0x8000} else {0}))) {
                throw "$($pack.Name): ENEMY `$$hex compiled graphics pointer differs from selected source."
            }
            if($id -in @(0x72,0x78,0x79,0x7a)) {
                # extra graphics chains include the child sheet for Mothula.
                $lastIndex = $gfxId + $(switch($id){0x72 {1} 0x7a {2} default {4}})
                $sprites=@()
                $stem=$sprite -replace '_1$','_'
                $headers=Read-MenuRomBytes $pack 'objectGfxHeaderTable' (($lastIndex+1)*3)
                foreach($index in $gfxId..$lastIndex) {
                    $entry=$gfxRows[$index];$name=$stem+($index-$gfxId+1)
                    $last=$index -eq $lastIndex
                    if ($last -and $id -eq 0x7a) { $name='spr_mothula_child' }
                    if($entry.Operands[0] -cne $name -or $entry.Operands.Count -ne $(if($last){2}else{1}) -or
                        ($last -and $entry.Operands[1] -ne '1') -or
                        ($headers[$index*3]-band 0x3f) -ne [int][Math]::Floor($pack.Symbols[$name]/0x4000) -or
                        (([int]$headers[$index*3+1]-shl 8)-bor $headers[$index*3+2]) -ne
                            ((($pack.Symbols[$name]-band 0x3fff)+0x4000)-bor $(if($last){0x8000}else{0}))) {
                        throw "Seasons ENEMY `$$hex extra graphics chain at `$$($gfxId.ToString('x2')) changed."
                    }
                    $sprites+=$name
                }
            }
            $animationPath = Join-Path $Disassembly "data/$($pack.Name)/enemyAnimations.s"
            $animations = Read-NativeObjectPointerLabels $pack $animationPath "enemy${hex}Animations" $connection
            $oam = Read-NativeObjectPointerLabels $pack $animationPath "enemy${hex}OamDataPointers" $connection
            if ($id -eq 0x47) { $animations=@($animations[0..7]) } # eight heading poses, without the boss resting frame.
            if ($id -eq 0x4e) { $animations=@($animations[0..3]) } # four cardinal directions.
            if ($id -eq 0x48) { $animations=@($animations[0..3]) } # Darknut cardinal movement.
            # Great Fairy uses only pose zero of the table shared with Beetle.
            if ($id -eq 0x38) { $animations = @($animations[0]) }
            if ($id -eq 0x51) {
                # supported subids $02/$03 retain animation $00. Later pointer
                # rows belong to the distinct, unimplemented $00/$01 handlers.
                if ($animations.Count -ne 4) { throw "$($pack.Name): native Beetle animation pointer extent changed." }
                $animations = @($animations[0])
            }
            if ($id -eq 0x2a) { $animations=@($animations[0]) } # both wall-following traps retain pose zero.
            if ($id -in @(0x23,0x25)) { $animations=@($animations | Select-Object -First 2) } # airborne/landed or closed/open poses.
            if ($id -eq 0x2e) { $animations=@($animations | Select-Object -First 2) } # idle and falling Thwimp.
            if ($id -eq 0x5f) { $animations=@($animations[0]) } # Blaino’s glove keeps its initial pose.
            if ($id -eq 0x16) {
                # Beamos uses the first eight poses of a table aliased by other species.
                if ($animations.Count -lt 8) { throw "$($pack.Name): native Beamos poses are missing from the shared pointer stream." }
                $animations = @($animations | Select-Object -First 8)
            }
            if ($id -in @(0x0a,0x0c,0x20,0x22,0x4a)) {
                # Moblin routes select cardinal poses $00-$03. Seasons aliases
                # a fifth pose used by other handlers sharing this pointer stream.
                $extent = if ($pack.Name -eq 'seasons') { 5 } else { 4 }
                if ($animations.Count -ne $extent) { throw "$($pack.Name): native Moblin animation pointer extent changed." }
                $animations = @($animations | Select-Object -First 4)
            }
            $encoded = @(for ($animation = 0; $animation -lt $animations.Count; $animation++) {
                # Podoboo's sinking handler consumes parameter $ff and stops
                # advancing this stream until it selects animation $00 again.
                $stop = if($id -eq 0x34 -and $animation -in @(0,3)){1}else{-1}
                if ($id -eq 0x45) {
                    # warning eyes stop at parameter $01. Head directions and body are static.
                    $stop = if ($animation -eq 0) { 1 } else { 0 }
                }
                if ($id -eq 0x3e -and $animation -eq 1) { $stop=255 }
                if ($id -eq 0x72 -and $animation -in @(1,5)) { $stop=255 }
                # Mothula's $08 attack falls through to the $00 loop when
                # mothula_updateAnimation leaves Enemy.direction unchanged.
                if ($id -eq 0x47 -and $animation -eq 8) { $stop=0 }
                if ($id -eq 0x71 -and $animation -eq 2) { $stop=255 } # facade closes its eyes and hides.
                if ($id -eq 0x79 -and ($animation -band 3) -eq 1) { $stop=255 } # mouth closes after the second fireball.
                if ($id -eq 0x79 -and ($animation -band 3) -ge 2) { $stop=0 } # swollen poses are set explicitly and never advanced.
                if ($id -in @(0x2e,0x2f)) { $stop=0 } # these handlers set poses without calling enemyAnimate.
                if($id -eq 0x35) {
                    # emerging poses stop at parameter1; grabs cross into the
                    # sink label and both paths stop advancing at parameter3.
                    $stop=if($animation -lt 2){1}elseif($animation -ge 4){3}else{-1}
                }
                if($id -eq 0x78 -and $animation -eq 3){$stop=255} # the body changes pose when its renderer publishes $ff.
                (Read-NativeEnemyAnimation $pack $animations[$animation] $oam $false ($id -in @(0x08,0x2d) -and $animation -eq 1) $stop).Encoded
            })
            if ($encoded.Count -ne $(if ($id -eq 0x40) {5} elseif ($id -eq 0x19) {1} elseif ($id -in @(0x4e,0x48)) {4} elseif ($id -in @(0x0d,0x47)) {8} elseif ($id -eq 0x4f) {10} elseif ($id -eq 0x7a) {9} elseif ($id -eq 0x72) {7} elseif ($id -eq 0x45) {10} elseif ($id -eq 0x79) {16} elseif ($id -in @(0x2f,0x54,0x78)) {9} elseif ($id -in @(0x13,0x1b,0x37,0x38,0x3a,0x2a,0x4d,0x51,0x5f)) { 1 } elseif ($id -in @(0x16,0x35)) { 8 } elseif ($id -eq 0x70) { 5 } elseif ($id -in @(0x0a,0x0c,0x20,0x22,0x4a)) { 4 } elseif ($id -eq 0x34) { 6 } elseif ($id -in @(0x0e,0x18,0x30,0x43,0x71)) { 3 } else { 2 })) { throw "$($pack.Name): ENEMY `$$hex animation extent changed." }
            $base64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($encoded -join "`n"))
            $inverted = [int](Get-ImportSpriteSourceGrayscaleInverted $sprite)
            foreach ($subid in $spec[1]) {
                $propertyIndex = $enemyData[$at + 2]; $flags = $enemyData[$at + 3]
                if ($null -ne $propertyRows) {
                    # the loader stops at the first cleared continuation bit;
                    # higher subids reuse that last row rather than following data.
                    $row = 0
                    while ($row -lt $subid -and ($propertyRows[$row * 2] -band 0x80) -ne 0) { $row++ }
                    $propertyIndex = $propertyRows[$row * 2] -band 0x7f
                    $flags = $propertyRows[$row * 2 + 1]
                }
                if ($propertyIndex -ge $extraRows.Count) { throw "$($pack.Name): ENEMY `$${hex}:`$$($subid.ToString('x2')) extra property index is outside extraEnemyData." }
                $property = $propertyIndex * 4
                $damage = ((-$extra[$property + 2]) -band 0xff) / 2
                $rows.Add("$hex`t$($subid.ToString('x2'))`t$($sprites -join ',')`t$(($flags -band 15) * 2)`t$(($flags -shr 4) -band 7)`t$inverted`t$($extra[$property])`t$($extra[$property + 1])`t$damage`t$($extra[$property + 3])`t$base64`t$($extra[$property + 2].ToString('x2'))")
                if ($id -eq 0x31) {
                    Write-GeneratedTable((Join-Path $pack.Root 'objects/stalfos.tsv'),@(
                        "# id`tsubid`tsprite`ttile-base`tpalette`tradius-y`tradius-x`tdamage-quarters`thealth`tspeed-raw`twalk-animation`tjump-animation",
                        "$hex`t$($subid.ToString('x2'))`t$sprite`t$(($flags -band 15) * 2)`t$(($flags -shr 4) -band 7)`t$($extra[$property])`t$($extra[$property+1])`t$damage`t$($extra[$property+3])`t20`t$($encoded[0])`t$($encoded[1])"
                    ))
                }
            }
            foreach($sheet in $sprites) {
                if((Get-ImportSpriteSourceGrayscaleInverted $sheet) -ne $inverted) {throw "$sheet uses a different grayscale convention within ENEMY`$$hex."}
                Copy-GeneratedAsset -LiteralPath (Find-ImportSpriteSource $sheet).FullName -Destination (Join-Path $pack.Root "gfx/$sheet.png")
            }
        }
        if ($pack.Name -eq 'ages') {
            # the existing complete Ages producer owns this catalog. Verify its
            # rows against the independent compiled-pointer decoder before reuse.
            $existing = $commonEnemyRows
            foreach ($row in $rows | Select-Object -Skip 1) {
                if ($existing -cnotcontains $row) {
                    $fields=$row.Split("`t");$old=@($existing|Where-Object{ $_.StartsWith($fields[0]+"`t"+$fields[1]+"`t",[StringComparison]::Ordinal) })
                    $difference=if($old.Count -eq 1){ $prior=$old[0].Split("`t"); @(0..11|Where-Object{ $fields[$_] -cne $prior[$_] }) -join ',' }else{'missing row'}
                    throw "Ages native enemy definition differs from compiled US data: $($fields[0..1] -join ':'), columns $difference."
                }
            }
        } else { Write-GeneratedTable((Join-Path $pack.Root 'objects/common_enemies.tsv'),$rows) }

        $texts = if ($pack.Name -eq 'ages') { $allTexts } else { $seasonNpcTexts }
        $fountainTexts = [Collections.Generic.List[string]]::new()
        $fountainTexts.Add("# text-id`ttext-base64`tsource")
        foreach ($textId in @(0x4100, 0x4105)) {
            if (-not $texts.ContainsKey($textId)) { throw "Missing Great Fairy text $textId." }
            $fountainTexts.Add("$($textId.ToString('x4'))`t$([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($texts[$textId])))`tgreatFairy.s:greatFairy_state3")
        }
        Write-GeneratedTable((Join-Path $pack.Root 'objects\great_fairy_text.tsv'), $fountainTexts)
        $partData = Read-MenuRomBytes $pack 'partData' (0x31 * 8)
        $heartBytes = $partData[(0x30 * 8)..(0x31 * 8 - 1)]
        $heartSprite = $gfxRows[$heartBytes[0]].Operands[0]
        if ($heartSprite -cne 'spr_common_items' -or ($heartBytes[1..7] -join ',') -ne '0,0,0,1,2,5,0') {
            throw "$($pack.Name): PART_GREAT_FAIRY_HEART `$30 data changed."
        }
        $partPath = Join-Path $Disassembly "data/$($pack.Name)/partAnimations.s"
        $poses = Read-NativeObjectPointerLabels $pack $partPath 'part30Animations' $connection
        $cells = Read-NativeObjectPointerLabels $pack $partPath 'part30OamDataPointers' $connection
        if (((Read-MenuRomBytes $pack $poses[0] 3) -join ',') -ne '127,0,0') {
            throw "$($pack.Name): Great Fairy heart initial OAM frame changed."
        }
        $heartAnimation = (Read-NativeEnemyAnimation $pack $poses[0] $cells $false $false 0).Encoded
        Copy-GeneratedAsset -LiteralPath (Find-ImportSpriteSource $heartSprite $pack.Name).FullName -Destination (Join-Path $pack.Root "gfx/$heartSprite.png")
        $heartInverted = [int](Get-ImportSpriteSourceGrayscaleInverted $heartSprite $pack.Name)
        Write-GeneratedTable((Join-Path $pack.Root 'effects\great_fairy_heart.tsv'), @(
            "# sprite`ttile-base`tpalette`tinverted`tanimation`tsource"
            "$heartSprite`t$($heartBytes[5])`t$($heartBytes[6])`t$heartInverted`t$heartAnimation`tpartData.s:PART_GREAT_FAIRY_HEART"
        ))

        $stalfosSource=Read-ImportText (Join-Path $Disassembly 'object_code/common/enemies/stalfos.s')
        if ($stalfosSource -notmatch '(?s)stalfos_moveInRandomAngle:.*?ld e,\$30\s+ld bc,\$1f0f.*?SPEED_80.*?ld a,\$20' -or
            $stalfosSource -notmatch '(?s)stalfos_state08:.*?and \$07.*?cp \$02.*?stalfos_state0a:.*?ld bc,-\$200.*?SPEED_140.*?stalfos_state0b:\s+ld c,\$20' -or
            $stalfosSource -notmatch '(?s)stalfos_checkJumpAwayFromLink:.*?ld c,\$2c' -or
            ((Read-MenuRomBytes $pack 'stalfos_state_uninitialized' 2) -join ',') -ne '62,20') {
            throw "$($pack.Name): native Stalfos state operands changed."
        }
        $stalfosRows=@("# index`tvalue`tsource")
        $stalfosValues=@(32,48,7,-512,32,50,44)
        for ($index=0;$index -lt $stalfosValues.Count;$index++) {
            $stalfosRows+="$index`t$($stalfosValues[$index])`tobject_code/common/enemies/stalfos.s:state-operands"
        }
        Write-GeneratedTable((Join-Path $pack.Root 'metadata/stalfos_behavior.tsv'),$stalfosRows)

    }
    finally { [void](Invoke-AssemblySourceHost $connection 'QUIT' '') }
}
