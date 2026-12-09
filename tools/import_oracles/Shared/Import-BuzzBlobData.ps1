# enemyCode18 shares its state machine. Each ROM supplies its operands, text and shock palette.
foreach ($pack in @(
    @{Name='ages'; Bytes=$romBytes; Symbols=$agesSymbols; Root=$destination; Texts=$allTexts},
    @{Name='seasons'; Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Root=(Split-Path $previewDestination -Parent); Texts=$seasonNpcTexts}
)) {
    $init = Read-MenuRomBytes $pack 'buzzblob_state_uninitialized' 2
    $roam = Read-MenuRomBytes $pack 'buzzblob_state8' 15
    $hit = Read-MenuRomBytes $pack 'enemyCode18' 44
    $talk = Read-MenuRomBytes $pack 'buzzblob_checkShowText' 17
    if ($init[0] -ne 0x3e -or $roam[3] -ne 0x01 -or $roam[11] -ne 0x3e -or $roam[13] -ne 0x81 -or
        ($hit[40..42] -join ',') -ne '46,134,54' -or ($talk[10,12,14,15] -join ',') -ne '230,198,79,6') {
        throw "$($pack.Name): ENEMY_BUZZBLOB movement, shock counter or Cukeman text instruction changed."
    }
    $textBase = ([int]$talk[16] -shl 8) + $talk[13]
    $mask = $talk[11]
    if ($textBase -ne 0x2f1e -or $mask -ne 7) { throw "$($pack.Name): unexpected Cukeman text range." }
    Write-GeneratedTable((Join-Path $pack.Root 'metadata/buzzblob_behavior.tsv'), @(
        "# speed`tangle-mask`tduration-mask`tduration-base`tshock-frames`ttext-base`ttext-mask`tsource",
        "$($init[1])`t$($roam[5])`t$($roam[4])`t$($roam[12])`t$($hit[43])`t$($textBase.ToString('x4'))`t$mask`tobject_code/common/enemies/buzzblob.s:enemyCode18"))
    $texts = @("# text-id`ttext-base64`tsource")
    foreach ($id in $textBase..($textBase + $mask)) {
        if (!$pack.Texts.ContainsKey($id)) { throw "$($pack.Name): missing Cukeman text $id." }
        $texts += "{0:x4}`t{1}`tobject_code/common/enemies/buzzblob.s:buzzblob_checkShowText" -f $id,[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($pack.Texts[$id]))
    }
    Write-GeneratedTable((Join-Path $pack.Root 'objects/cukeman_text.tsv'), $texts)

    $headers = Read-ImportText (Join-Path $Disassembly "data/$($pack.Name)/paletteHeaders.s")
    $palette = [regex]::Match($headers, '(?m)^m_PaletteHeaderStart \$0c, PALH_0c\s+m_PaletteHeaderBg\s+0, 8, (\w+)\s+m_PaletteHeaderSpr\s+0, 8, (\w+)\s+m_PaletteHeaderEnd')
    if (!$palette.Success) { throw "$($pack.Name): updateLinkBeingShocked requires full PALH_0c background and sprite palettes." }
    $colors = Read-ImportText (Join-Path $Disassembly "data/$($pack.Name)/paletteData.s")
    Write-GeneratedBytes((Join-Path $pack.Root 'metadata/electric_shock_bg_palette.bin'), (Read-PaletteBytes $palette.Groups[1].Value 32 $colors))
    Write-GeneratedBytes((Join-Path $pack.Root 'metadata/electric_shock_obj_palette.bin'), (Read-PaletteBytes $palette.Groups[2].Value 32 $colors))
}
