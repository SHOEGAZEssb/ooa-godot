$seasonDestination = Split-Path $previewDestination -Parent
# full text control streams are resolved before presentation, including aliases,
# calls, jumps and physical fallthrough to the next YAML record.
$yaml = Read-ImportText (Join-Path $Disassembly 'text/seasons/text.yaml')
$rawTexts = @{}; $textOrder = [Collections.Generic.List[int]]::new(); $textEntries = @{}; $fallthroughs = @{}
foreach ($entry in [regex]::Matches($yaml, '(?ms)^  - name:(?<names>[^\r\n]*\r?\n(?:    - TX_[0-9a-f]{4}\r?\n)*)(?<rest>.*?)(?=^  - name:|\z)')) {
    $names = @(foreach ($name in [regex]::Matches($entry.Groups['names'].Value, 'TX_([0-9a-f]{4})')) { [Convert]::ToInt32($name.Groups[1].Value, 16) })
    $body = [regex]::Match($entry.Groups['rest'].Value, '(?ms)^    text: \|(?:\d+)?-\r?\n(?<body>(?:      [^\r\n]*(?:\r?\n|\z))+)')
    $raw = if ($body.Success) { [regex]::Replace($body.Groups['body'].Value.TrimEnd("`r", "`n"), '(?m)^      |\r', '') } else { '' }
    foreach ($id in $names) {
        $rawTexts[$id] = $raw
        $textEntries[$id] = $textOrder.Count
        $fallthroughs[$id] = $entry.Groups['rest'].Value -match '(?m)^    null_terminator: False\s*$'
    }
    if ($names.Count -gt 0) { $textOrder.Add($names[0]) }
}
$seasonTextFallthroughIds = @{}
foreach ($id in $rawTexts.Keys) {
    if (-not $fallthroughs[$id]) { continue }
    $next = $textEntries[$id] + 1
    if ($next -ge $textOrder.Count) { throw "Seasons TX_$($id.ToString('x4')) falls outside the text table." }
    $seasonTextFallthroughIds[$id] = $textOrder[$next]
}
function Resolve-SeasonText([int]$id, [Collections.Generic.HashSet[int]]$visiting) {
    $message = Resolve-DialogueText $id $rawTexts $seasonTextFallthroughIds @{} $visiting $false 'text/seasons/text.yaml'
    return Normalize-DialogueText $message -preservePosition $true
}
$seasonOpeningTexts = @{}; $textRows = [Collections.Generic.List[string]]::new(); $textRows.Add("# id`tmessage-base64`tsource")
foreach ($id in @((0x0c00..0x0c18) + @(0x1719,0x171a) + (0x1e00..0x1e06) + (0x2500..0x2505))) {
    if (-not $rawTexts.ContainsKey($id)) { continue }
    $seasonOpeningTexts[$id] = Resolve-SeasonText $id ([Collections.Generic.HashSet[int]]::new())
    $textRows.Add("$($id.ToString('x4'))`t$([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($seasonOpeningTexts[$id])))`ttext/seasons/text.yaml:TX_$($id.ToString('x4'))")
}
Write-GeneratedTable((Join-Path $seasonDestination 'opening/text.tsv'), $textRows)

$seasonTreasureTexts = @{}
$seasonNpcTexts = @{}
foreach ($id in @($rawTexts.Keys | Sort-Object)) {
    $seasonNpcTexts[$id] = Resolve-SeasonText $id ([Collections.Generic.HashSet[int]]::new())
}
$seasonFluteTexts = @{}
$seasonTileInteractionTexts = @{}
$seasonInventoryTexts = @{}
$seasonMapTexts = @{}
foreach ($id in $seasonNpcTexts.Keys) {
    $message = $seasonNpcTexts[$id]
    if ($id -in @(0x510c,0x510f)) { $seasonFluteTexts[$id] = $message }
    if ($id -lt 0x100) { $seasonTreasureTexts[$id] = $message }
    if (($id -ge 0x2e00 -and $id -lt 0x2f00) -or ($id -ge 0x5100 -and $id -le 0x510a) -or $id -in @(0x510d, 0x510e, 0x0901)) {
        $seasonTileInteractionTexts[$id] = $message
    }
    if (($id -ge 0x0900 -and $id -lt 0x0a00) -or ($id -ge 0x3040 -and $id -lt 0x30c0)) { $seasonInventoryTexts[$id] = $message }
    if (($id -ge 0x0200 -and $id -lt 0x0400) -or ($id -ge 0x1700 -and $id -lt 0x1800)) { $seasonMapTexts[$id] = $message }
}
