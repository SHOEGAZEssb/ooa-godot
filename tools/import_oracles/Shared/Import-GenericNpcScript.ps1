$commonDestination = Join-Path (Split-Path $destination -Parent) 'common'
# Direct native entry starts at initcollisions. Opcode $97 retains the text
# selected by the caller and returns to the generic script on the next visit.
$genericPath = Join-Path $Disassembly 'scripts/common/commonScripts.s'
$genericOps = [Collections.Generic.HashSet[string]]@('initcollisions','checkabutton','showloadedtext','scriptjump')
$genericCommands = @(Read-AssemblyCutsceneCommands $genericPath 'genericNpcScript' $genericOps)
if (($genericCommands.Opcode -join ',') -ne 'initcollisions,checkabutton,showloadedtext,scriptjump') {
    throw 'genericNpcScript: unexpected shared conversation body.'
}
$genericRows = @(ConvertTo-CutsceneCommandRows $genericCommands 'Self')
$scriptingSource = Read-ImportText 'code/scripting.s'
$transferLine = Get-AssemblySourceLine $scriptingSource '(?m)^scriptCmd_runGenericNpc:' 'scriptCmd_runGenericNpc'
$genericRows += New-CutsceneCommandRow 'genericNpcScript' $genericCommands.Count 'scriptCmd_runGenericNpc' $transferLine 'entergenericnpc' 'Self' '' '' ''
Write-CutsceneGeneratedTable((Join-Path $commonDestination 'cutscenes/generic_npc_commands.tsv'), $genericRows)
