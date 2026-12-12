# bank0.interactionRunSimpleScript is a separate bytecode from mainScripts.
# Bound each program by the next source label so an operand cannot eat ss_end.
foreach ($program in @(
    @{ Bytes=$romBytes; Symbols=$agesSymbols; Root=$destination; File='nuun_bridge_commands'
       Start='interaction6b_bridgeToNuunSimpleScript'; Next='interaction6b_subid10Script'; RowCommands=$false },
    @{ Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Root=(Split-Path $previewDestination -Parent); File='floodgate_commands'
       Start='simpleScript_unblockingD3Dam'; Next='simpleScript_waterfallEmptyingAboveD4'; RowCommands=$true }
)) {
    $start = $program.Symbols[$program.Start]
    $end = $program.Symbols[$program.Next]
    if (!$start -or $end -le $start -or ($start -shr 14) -ne (($end-1) -shr 14)) {
        throw "$($program.Start): invalid simple script bounds."
    }
    $rows = [Collections.Generic.List[string]]::new()
    $rows.Add("# order`topcode`ta`tb`tc`td`tsource")
    $cursor = $start
    while ($cursor -lt $end) {
        $source = '{0}+${1:x2}' -f $program.Start,($cursor-$start)
        $opcode = [int]$program.Bytes[$cursor++]
        $size = switch ($opcode) {
            0 { 0 } # ss_end
            1 { 1 } # ss_wait
            2 { 1 } # ss_playsound
            3 { 2 } # ss_settile
            4 { 4 } # ss_setinterleavedtile
            5 { 3 } # ss_setrowoftiles
            7 { 4 } # ss_setrowofinterleavedtiles
            default { throw "${source}: unsupported simple script opcode $opcode." }
        }
        if ($cursor + $size -gt $end -or ($opcode -eq 0) -ne ($cursor -eq $end)) {
            throw "${source}: invalid operand extent or misplaced ss_end."
        }
        $args4 = @(0,0,0,0)
        for ($i=0; $i -lt $size; $i++) { $args4[$i] = [int]$program.Bytes[$cursor++] }
        if ($opcode -in 5,7 -and (!$program.RowCommands -or $args4[0] -eq 0 -or
            ($args4[1] -band 15) + $args4[0] -gt 10 -or $args4[1] -ge 0x80)) {
            throw "${source}: invalid overworld tile row."
        }
        if ($args4[3] -gt 3) { throw "${source}: invalid interleave direction." }
        $rows.Add((@(($rows.Count-1),$opcode) + $args4 + @($source)) -join "`t")
    }
    if ($opcode -ne 0) { throw "$($program.Start): missing ss_end." }
    Write-GeneratedTable((Join-Path $program.Root "objects/$($program.File).tsv"),$rows)
}
