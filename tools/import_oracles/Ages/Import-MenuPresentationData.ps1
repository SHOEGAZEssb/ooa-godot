# File-menu OAM and Ages frontend presentation. Shared inventory, map and ring
# records have their own per-game producers.
$menuBank2Path = Join-Path $Disassembly 'code\bank2.s'

function Get-MenuLocalBlock(
    [string]$path,
    [string]$globalLabel,
    [string]$localLabel
) {
    $nodes = @(Read-AssemblyLabelNodes $path $globalLabel)
    $start = -1
    for ($index = 0; $index -lt $nodes.Count; $index++) {
        if ($nodes[$index].Kind -eq 'Label' -and
            $nodes[$index].Name -ceq $localLabel) {
            if ($start -ge 0) {
                throw "$path`:$globalLabel contains duplicate local label $localLabel."
            }
            $start = $index
        }
    }
    if ($start -lt 0) {
        throw "$path`:$globalLabel is missing local label $localLabel."
    }
    $result = [Collections.Generic.List[object]]::new()
    for ($index = $start + 1; $index -lt $nodes.Count; $index++) {
        if ($nodes[$index].Kind -eq 'Label') { break }
        $result.Add($nodes[$index])
    }
    return @($result)
}

function Get-MenuLocalData(
    [string]$path,
    [string]$globalLabel,
    [string]$localLabel,
    [string]$directive
) {
    return @(Get-MenuLocalBlock $path $globalLabel $localLabel |
        Where-Object {
            $_.Kind -eq 'Data' -and $_.Name -ieq $directive
        })
}

function Read-MenuOamParts(
    [string]$path,
    [string]$globalLabel,
    [string]$localLabel
) {
    $data = @(Get-MenuLocalData $path $globalLabel $localLabel '.db')
    if ($data.Count -eq 0 -or $data[0].Operands.Count -ne 1) {
        throw "$path`:$globalLabel$localLabel has no single-byte OAM count."
    }
    $count = Convert-AssemblyInteger $data[0].Operands[0]
    $parts = [Collections.Generic.List[object]]::new()
    foreach ($node in $data | Select-Object -Skip 1) {
        if ($node.Operands.Count -ne 4) {
            throw "$($node.Path):$($node.Line): malformed OAM part in " +
                "$globalLabel$localLabel."
        }
        $values = @($node.Operands | ForEach-Object {
            Convert-AssemblyInteger $_
        })
        $parts.Add(@{
            Y = $values[0]
            X = $values[1]
            Tile = $values[2]
            Attributes = $values[3]
        })
    }
    if ($parts.Count -ne $count) {
        throw "$path`:$globalLabel$localLabel declares $count OAM parts but " +
            "contains $($parts.Count)."
    }
    return @($parts)
}

function Add-MenuOamRows(
    [Collections.Generic.List[string]]$rows,
    [string]$layout,
    [string]$globalLabel,
    [string]$localLabel
) {
    $parts = @(Read-MenuOamParts `
        $menuBank2Path $globalLabel $localLabel)
    for ($part = 0; $part -lt $parts.Count; $part++) {
        $value = $parts[$part]
        $rows.Add([string]::Join(
            "`t",
            @(
                $layout,
                $part,
                $value.Y.ToString('x2'),
                $value.X.ToString('x2'),
                $value.Tile.ToString('x2'),
                $value.Attributes.ToString('x2'),
                "$globalLabel$localLabel",
                '',
                "code/bank2.s:$globalLabel$localLabel")))
    }
}

$fileOamRows = [Collections.Generic.List[string]]::new()
$fileOamRows.Add(
    '# layout`tpart`ty`tx`ttile`tattributes`tsource-label`talias-of`tsource')
Add-MenuOamRows $fileOamRows 'decorations' `
    'fileSelect_redrawDecorationsAndSetWramBank4' '@sprites'
Add-MenuOamRows $fileOamRows 'acorn-cursor' `
    'fileSelectDrawAcornCursor' '@sprite'
Add-MenuOamRows $fileOamRows 'text-speed-cursor' `
    'fileSelectMode1' '@data'
Add-MenuOamRows $fileOamRows 'name-character-cursor' `
    'drawNameInputCursors' '@cursorOnCharacterSprites'
Add-MenuOamRows $fileOamRows 'name-lower-option-cursor' `
    'drawNameInputCursors' '@lowerOptionCursorSprites'
Add-MenuOamRows $fileOamRows 'name-entry-cursor' `
    'drawNameInputCursors' '@textInputCursorSprite'
Add-MenuOamRows $fileOamRows 'secret-entry-cursor' `
    'drawSecretInputCursors' '@textInputCursorSprite'
Add-MenuOamRows $fileOamRows 'save-quit-acorn' `
    'saveQuitMenu_drawSprites' '@acornSprite'
Add-MenuOamRows $fileOamRows 'hero-file' `
    'fileSelectDrawLink' '@spritesb'
if ($fileOamRows.Count -ne 28) {
    throw "Expected 27 file/save OAM parts, got $($fileOamRows.Count - 1)."
}
Write-GeneratedTable(
    (Join-Path $destination 'menu\file_oam.tsv'),
    $fileOamRows)

$secretGlyphRows = [Collections.Generic.List[string]]::new()
$secretGlyphRows.Add("# index`tglyph")
$secretSymbolBlock = [regex]::Match(
    (Read-ImportText (Join-Path $Disassembly 'code\bank0.s')),
    '(?ms)^secretSymbols:.*?^\.ifndef REGION_JP\s*\r?\n(?<table>.*?)^[ \t]*\.db \$00[^\r\n]*\r?\n^\.endif')
if (-not $secretSymbolBlock.Success) { throw 'Missing clean-US secretSymbols table.' }
$secretSymbolSource = $secretSymbolBlock.Groups['table'].Value
$asciiMap = @{}
foreach ($node in Read-AssemblyMacroInvocations (Join-Path $Disassembly 'include/rominfo.s') '' 'MAP') {
    if ($node.Code.Trim() -notmatch '^MAP "(.)" = \$([0-9a-fA-F]{2})$') {
        throw "include/rominfo.s:$($node.Line): unsupported ASCII mapping $($node.Code)."
    }
    $asciiMap[[int][char]$Matches[1]] = [Convert]::ToInt32($Matches[2], 16)
}
if ($asciiMap.Count -ne 1 -or $asciiMap[0x7e] -ne 0x5c) { throw 'include/rominfo.s: clean-US ASCII mapping changed.' }
$secretGlyphIndex = 0
foreach ($line in ($secretSymbolSource -split "`n")) {
    if ($line -match '^\s*\.asc\s+"([^"]+)"') {
        foreach ($character in $Matches[1].ToCharArray()) {
            $glyph = [int]$character
            if ($asciiMap.ContainsKey($glyph)) { $glyph = $asciiMap[$glyph] }
            $secretGlyphRows.Add("$secretGlyphIndex`t$($glyph.ToString('x2'))")
            $secretGlyphIndex++
        }
    } elseif ($line -match '^\s*\.db\s+(\$[0-9a-f]{2}(?:\s+\$[0-9a-f]{2})*)') {
        foreach ($value in [regex]::Matches($Matches[1], '\$([0-9a-f]{2})')) {
            if ($value.Groups[1].Value -eq '00') { continue }
            $secretGlyphRows.Add("$secretGlyphIndex`t$($value.Groups[1].Value)")
            $secretGlyphIndex++
        }
    }
}
if ($secretGlyphIndex -ne 64) { throw "Expected 64 clean-US secret glyphs, got $secretGlyphIndex." }
Write-GeneratedTable((Join-Path $destination 'menu\secret_glyphs.tsv'), $secretGlyphRows)
$secretOffsetRows = @("# index`tx")
$secretOffsetIndex = 0
foreach ($node in Get-MenuLocalData $menuBank2Path 'drawSecretInputCursors' '@lowerOptionsOffsets' '.db') {
    foreach ($operand in $node.Operands) {
        $secretOffsetRows += "$secretOffsetIndex`t$(Convert-AssemblyInteger $operand)"
        $secretOffsetIndex++
    }
}
if ($secretOffsetIndex -ne 4) { throw 'Secret input must have four lower options.' }
Write-GeneratedTable((Join-Path $destination 'menu\secret_lower_offsets.tsv'), $secretOffsetRows)
& (Join-Path $PSScriptRoot '../Shared/Import-FrontendCinematic.ps1') 'ages' $destination
