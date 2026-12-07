foreach ($pack in @(
    @{Name='ages'; Bytes=$romBytes; Symbols=$agesSymbols; Root=$destination; Texts=$allTexts; OfferCount=9},
    @{Name='seasons'; Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Root=(Split-Path $previewDestination -Parent); Texts=$seasonNpcTexts; OfferCount=11}
)) {
    $count = $pack.OfferCount
    $prices = Read-MenuRomBytes $pack 'interactionCodece@rupeeValues' $count
    $rupees = Read-MenuRomBytes $pack 'getRupeeValue@rupeeValues' 42
    $treasures = Read-MenuRomBytes $pack 'interactionCodece@treasuresToSell' ($count * 2)
    $prompts = Read-MenuRomBytes $pack 'interactionCodece@offerItemTextIndices' $count
    $messages = @(0x4505..0x4508)
    $offers = @("# subid	price	treasure	parameter	prompt	source")
    for ($i = 0; $i -lt $count; $i++) {
        $index = 2 * $prices[$i]
        if ($index + 1 -ge $rupees.Length) { throw "businessScrub.s: invalid rupee value at $i." }
        $bcd = '{0:x2}{1:x2}' -f $rupees[$index+1],$rupees[$index]
        $price = [int]::Parse($bcd)
        $textId = 0x4500 + $prompts[$i]
        $messages += $textId
        $offers += "{0:x2}	{1}	{2:x2}	{3:x2}	{4:x4}	businessScrub.s:@rupeeValues/@treasuresToSell/@offerItemTextIndices" -f $i,$price,$treasures[2*$i],$treasures[2*$i+1],$textId
    }
    $dir = Join-Path $pack.Root 'objects'
    Write-GeneratedTable((Join-Path $dir 'business_scrub_all_offers.tsv'),$offers)
    $texts = @("# text-id	utf8-base64")
    foreach ($id in ($messages | Sort-Object -Unique)) {
        if (!$pack.Texts.ContainsKey($id)) { throw "$($pack.Name): missing Business Scrub text $id." }
        $texts += "{0:x4}	{1}" -f $id,[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($pack.Texts[$id]))
    }
    Write-GeneratedTable((Join-Path $dir 'business_scrub_texts.tsv'),$texts)
    $data = Read-InteractionPresentation $pack.Name
    $poses = @("# animation	encoded-animation")
    foreach ($i in 0..4) {
        $pose = Resolve-InteractionPresentation $data 0xce $i
        if (!$pose) { throw "$($pack.Name): empty Business Scrub animation $i." }
        $poses += "{0:x2}	{1}" -f $i,$pose
    }
    Write-GeneratedTable((Join-Path $dir 'business_scrub_animations.tsv'),$poses)
    $mimic = Read-MenuRomBytes $pack 'interactionCodece@mimicBush' 10
    if ($mimic[4] -ne 0x3e -or $mimic[6] -ne 0x28 -or $mimic[8] -ne 0x3e) { throw 'businessScrub.s: unexpected group/bush tile lookup.' }
    $offsets = Read-MenuRomBytes $pack 'interactionCodece@bushYOffsets' 3
    $constants = @("# key	value","overworld-bush	$($mimic[5])","interior-bush	$($mimic[9])")
    foreach ($i in 0..2) { $constants += "offset-$i	$(([int]$offsets[$i] + 128) % 256 - 128)" }
    Write-GeneratedTable((Join-Path $dir 'business_scrub_constants.tsv'),$constants)
    $path = Join-Path $Disassembly "data/$($pack.Name)/interactionData.s"
    $row = @(Read-AssemblyMacroInvocations $path '' 'm_InteractionData' | Where-Object Comment -eq '$ce')
    if ($row.Count -ne 1) { throw "$path has no unique Business Scrub graphics row." }
    $header,$tile,$flags = @($row[0].Operands | ForEach-Object { Convert-AssemblyInteger $_ })
    $headers = @(Read-AssemblyMacroInvocations (Join-Path $Disassembly "data/$($pack.Name)/objectGfxHeaders.s") '' 'm_ObjectGfxHeader')
    $sprite = $headers[$header].Operands[0]
    if ($sprite -ne 'spr_hostilescrub' -or ($flags -band 15) -ne 0) { throw "Unexpected Business Scrub source header $header." }
    $relative = [IO.Path]::GetRelativePath($Disassembly,(Find-ImportSpriteSource $sprite $pack.Name).FullName)
    Copy-GeneratedFile $relative "gfx/$sprite.png" $pack.Root
    Write-GeneratedTable((Join-Path $dir 'business_scrub.tsv'),@("# sprite	tile-base	palette	inverted","$sprite	$tile	$(($flags -shr 4) -band 7)	$([int](Get-ImportSpriteSourceGrayscaleInverted $sprite $pack.Name))"))
}
