# this is the single normalized command contract consumed by the importer,
# runtime decoder, runner, actor preflight, and validation. Source aliases and
# byte shapes retain the assembly origin even when one source operation expands
# into a controller-native runtime command.
$cutsceneCommandSchemas = @{}
foreach ($row in $cutsceneVocabularyRows | Select-Object -Skip 1) {
    $columns = $row.Split([char]"`t")
    if ($columns.Count -ne 12) {
        throw "Cutscene command schema row '$($columns[0])' has " +
            "$($columns.Count) columns instead of 12."
    }
    $opcode = $columns[0]
    if ($cutsceneCommandSchemas.ContainsKey($opcode)) {
        throw "Duplicate cutscene command schema opcode '$opcode'."
    }
    $cutsceneCommandSchemas.Add($opcode, [pscustomobject]@{
        ActorShape = $columns[4]
        Arg0Shape = $columns[5]
        Arg1Shape = $columns[6]
        PayloadShape = $columns[7]
    })
}
Write-CutsceneGeneratedTable(
    (Join-Path $destination 'cutscenes\script_command_vocabulary.tsv'),
    $cutsceneVocabularyRows)
