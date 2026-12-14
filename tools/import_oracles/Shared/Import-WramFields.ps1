# resolve symbols independently: two aliases at one Ages address can have
# different Seasons addresses, so numeric interval translation is ambiguous.
$commonDestination = Join-Path (Split-Path $destination -Parent) 'common'
$fields = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($symbols in $agesSymbols, $seasonsSymbols) {
    foreach ($name in ($symbols.Keys -clike 'w*')) {
        if ($symbols[$name] -ge 0xc000 -and $symbols[$name] -le 0xdfff) { [void]$fields.Add($name) }
    }
}
$names = [string[]]@($fields)
[Array]::Sort($names, [StringComparer]::Ordinal)
$rows = [Collections.Generic.List[string]]::new()
$rows.Add("# symbol`tages-address`tseasons-address`tsource")
foreach ($name in $names) {
    $ages = if ($agesSymbols.ContainsKey($name)) { $agesSymbols[$name].ToString('x4') } else { '-' }
    $seasons = if ($seasonsSymbols.ContainsKey($name)) { $seasonsSymbols[$name].ToString('x4') } else { '-' }
    $rows.Add("$name`t$ages`t$seasons`tinclude/wram.s:$name")
}
Write-GeneratedTable((Join-Path $commonDestination 'metadata/wram_fields.tsv'), $rows)
