# Both packs use ENEMY $5a and PART $10. Read each game's compiled attributes,
# species, text and animation. Only the parent's placement rule differs.
foreach ($pack in @(
    @{ Name='ages'; Root=$destination; Bytes=$romBytes; Symbols=$agesSymbols; Texts=$allTexts },
    @{ Name='seasons'; Root=(Split-Path $previewDestination -Parent); Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Texts=$seasonNpcTexts }
)) {
    $game = $pack.Name
    $bytes = $pack.Bytes
    $symbols = $pack.Symbols
    foreach ($symbol in @('partData','partCode10@oamData','partCode10@textIndices','part10Animations')) {
        if (!$symbols.ContainsKey($symbol) -or $symbols.ContainsKey("ambiguous:$symbol")) {
            throw "$game PART `$10: unresolved $symbol."
        }
    }
    $attr = $symbols['partData'] + 0x10 * 8
    if (($bytes[($attr+1)..($attr+4)] -join ',') -ne '129,51,0,1') {
        throw "$game PART `$10: unexpected collision attributes."
    }
    $gfx = @(Read-AssemblyMacroInvocations (Join-Path $Disassembly "data/$game/objectGfxHeaders.s") '' 'm_ObjectGfxHeader')
    $sprite = $gfx[$bytes[$attr]].Operands[0]
    if ($sprite -ne 'spr_common_items') { throw "$game PART `$10: unexpected sprite $sprite." }
    Copy-GeneratedFile ([IO.Path]::GetRelativePath($Disassembly,(Find-ImportSpriteSource $sprite $game).FullName)) "gfx/$sprite.png" $pack.Root
    $path = Join-Path $Disassembly "data/$game/partAnimations.s"
    $animTable = $symbols['part10Animations']
    $frame = ($animTable -band (-bnot 0x3fff)) + ($bytes[$animTable+2] -bor (([int]$bytes[$animTable+3] -band 0x3f) -shl 8))
    # PART $10 shares its OAM table with several following alias labels.
    $source = Read-ImportText $path
    $start = $source.IndexOf('part10OamDataPointers:', [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "$game PART `$10: missing OAM table." }
    $pointers = [regex]::Matches($source.Substring($start), '(?m)^\s*\.dw\s+(partOamData[0-9a-f]+)')
    $offset = $bytes[$frame+1]
    if ($bytes[$frame+2] -ne 0 -or ($offset -band 1) -or $offset -ge 8 -or $pointers.Count -lt 4) {
        throw "$game PART `$10: malformed animation 1."
    }
    $oamLabel = $pointers[$offset/2].Groups[1].Value
    $pointer = $symbols['part10OamDataPointers'] + $offset
    $address = $symbols[$oamLabel]
    if (!$address -or ($bytes[$pointer] -bor ([int]$bytes[$pointer+1] -shl 8)) -ne (0x4000 + ($address -band 0x3fff))) {
        throw "$game PART `$10: OAM pointer differs from $oamLabel."
    }
    $oam = Resolve-Oam "data/$game/partOamData.s" $oamLabel
    $animation = "$($bytes[$frame])@$oam"
    $types = @("# type`ttreasure-id`ttile-base`tpalette`tintro-text-id`tintro-message-base64")
    for ($type=0; $type -lt 5; $type++) {
        $textId = [int]$bytes[$symbols['partCode10@textIndices']+$type]
        if (!$pack.Texts.ContainsKey($textId)) { throw "$game PART `$10: missing seed text $textId." }
        $text = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($pack.Texts[$textId]))
        $base = $symbols['partCode10@oamData'] + 2*$type
        $types += ("{0}`t{1:x2}`t{2}`t{3}`t{4:x4}`t{5}" -f $type,(0x20+$type),([int]$bytes[$attr+5]+$bytes[$base]),$bytes[$base+1],$textId,$text)
    }
    if (!$pack.Texts.ContainsKey(0x35)) { throw "$game PART `$10: missing TX_0035." }
    $message = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($pack.Texts[0x35]))
    Write-GeneratedTable((Join-Path $pack.Root 'metadata/seed_tree_types.tsv'),$types)
    Write-GeneratedTable((Join-Path $pack.Root 'metadata/seed_tree_visual.tsv'),@("# sprite`tanimation`tno-satchel-message-base64","$sprite`t$animation`t$message"))

    $placements = @("# group`troom`torder`tid`tsubid`tseed-type`trefill-index`tseason`tsource")
    $group = -1
    foreach ($line in (Read-ImportText (Join-Path $Disassembly "objects/$game/mainData.s")).Split([char]10)) {
        if ($line -match '^group([0-7])Map([0-9a-f]{2})ObjectData:') {
            $group = [int]$Matches[1]
            $room = $Matches[2]
            $order = 0
            continue
        }
        if ($group -lt 0 -or $line -notmatch '^\s+obj_(?!End)') { continue }
        if ($line -match 'obj_SpecificEnemyA\s+\$00\s+\$5a\s+\$([0-9a-f]{2})\s+\$([0-9a-f]{2})\s+\$([0-9a-f]{2})') {
            $subId = [Convert]::ToInt32($Matches[1],16)
            $season = -1
            if ($game -eq 'ages') {
                $type = $subId -shr 4
                $bit = $subId -band 15
            } else {
                $address = $symbols['enemyCode5a@treeDataTable']
                if (!$address -or $subId -gt 5) { throw "Seasons ENEMY `$5a: unresolved tree $subId." }
                $type = $bytes[$address+3*$subId]
                $season = $bytes[$address+3*$subId+1]
                $mask = $bytes[$address+3*$subId+2]
                if ($mask -eq 0 -or ($mask -band ($mask-1)) -or $season -gt 3) { throw "Seasons ENEMY `$5a: invalid tree data for $subId." }
                $bit = [Numerics.BitOperations]::TrailingZeroCount([uint32]$mask)
            }
            $placements += ("{0}`t{1}`t{2}`t5a`t{3:x2}`t{4}`t{5}`t{6}`tobjects/{7}/mainData.s:group{0}Map{1}ObjectData" -f $group,$room,$order,$subId,$type,$bit,$season,$game)
        }
        $order++
    }
    $expected = if ($game -eq 'ages') { 10 } else { 6 }
    if ($placements.Count -ne 1+$expected) { throw "$game ENEMY `$5a: expected $expected placements." }
    Write-GeneratedTable((Join-Path $pack.Root 'objects/seed_trees.tsv'),$placements)
}
