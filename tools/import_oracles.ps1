param(
    [string]$Disassembly = (Join-Path $PSScriptRoot '..\external\oracles-disasm'),
    [string]$Rom,
    [string]$SeasonsRom,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\assets\oracle'),
    [switch]$SkipBuild,
    [switch]$RequireNative,
    [switch]$Force,
    [ValidateRange(1, 32)][int]$Workers = [Math]::Min(4, [Environment]::ProcessorCount),
    [switch]$Profile
)

$ErrorActionPreference = "Stop"
$importTimer = [Diagnostics.Stopwatch]::StartNew()
$importRoot = $PSScriptRoot
$importModuleRoot = Join-Path $importRoot 'import_oracles'
. (Join-Path $importRoot 'Resolve-OracleRom.ps1')
$Rom = Resolve-OracleRom -Rom $Rom
$seasonsReference = Resolve-OracleRom -Game seasons -RequireSymbols
$SeasonsRom = if ($SeasonsRom) { Resolve-OracleRom -Game seasons -Rom $SeasonsRom } else { $seasonsReference }
$seasonsRomBytes = [IO.File]::ReadAllBytes($SeasonsRom)
# native labels are bank scoped; Seasons' interaction and companion can share a name.
function Read-CompiledRomSymbols([string]$path) {
    $symbols=[Collections.Hashtable]::new([StringComparer]::Ordinal)
    foreach($line in [IO.File]::ReadAllLines($path)){
        if($line -notmatch '^(?<bank>[0-9a-f]{2}):(?<address>[0-9a-f]{4}) (?<name>\S+)$'){continue}
        $bank=[Convert]::ToInt32($Matches.bank,16);$address=[Convert]::ToInt32($Matches.address,16);$name=$Matches.name
        $actual=if($address -ge 0x8000 -or $bank -eq 0){$address}else{$bank*0x4000+($address -band 0x3fff)}
        $qualified='bank:{0:x2}:{1}' -f $bank,$name
        foreach($key in @($name,$qualified)){
            if($symbols.ContainsKey($key) -and $symbols[$key] -ne $actual){$symbols["ambiguous:$key"]=1}
            $symbols[$key]=$actual
        }
    }
    return $symbols
}
$agesSymbolPath = [IO.Path]::ChangeExtension((Resolve-OracleRom -Game ages -RequireSymbols),'.sym')
$seasonsSymbolPath = [IO.Path]::ChangeExtension($seasonsReference,'.sym')

class ImportStageContract {
    [string]$Name
    [string]$Script
    [string[]]$Inputs
    [string[]]$Outputs
    [string[]]$FunctionInputs
    [string[]]$FunctionOutputs

    ImportStageContract(
        [string]$name,
        [string]$script,
        [string[]]$inputs,
        [string[]]$outputs,
        [string[]]$functionInputs,
        [string[]]$functionOutputs
    ) {
        $this.Name = $name
        $this.Script = $script
        $this.Inputs = $inputs
        $this.Outputs = $outputs
        $this.FunctionInputs = $functionInputs
        $this.FunctionOutputs = $functionOutputs
    }
}

function New-ImportStageContract(
    [string]$name,
    [string]$script,
    [string[]]$inputs = @(),
    [string[]]$outputs = @(),
    [string[]]$functionInputs = @(),
    [string[]]$functionOutputs = @()
) {
    return [ImportStageContract]::new(
        $name,
        $script,
        $inputs,
        $outputs,
        $functionInputs,
        $functionOutputs)
}

. (Join-Path $importModuleRoot 'Ages/SourceConfiguration.ps1')

$stageContracts = @(
    New-ImportStageContract 'vanilla-tilesets' 'Ages/Import-VanillaTilesets.ps1' -inputs @('assemblySourceHost') -functionInputs @('Invoke-AssemblySourceHost') `
        -functionOutputs @('Expand-TransitionGraphics')
    New-ImportStageContract 'global-flags' 'Shared/Import-GlobalFlags.ps1' `
        -outputs @('globalFlagValues', 'seasonsGlobalFlagValues') `
        -functionInputs @('Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'single-tile-changes' 'Shared/Import-SingleTileChanges.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -outputs @('singleTileChangeRecords')
    New-ImportStageContract 'world' 'Ages/Import-WorldAssets.ps1' `
        -inputs @('globalFlagValues') `
        -outputs @(
            'tilesets',
            'paletteHeaderSource', 'paletteDataSource', 'tilesetRecordSize', 'tilesetMetadata', 'continuousRespawnRows')
    New-ImportStageContract 'suction-pits' 'Ages/Import-SuctionPitData.ps1'
    New-ImportStageContract 'save-initialization' 'Ages/Import-SaveInitializationData.ps1'
    New-ImportStageContract 'menus' 'Ages/Import-MenuAssets.ps1' `
        -inputs @('paletteDataSource') `
        -outputs @('textYaml') `
        -functionOutputs @(
            'Export-PaletteBlock', 'Read-PaletteBytes', 'Normalize-DialogueText')
    New-ImportStageContract `
        'menu-presentation' 'Ages/Import-MenuPresentationData.ps1' `
        -functionOutputs @('Get-MenuLocalData')
    New-ImportStageContract 'dialogue' 'Ages/Import-DialogueAndIntro.ps1' `
        -inputs @('textYaml') `
        -outputs @(
            'npcInteractionIds', 'allTexts', 'allTextPositions', 'allTextIdsByName',
            'allTextFallthroughIds', 'objectGfxHeaderSource') `
        -functionInputs @('Normalize-DialogueText') `
        -functionOutputs @('Read-IntroOamParts')
    New-ImportStageContract 'treasure-catalog-reader' 'Shared/Read-TreasureObjects.ps1' `
        -functionInputs @('Start-AssemblySourceHost', 'Invoke-AssemblySourceHost') `
        -functionOutputs @('Read-TreasureObjectCatalog')
    New-ImportStageContract 'map-and-items' 'Ages/Import-MapAndItemData.ps1' `
        -inputs @('allTextIdsByName', 'allTextPositions', 'allTexts', 'allTextFallthroughIds', 'agesSymbols') `
        -functionInputs @('Read-TreasureObjectCatalog', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost') `
        -outputs @(
            'enemyUnspawnableTileCount', 'soundIds', 'treasureIds',
            'treasureObjectRecords', 'treasureObjectSource') `
        -functionOutputs @('Read-HexBytes')
    New-ImportStageContract 'interaction-presentation' 'Shared/Read-InteractionPresentation.ps1' `
        -functionOutputs @('Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Format-NpcAnimationFrame', 'Join-NpcAnimationFrames')
    New-ImportStageContract 'family-placements' 'Shared/Import-FamilyPlacements.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -outputs @('familyPlacements')
    New-ImportStageContract 'npcs' 'Ages/Import-NpcData.ps1' `
        -inputs @(
            'allTextFallthroughIds', 'allTextPositions', 'allTexts', 'familyPlacements',
            'globalFlagValues',
            'npcInteractionIds', 'objectGfxHeaderSource', 'paletteHeaderSource',
            'singleTileChangeRecords', 'soundIds', 'tilesetRecordSize',
            'tilesetMetadata', 'treasureIds', 'treasureObjectRecords') `
        -outputs @(
            'dungeonMechanicRows', 'dungeonSharedPlacementRows', 'gfxNames',
            'interactionAnimationSource', 'interactionGraphics',
            'mainObjectLines', 'mainObjectSource', 'nayruCutsceneSource',
            'nayruScriptSource', 'npcAnimationDefinitions', 'npcAnimationTables',
            'npcOamBlocks', 'npcOamPointerTables', 'npcRows',
            'partAnimationDefinitions', 'partAnimationTables', 'partOamBlocks', 'partOamPointerTables',
            'treasureObjectSource') `
        -functionInputs @('Export-PaletteBlock', 'Get-ImportSpriteSourceGrayscaleInverted', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Format-NpcAnimationFrame', 'Join-NpcAnimationFrames') `
        -functionOutputs @('Resolve-NpcAnimation', 'Resolve-PartAnimation', 'Resolve-OceanText', 'Resolve-InteractionGraphics')
    New-ImportStageContract 'collapsing-floor' 'Ages/Import-CollapsingFloor.ps1' `
        -inputs @('mainObjectLines', 'soundIds')
    New-ImportStageContract 'cutscene-commands' 'Shared/Import-CutsceneData.ps1' `
        -inputs @('assemblySourceHost') `
        -outputs @('cutsceneCommandHeader', 'generatedCutsceneCommandStreams') `
        -functionInputs @('Invoke-AssemblySourceHost') `
        -functionOutputs @('ConvertTo-CutsceneCommandPayload', 'Find-CutsceneCommandSourceLine', 'Get-AssemblySourceLine', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Read-AssemblyNpcProgramRows', 'Test-GeneratedCutsceneCommandStreams', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-normalization' 'Shared/Convert-CutsceneCommands.ps1' `
        -inputs @('cutsceneCommandHeader') `
        -functionInputs @('New-CutsceneCommandRow', 'Read-AssemblyNpcProgramRows') `
        -functionOutputs @('ConvertTo-CutsceneCommandRows', 'ConvertTo-NpcProgramRows', 'Resolve-CutscenePredicateOpcode', 'Resolve-CutsceneRandomBits')
    New-ImportStageContract 'generic-npc-script' 'Shared/Import-GenericNpcScript.ps1' `
        -inputs @('cutsceneCommandHeader', 'generatedCutsceneCommandStreams') `
        -functionInputs @('Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows', 'Get-AssemblySourceLine', 'New-CutsceneCommandRow', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-portals' 'Ages/Import-TimePortalData.ps1' `
        -inputs @('allTexts', 'gfxNames', 'interactionAnimationSource', 'interactionGraphics', 'mainObjectLines', 'npcAnimationTables', 'soundIds', 'treasureIds') `
        -functionInputs @('Read-PaletteBytes', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'water-pushblocks' 'Ages/Import-WaterPushblockData.ps1' `
        -inputs @('gfxNames', 'interactionGraphics', 'soundIds') `
        -functionInputs @('Resolve-NpcAnimation')
    New-ImportStageContract 'cutscene-maku-tree' 'Ages/Import-MakuTreeData.ps1' `
        -inputs @('allTextFallthroughIds', 'allTextPositions', 'allTexts', 'gfxNames', 'interactionGraphics', 'paletteDataSource', 'paletteHeaderSource', 'treasureObjectRecords', 'treasureObjectSource') `
        -outputs @('makuStopSound', 'objectGfxSource') `
        -functionInputs @('Find-CutsceneCommandSourceLine', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-ralph-portal' 'Ages/Import-RalphPortalData.ps1' `
        -inputs @('allTextPositions', 'allTexts', 'npcRows') `
        -outputs @('globalFlagSource', 'ralphScriptSource', 'speedMatch', 'speedSource') `
        -functionInputs @('Find-CutsceneCommandSourceLine', 'New-CutsceneCommandRow', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-deku-forest' 'Ages/Import-DekuForestData.ps1' `
        -inputs @('allTextPositions', 'allTexts', 'cutsceneCommandHeader', 'gfxNames', 'globalFlagValues', 'interactionGraphics', 'mainObjectSource', 'paletteDataSource', 'soundIds', 'speedSource', 'treasureIds', 'treasureObjectRecords') `
        -functionInputs @('ConvertTo-CutsceneCommandRows', 'Find-CutsceneCommandSourceLine', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'palace' 'Ages/Import-PalaceData.ps1' `
        -inputs @('allTextFallthroughIds', 'allTextPositions', 'allTexts', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics', 'speedSource') `
        -functionInputs @('ConvertTo-CutsceneCommandRows', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable') `
        -functionOutputs @('Resolve-PalaceText')
    New-ImportStageContract 'cutscene-enter-past' 'Ages/Import-EnterPastData.ps1' `
        -inputs @('allTextPositions', 'allTexts', 'globalFlagSource', 'npcRows', 'ralphScriptSource', 'speedMatch', 'speedSource') `
        -functionInputs @('Find-CutsceneCommandSourceLine', 'New-CutsceneCommandRow', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-graveyard-story' 'Ages/Import-GraveyardStoryData.ps1' `
        -inputs @('allTextPositions', 'allTexts', 'mainObjectSource', 'npcRows', 'speedSource') `
        -functionInputs @('Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-impa' 'Ages/Import-ImpaCutsceneData.ps1' `
        -inputs @('allTextPositions', 'allTexts', 'gfxNames', 'interactionGraphics', 'mainObjectLines', 'npcRows', 'paletteDataSource', 'speedSource') `
        -functionInputs @('Export-PaletteBlock', 'Find-CutsceneCommandSourceLine', 'New-CutsceneCommandRow', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable', 'Read-AssemblyNpcProgramRows', 'ConvertTo-NpcProgramRows') `
        -functionOutputs @('Resolve-ObjectSpeed', 'Resolve-SoundConstant')
    New-ImportStageContract 'zelda-rescue' 'Ages/Import-ZeldaRescue.ps1' `
        -inputs @('allTexts', 'globalFlagValues', 'gfxNames', 'interactionGraphics', 'cutsceneCommandHeader') `
        -functionInputs @('ConvertTo-CutsceneCommandRows', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Resolve-PalaceText', 'Resolve-SoundConstant', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-vocabulary' 'Shared/Import-CutsceneVocabulary.ps1' `
        -inputs @('cutsceneVocabularyRows') `
        -outputs @('cutsceneCommandSchemas') `
        -functionInputs @('Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-nayru' 'Ages/Import-NayruCutsceneData.ps1' `
        -inputs @('nayruCutsceneSource', 'nayruScriptSource', 'speedSource', 'allTexts') `
        -functionInputs @('ConvertTo-CutsceneCommandRows', 'Get-AssemblySourceLine', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-ObjectSpeed', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-black-tower' 'Ages/Import-BlackTowerData.ps1' `
        -inputs @('allTexts', 'gfxNames', 'interactionGraphics') `
        -outputs @('blackTowerCutsceneSource', 'musicConstantSource') `
        -functionInputs @('ConvertTo-CutsceneCommandPayload', 'Export-PaletteBlock', 'Find-CutsceneCommandSourceLine', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Resolve-ObjectSpeed', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-maku-rescue' 'Ages/Import-MakuRescueData.ps1' `
        -inputs @('allTextPositions', 'allTexts', 'gfxNames', 'globalFlagValues', 'interactionGraphics', 'paletteHeaderSource') `
        -functionInputs @('ConvertTo-CutsceneCommandPayload', 'Export-PaletteBlock', 'Get-AssemblySourceLine', 'New-CutsceneCommandRow', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-dungeon-story' 'Ages/Import-DungeonStoryData.ps1' `
        -inputs @('allTexts', 'blackTowerCutsceneSource', 'gfxNames', 'globalFlagValues', 'interactionGraphics', 'treasureIds') `
        -functionInputs @('ConvertTo-CutsceneCommandPayload', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-post-d7' 'Ages/Import-PostD7Data.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'gfxNames', 'interactionGraphics', 'cutsceneCommandHeader') `
        -functionInputs @('ConvertTo-CutsceneCommandRows', 'Resolve-NpcAnimation', 'Resolve-OceanText', 'Resolve-ObjectSpeed', 'Read-AssemblyCutsceneCommands', 'New-CutsceneCommandRow', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-harp-story' 'Ages/Import-HarpStoryData.ps1' `
        -inputs @('allTexts', 'gfxNames', 'interactionGraphics', 'mainObjectSource', 'objectGfxSource', 'treasureObjectRecords') `
        -functionInputs @('New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-trade-dialogue' 'Ages/Import-TradeDialogueData.ps1' `
        -inputs @('allTexts', 'cutsceneCommandHeader', 'mainObjectSource', 'treasureObjectRecords') `
        -outputs @('musicSource', 'roomFlagSource', 'tradeItemSource') `
        -functionInputs @('ConvertTo-CutsceneCommandRows', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Resolve-OceanText', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-npc-scripts' 'Ages/Import-NpcScriptData.ps1' `
        -inputs @('allTexts', 'cutsceneCommandHeader', 'mainObjectSource', 'roomFlagSource', 'tradeItemSource', 'treasureObjectRecords') `
        -functionInputs @('ConvertTo-CutsceneCommandRows', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Resolve-OceanText', 'Resolve-ObjectSpeed', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'farore' 'Ages/Import-FaroreData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'allTextFallthroughIds', 'interactionGraphics', 'gfxNames') `
        -functionInputs @('ConvertTo-NpcProgramRows', 'Write-CutsceneGeneratedTable', 'Read-AssemblyNpcProgramRows', 'Read-ImportText', 'Resolve-OceanText', 'Resolve-NpcAnimation', 'Find-ImportSpriteSource', 'Resolve-InteractionGraphics')
    New-ImportStageContract 'shared-npcs' 'Ages/Import-SharedNpcData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'allTextFallthroughIds', 'cutsceneCommandHeader') `
        -functionInputs @('ConvertTo-CutsceneCommandRows', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Resolve-OceanText', 'Resolve-ObjectSpeed', 'Resolve-SoundConstant', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-ocean' 'Ages/Import-OceanData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'allTextFallthroughIds', 'cutsceneCommandHeader', 'gfxNames', 'globalFlagValues', 'interactionGraphics', 'mainObjectSource', 'speedSource', 'treasureObjectRecords') `
        -functionInputs @('New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Resolve-OceanText', 'Resolve-ObjectSpeed', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'library' 'Ages/Import-LibraryData.ps1' `
        -inputs @('allTexts', 'cutsceneCommandHeader', 'gfxNames', 'globalFlagValues', 'interactionGraphics', 'mainObjectSource', 'treasureObjectRecords') `
        -functionInputs @('New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-CutscenePredicateOpcode', 'Resolve-NpcAnimation', 'Resolve-OceanText', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'sea-fairy' 'Ages/Import-SeaFairyData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'allTextFallthroughIds', 'cutsceneCommandHeader', 'gfxNames', 'globalFlagValues', 'interactionGraphics', 'mainObjectSource', 'partAnimationDefinitions', 'partAnimationTables', 'partOamBlocks', 'partOamPointerTables') `
        -functionInputs @('ConvertTo-CutsceneCommandRows', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Resolve-PartAnimation', 'Resolve-OceanText', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-trade-quest' 'Ages/Import-TradeQuestData.ps1' `
        -inputs @('allTextFallthroughIds', 'allTextPositions', 'allTexts', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics', 'mainObjectSource', 'musicSource', 'roomFlagSource', 'tradeItemSource', 'treasureObjectRecords') `
        -functionInputs @('ConvertTo-CutsceneCommandPayload', 'ConvertTo-CutsceneCommandRows', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Resolve-ObjectSpeed', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-goron-cave' 'Ages/Import-GoronCaveData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'allTextFallthroughIds', 'gfxNames', 'interactionGraphics', 'treasureObjectRecords') `
        -functionInputs @('New-CutsceneCommandRow', 'Resolve-CutsceneRandomBits', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-ralph-quests' 'Ages/Import-RalphQuestData.ps1' `
        -inputs @('allTexts', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics', 'mainObjectSource', 'musicConstantSource') `
        -functionInputs @('ConvertTo-CutsceneCommandPayload', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Resolve-ObjectSpeed', 'Resolve-SoundConstant', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-rafton' 'Ages/Import-RaftonData.ps1' `
        -inputs @('agesSymbols', 'allTextFallthroughIds', 'allTexts', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics', 'mainObjectSource', 'roomFlagSource', 'speedSource', 'tradeItemSource', 'treasureObjectRecords') `
        -outputs @('raftObjectSource') `
        -functionInputs @('New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Resolve-ObjectSpeed', 'Resolve-SoundConstant', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-tokay-theft' 'Ages/Import-TokayTheftData.ps1' `
        -inputs @('allTexts', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics', 'mainObjectSource', 'raftObjectSource') `
        -functionInputs @('ConvertTo-CutsceneCommandPayload', 'ConvertTo-CutsceneCommandRows', 'Read-AssemblyCutsceneCommands', 'Find-CutsceneCommandSourceLine', 'New-CutsceneCommandRow', 'Resolve-NpcAnimation', 'Resolve-OceanText', 'Resolve-ObjectSpeed', 'Resolve-SoundConstant', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-tokay-cook' 'Ages/Import-TokayCookData.ps1' `
        -inputs @('allTexts', 'allTextPositions') `
        -functionInputs @('Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-tokay-npcs' 'Ages/Import-TokayNpcData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'cutsceneCommandHeader', 'globalFlagValues') `
        -functionInputs @('Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows', 'New-CutsceneCommandRow', 'Resolve-NpcAnimation', 'Resolve-ObjectSpeed', 'Resolve-OceanText', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'interaction-script-yields' 'Ages/Import-InteractionScriptYieldsData.ps1' `
        -inputs @('soundIds') `
        -functionInputs @('Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-shooting-gallery' 'Ages/Import-ShootingGalleryData.ps1' `
        -inputs @('allTexts', 'gfxNames', 'interactionGraphics', 'mainObjectSource', 'treasureIds') `
        -functionInputs @('ConvertTo-CutsceneCommandPayload', 'Find-CutsceneCommandSourceLine', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-companions' 'Ages/Import-CompanionData.ps1' `
        -inputs @('agesSymbols', 'allTextFallthroughIds', 'allTexts', 'cutsceneCommandHeader', 'gfxNames', 'globalFlagValues', 'interactionGraphics', 'mainObjectSource') `
        -functionInputs @('ConvertTo-CutsceneCommandPayload', 'ConvertTo-CutsceneCommandRows', 'Get-AssemblySourceLine', 'New-CutsceneCommandRow', 'Read-AssemblyCutsceneCommands', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-carpenters' 'Ages/Import-CarpenterData.ps1' `
        -inputs @('allTexts', 'allTextFallthroughIds', 'globalFlagValues') `
        -functionInputs @('New-CutsceneCommandRow', 'Resolve-NpcAnimation', 'Resolve-ObjectSpeed', 'Resolve-SoundConstant', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-mamamu' 'Ages/Import-MamamuData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'globalFlagValues', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics') `
        -functionInputs @('Read-AssemblyCutsceneCommands', 'New-CutsceneCommandRow', 'Resolve-NpcAnimation', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-forest-fairy-secret' 'Ages/Import-ForestFairySecretData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'cutsceneCommandHeader', 'globalFlagValues') `
        -functionInputs @('Read-AssemblyCutsceneCommands', 'New-CutsceneCommandRow', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-plen' 'Ages/Import-PlenData.ps1' `
        -inputs @('allTexts', 'globalFlagValues') `
        -functionInputs @('New-CutsceneCommandRow', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-symmetry' 'Ages/Import-SymmetryData.ps1' `
        -inputs @('allTexts', 'gfxNames', 'globalFlagValues', 'interactionGraphics', 'makuStopSound', 'soundIds', 'treasureObjectRecords') `
        -functionInputs @('New-CutsceneCommandRow', 'Resolve-CutscenePredicateOpcode', 'Resolve-NpcAnimation', 'Resolve-ObjectSpeed', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-patch' 'Ages/Import-PatchData.ps1' `
        -inputs @('allTexts', 'gfxNames', 'globalFlagValues', 'interactionGraphics', 'soundIds', 'treasureObjectRecords') `
        -functionInputs @('New-CutsceneCommandRow', 'Resolve-NpcAnimation', 'Resolve-ObjectSpeed', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-bomb-upgrade-fairy' 'Ages/Import-BombUpgradeFairyData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'gfxNames', 'globalFlagValues', 'interactionGraphics', 'soundIds') `
        -functionInputs @('New-CutsceneCommandRow', 'Resolve-NpcAnimation', 'Read-PaletteBytes', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-defeated-moblin' 'Ages/Import-DefeatedMoblin.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'gfxNames', 'interactionGraphics', 'treasureIds', 'mainObjectSource') `
        -functionInputs @('Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows', 'Resolve-NpcAnimation', 'Resolve-ObjectSpeed', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'cutscene-validation' 'Ages/Validate-CutsceneData.ps1' `
        -inputs @('cutsceneCommandSchemas', 'generatedCutsceneCommandStreams') `
        -functionInputs @('Test-GeneratedCutsceneCommandStreams')
    New-ImportStageContract 'object-streams' 'Shared/Import-ObjectStreams.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'enemies' 'Ages/Import-EnemyData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'allTextFallthroughIds', 'gfxNames', 'paletteHeaderSource') `
        -outputs @(
            'commonEnemyRows', 'enemyBehaviorRows', 'octorokDefinitionRows', 'partAnimationSource', 'partDataSource') `
        -functionInputs @('Read-PaletteBytes', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted') `
        -functionOutputs @(
            'Copy-EnemySprite', 'Get-EnemyDefinition', 'Get-EnemySpriteSourceGrayscaleInverted', 'Resolve-Oam')
    New-ImportStageContract 'volcano' 'Ages/Import-VolcanoData.ps1' `
        -inputs @('mainObjectLines', 'globalFlagValues', 'soundIds') `
        -functionInputs @('Copy-EnemySprite', 'Resolve-Oam')
    New-ImportStageContract 'falling-boulders' 'Ages/Import-FallingBoulderData.ps1' `
        -inputs @('gfxNames') `
        -functionInputs @('Copy-EnemySprite', 'Get-EnemySpriteSourceGrayscaleInverted', 'Resolve-Oam')
    New-ImportStageContract 'seed-tree-refills' 'Ages/Import-SeedTreeData.ps1'
    New-ImportStageContract 'spirits-grave' 'Ages/Import-SpiritsGrave.ps1' `
        -inputs @(
            'allTexts', 'gfxNames', 'interactionAnimationSource',
            'interactionGraphics', 'mainObjectSource', 'npcAnimationTables',
            'npcOamBlocks', 'npcOamPointerTables', 'paletteHeaderSource',
            'partAnimationSource') `
        -functionInputs @(
            'Copy-EnemySprite', 'Get-AssemblyLabelBody', 'Get-EnemyDefinition',
            'Get-EnemySpriteSourceGrayscaleInverted', 'Read-PaletteBytes', 'Resolve-Oam')
    New-ImportStageContract 'wing-dungeon' 'Ages/Import-WingDungeon.ps1' `
        -inputs @('allTexts', 'mainObjectSource')
    New-ImportStageContract 'skull-dungeon' 'Ages/Import-SkullDungeon.ps1' `
        -inputs @('mainObjectSource', 'allTexts', 'allTextPositions')
    New-ImportStageContract 'crown-dungeon' 'Ages/Import-CrownDungeon.ps1' `
        -inputs @('allTexts', 'allTextPositions')
    New-ImportStageContract 'mermaid-dungeon' 'Ages/Import-MermaidDungeon.ps1' `
        -inputs @('allTexts', 'allTextPositions')
    New-ImportStageContract 'jabu-dungeon' 'Ages/Import-JabuDungeon.ps1' `
        -inputs @('allTexts', 'allTextPositions')
    New-ImportStageContract 'ancient-tomb' 'Ages/Import-AncientTomb.ps1' `
        -inputs @('allTexts', 'allTextPositions')
    New-ImportStageContract 'heros-cave' 'Ages/Import-HerosCave.ps1'
    New-ImportStageContract 'shared-interactions' 'Ages/Import-SharedInteractions.ps1' `
        -inputs @('soundIds', 'gfxNames', 'interactionGraphics', 'paletteHeaderSource', 'allTexts', 'allTextPositions') `
        -functionInputs @('Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows', 'Write-CutsceneGeneratedTable',
            'Resolve-NpcAnimation', 'Copy-EnemySprite', 'Get-EnemySpriteSourceGrayscaleInverted', 'Read-PaletteBytes')
    New-ImportStageContract 'monkeys' 'Ages/Import-Monkeys.ps1' `
        -inputs @('gfxNames', 'allTexts') `
        -functionInputs @('Resolve-InteractionGraphics', 'Resolve-NpcAnimation', 'Copy-EnemySprite',
            'Read-AssemblyCutsceneCommands', 'ConvertTo-NpcProgramRows', 'Write-CutsceneGeneratedTable', 'Resolve-OceanText')
    New-ImportStageContract 'farore-memory' 'Ages/Import-FaroreMemory.ps1' `
        -inputs @('gfxNames', 'allTexts', 'globalFlagValues') `
        -functionInputs @('Read-AssemblyNpcProgramRows', 'ConvertTo-NpcProgramRows', 'Write-CutsceneGeneratedTable',
            'Resolve-OceanText', 'Resolve-InteractionGraphics', 'Resolve-NpcAnimation', 'Copy-EnemySprite', 'Copy-GeneratedFile', 'Read-PaletteBytes')
    New-ImportStageContract 'octogon-effects' 'Ages/Import-OctogonEffects.ps1' `
        -inputs @('gfxNames','interactionGraphics') `
        -functionInputs @('Resolve-NpcAnimation','Copy-EnemySprite','Get-EnemySpriteSourceGrayscaleInverted')
    New-ImportStageContract 'pushblock-synchronizer' 'Ages/Import-PushblockSynchronizer.ps1'
    New-ImportStageContract 'puzzle-trap-reset' 'Ages/Import-PuzzleTrapReset.ps1'
    New-ImportStageContract 'link-squish' 'Shared/Import-LinkSquish.ps1' `
        -functionInputs @('Read-HexBytes')
    New-ImportStageContract 'static-dungeon-objects' 'Shared/Import-StaticDungeonObjects.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes')
    New-ImportStageContract 'part-switch' 'Ages/Import-PartSwitch.ps1'
    New-ImportStageContract 'seed-shooter-eye-statue' 'Ages/Import-SeedShooterEyeStatue.ps1'
    New-ImportStageContract 'armos-warrior' 'Ages/Import-ArmosWarrior.ps1' `
        -inputs @('allTexts', 'allTextPositions')
    New-ImportStageContract 'eyesoar' 'Ages/Import-Eyesoar.ps1'
    New-ImportStageContract 'king-moblin' 'Ages/Import-KingMoblin.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'gfxNames', 'globalFlagValues') `
        -functionInputs @('Get-EnemyDefinition', 'Copy-EnemySprite', 'Read-PaletteBytes')
    New-ImportStageContract 'palace-possession' 'Ages/Import-PalacePossession.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'allTextFallthroughIds', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics', 'soundIds') `
        -functionInputs @('Get-EnemyDefinition', 'Copy-EnemySprite', 'Read-PaletteBytes', 'Resolve-NpcAnimation', 'Resolve-PalaceText', 'Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows')
    New-ImportStageContract 'nayru-rescue-warp' 'Ages/Import-NayruRescueWarp.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'allTextFallthroughIds', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics', 'soundIds') `
        -functionInputs @('Copy-EnemySprite', 'Resolve-NpcAnimation', 'Resolve-InteractionGraphics', 'Resolve-PalaceText', 'Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows')
    New-ImportStageContract 'maku-seed' 'Ages/Import-MakuSeedData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'allTextFallthroughIds', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics', 'soundIds') `
        -functionInputs @('Copy-EnemySprite', 'Resolve-NpcAnimation', 'Resolve-InteractionGraphics', 'Resolve-PalaceText', 'Read-PaletteBytes', `
            'Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows', 'New-CutsceneCommandRow')
    New-ImportStageContract 'navigation' 'Ages/Import-WorldNavigation.ps1'
    New-ImportStageContract 'room-of-rites' 'Ages/Import-RoomOfRites.ps1' `
        -inputs @('gfxNames','interactionGraphics') `
        -functionInputs @('Copy-EnemySprite','Resolve-NpcAnimation','Get-EnemySpriteSourceGrayscaleInverted','Read-PaletteBytes')
    New-ImportStageContract 'black-tower-seed' 'Ages/Import-BlackTowerSeed.ps1' `
        -inputs @('gfxNames', 'interactionGraphics') `
        -functionInputs @('Copy-EnemySprite', 'Resolve-NpcAnimation', 'Read-PaletteBytes')
    New-ImportStageContract 'black-tower-confrontation' 'Ages/Import-BlackTowerConfrontation.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics', 'musicConstantSource') `
        -functionInputs @('Copy-EnemySprite', 'Resolve-NpcAnimation', 'Resolve-SoundConstant', 'Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows')
    New-ImportStageContract 'black-tower-flames' 'Ages/Import-BlackTowerFlames.ps1' `
        -functionInputs @('Copy-EnemySprite', 'Get-EnemySpriteSourceGrayscaleInverted', 'Resolve-Oam')
    New-ImportStageContract 'placed-parts' 'Ages/Import-PlacedParts.ps1' `
        -inputs @('gfxNames') `
        -functionInputs @('Copy-EnemySprite', 'Get-EnemySpriteSourceGrayscaleInverted', 'Resolve-Oam')
    New-ImportStageContract 'black-tower-possession' 'Ages/Import-BlackTowerPossession.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics') `
        -functionInputs @('Copy-EnemySprite', 'Resolve-NpcAnimation', 'Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows')
    New-ImportStageContract 'veran-fairy' 'Ages/Import-VeranFairy.ps1' `
        -inputs @('allTexts','allTextPositions','allTextFallthroughIds','gfxNames') `
        -functionInputs @('Get-EnemyDefinition','Copy-EnemySprite','Read-PaletteBytes','Resolve-PalaceText')
    New-ImportStageContract 'black-tower-escape-attempt' 'Ages/Import-BlackTowerEscapeAttempt.ps1' `
        -inputs @('gfxNames','interactionGraphics') `
        -functionInputs @('Copy-EnemySprite','Resolve-NpcAnimation')
    New-ImportStageContract 'veran-face' 'Ages/Import-VeranFace.ps1' `
        -inputs @('allTexts','allTextPositions','allTextFallthroughIds','cutsceneCommandHeader','musicConstantSource') `
        -functionInputs @('Read-AssemblyCutsceneCommands','ConvertTo-CutsceneCommandRows','Read-PaletteBytes','Resolve-PalaceText','Resolve-SoundConstant')
    New-ImportStageContract 'black-tower-ending' 'Ages/Import-BlackTowerEnding.ps1' `
        -inputs @('allTexts','allTextPositions','allTextFallthroughIds','gfxNames','interactionGraphics','soundIds') `
        -functionInputs @('Read-AssemblyMacroInvocations','Read-AssemblyDataDirectives','Copy-EnemySprite','Resolve-NpcAnimation','Resolve-InteractionGraphics','Resolve-PalaceText','Read-AssemblyCutsceneCommands','ConvertTo-CutsceneCommandRows')
    New-ImportStageContract 'veran-final' 'Ages/Import-VeranFinal.ps1' `
        -inputs @('allTexts','allTextPositions','allTextFallthroughIds','gfxNames') `
        -functionInputs @('Get-EnemyDefinition','Copy-EnemySprite','Read-PaletteBytes','Resolve-PalaceText')
    New-ImportStageContract 'twinrova' 'Ages/Import-Twinrova.ps1' `
        -inputs @('allTexts','allTextPositions','allTextFallthroughIds','gfxNames','interactionGraphics') `
        -functionInputs @('Get-EnemyDefinition','Copy-EnemySprite','Read-PaletteBytes','Resolve-PalaceText','Resolve-NpcAnimation','Get-EnemySpriteSourceGrayscaleInverted')
    New-ImportStageContract 'ganon' 'Ages/Import-Ganon.ps1' `
        -inputs @('allTexts','allTextPositions','allTextFallthroughIds','gfxNames') `
        -functionInputs @('Get-EnemyDefinition','Copy-EnemySprite','Read-PaletteBytes','Resolve-PalaceText','Get-EnemySpriteSourceGrayscaleInverted')
    New-ImportStageContract 'ending-screens' 'Ages/Import-EndingScreens.ps1' `
        -inputs @('allTexts','allTextPositions','allTextFallthroughIds') `
        -functionInputs @('Read-PaletteBytes','Resolve-PalaceText','Resolve-NpcAnimation')
    New-ImportStageContract 'pirate-ship' 'Ages/Import-PirateShip.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'cutsceneCommandHeader', 'gfxNames', 'interactionGraphics', 'treasureObjectRecords', 'globalFlagValues') `
        -functionInputs @('Resolve-NpcAnimation', 'Resolve-OceanText', 'Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows')
    New-ImportStageContract 'audio' 'Ages/Import-AudioData.ps1' `
        -inputs @('globalFlagValues')
    New-ImportStageContract 'inventory-icons' 'Ages/Import-InventoryIcons.ps1' `
        -functionInputs @('Expand-TransitionGraphics')
    New-ImportStageContract 'game-select' 'Seasons/Import-PreviewAssets.ps1' `
        -functionInputs @('Read-PaletteBytes', 'Get-ImportSpriteSourceGrayscaleInverted')
    New-ImportStageContract 'background-animations' 'Shared/Import-BackgroundAnimations.ps1' -inputs @('seasonsRomBytes', 'seasonsSymbols')
    New-ImportStageContract 'seasons-dialogue' 'Seasons/Import-Dialogue.ps1' `
        -outputs @('seasonOpeningTexts', 'seasonInventoryTexts', 'seasonMapTexts', 'seasonTreasureTexts', 'seasonTileInteractionTexts', 'seasonFluteTexts', 'seasonNpcTexts') `
        -functionInputs @('Normalize-DialogueText')
    New-ImportStageContract 'seasons-opening' 'Seasons/Import-Opening.ps1' `
        -inputs @('seasonsRomBytes', 'seasonsSymbols', 'seasonOpeningTexts') `
        -functionInputs @('Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Read-PaletteBytes', 'Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Read-IntroOamParts', 'Format-NpcAnimationFrame', 'Join-NpcAnimationFrames', 'Get-ImportSpriteSourceGrayscaleInverted')
    New-ImportStageContract 'seasons-frontend' 'Seasons/Import-Frontend.ps1' `
        -inputs @('seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-AssemblyCutsceneCommands', 'ConvertTo-CutsceneCommandRows', 'Get-MenuLocalData', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Read-PaletteBytes')
    New-ImportStageContract 'seed-trees' 'Shared/Import-SeedTrees.ps1' `
        -inputs @('allTexts', 'seasonNpcTexts', 'agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Resolve-Oam', 'Find-ImportSpriteSource')
    New-ImportStageContract 'gasha' 'Shared/Import-GashaData.ps1' `
        -inputs @('allTexts', 'seasonNpcTexts', 'agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Find-ImportSpriteSource', 'Format-NpcAnimationFrame', 'Join-NpcAnimationFrames')
    New-ImportStageContract 'maple' 'Shared/Import-MapleData.ps1' `
        -inputs @('allTexts', 'gfxNames', 'interactionGraphics', 'seasonNpcTexts', 'agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Get-AssemblyLabelBody', 'Resolve-NpcAnimation', 'Resolve-Oam', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Find-ImportSpriteSource')
    New-ImportStageContract 'seasons-treasure-catalog' 'Seasons/Import-TreasureCatalog.ps1' `
        -inputs @('seasonsSymbols', 'seasonsRomBytes', 'seasonTreasureTexts') `
        -outputs @('seasonTreasureObjectRecords') `
        -functionInputs @('Read-TreasureObjectCatalog', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'seasons-talk-npcs' 'Seasons/Import-TalkNpcs.ps1' `
        -inputs @('familyPlacements', 'seasonsRomBytes', 'seasonsSymbols', 'seasonsGlobalFlagValues', 'treasureIds', 'seasonTreasureObjectRecords', 'seasonNpcTexts', 'cutsceneCommandHeader') `
        -functionInputs @('Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Read-IntroOamParts', 'Format-NpcAnimationFrame', 'Join-NpcAnimationFrames', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted', 'Read-AssemblyNpcProgramRows', 'ConvertTo-NpcProgramRows', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'family-scripts' 'Shared/Import-FamilyScriptData.ps1' `
        -inputs @('allTexts', 'allTextPositions', 'allTextFallthroughIds', 'treasureIds', 'seasonNpcTexts', 'cutsceneCommandHeader') `
        -functionInputs @('ConvertTo-NpcProgramRows', 'Write-CutsceneGeneratedTable', 'Read-AssemblyCutsceneCommands', 'Read-ImportText', 'Resolve-OceanText', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Read-IntroOamParts', 'Format-NpcAnimationFrame', 'Join-NpcAnimationFrames')
    New-ImportStageContract 'seasons-room-runtime' 'Seasons/Import-RoomRuntime.ps1' `
        -inputs @('seasonsRomBytes', 'seasonsSymbols', 'seasonTreasureTexts')
    New-ImportStageContract 'seasons-rod' 'Seasons/Import-RodOfSeasons.ps1' `
        -inputs @('seasonsRomBytes', 'seasonsSymbols', 'seasonsGlobalFlagValues', 'treasureIds', 'seasonNpcTexts', 'seasonTreasureTexts', 'cutsceneCommandHeader') `
        -functionInputs @('Read-AssemblyNpcProgramRows', 'ConvertTo-NpcProgramRows', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'vasu-shop' 'Shared/Import-VasuShop.ps1' `
        -inputs @('allTexts', 'seasonNpcTexts', 'agesSymbols', 'seasonsSymbols') `
        -functionInputs @('Resolve-NpcAnimation', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Read-IntroOamParts', 'Format-NpcAnimationFrame', 'Join-NpcAnimationFrames')
    New-ImportStageContract 'seasons-ring-secrets' 'Seasons/Import-RingSecrets.ps1' `
        -inputs @('seasonsRomBytes', 'seasonsSymbols')
    New-ImportStageContract 'common-engine' 'Shared/Import-CommonEngineData.ps1' -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'enemyBehaviorRows')
    New-ImportStageContract 'wram-fields' 'Shared/Import-WramFields.ps1' -inputs @('agesSymbols', 'seasonsSymbols')
    New-ImportStageContract 'maple-admission' 'Shared/Import-MapleAdmission.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'remembered-companion-initialization' 'Shared/Import-RememberedCompanionInitialization.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'death-respawn' 'Shared/Import-DeathRespawnData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'continuousRespawnRows') `
        -functionInputs @('Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'simple-scripts' 'Shared/Import-SimpleScripts.ps1' -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes')
    New-ImportStageContract 'inventory-presentation' 'Shared/Import-InventoryPresentation.ps1' -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionOutputs @('Read-MenuRomBytes', 'Add-MenuRomOam')
    New-ImportStageContract 'minecart-native' 'Shared/Import-MinecartData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-AssemblyConstants', 'Read-AssemblyMacroInvocations', 'Read-AssemblyDwTables', 'Read-MenuRomBytes', 'Find-ImportSpriteSource')
    New-ImportStageContract 'dungeon-switches' 'Shared/Import-DungeonSwitches.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-AssemblyConstants', 'Read-MenuRomBytes')
    New-ImportStageContract 'status-bar' 'Shared/Import-StatusBarData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'companion-mechanics' 'Shared/Import-CompanionMechanics.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'dungeon-layouts' 'Shared/Import-DungeonLayouts.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'common-enemy-behavior' 'Shared/Import-CommonEnemyBehavior.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'ghini-data' 'Shared/Import-GhiniData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'gel-zol-data' 'Shared/Import-GelZolData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'dungeon-puzzles' 'Shared/Import-DungeonPuzzles.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Read-AssemblyCutsceneCommands', 'Read-AssemblyMacroInvocations', 'ConvertTo-CutsceneCommandRows', 'Write-CutsceneGeneratedTable')
    New-ImportStageContract 'seasons-heros-cave' 'Seasons/Import-HerosCave.ps1' `
        -inputs @('seasonsSymbols', 'seasonsRomBytes', 'seasonTreasureTexts', 'seasonMapTexts') `
        -functionInputs @('Read-MenuRomBytes', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted')
    New-ImportStageContract 'seasons-dungeon-entrances' 'Seasons/Import-DungeonEntrances.ps1' `
        -inputs @('seasonsRomBytes', 'seasonsSymbols', 'seasonMapTexts') `
        -functionInputs @('Read-MenuRomBytes', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Find-ImportSpriteSource')
    New-ImportStageContract 'treasure-collection' 'Shared/Import-TreasureCollection.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -outputs @('rupeeValuesByGame') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'treasure-visuals' 'Shared/Import-TreasureVisuals.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'treasureObjectRecords', 'seasonTreasureObjectRecords') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Format-NpcAnimationFrame', 'Join-NpcAnimationFrames', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted')
    New-ImportStageContract 'tile-interactions' 'Shared/Import-TileInteractions.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'allTexts', 'treasureObjectRecords', 'seasonTileInteractionTexts', 'seasonTreasureObjectRecords', 'rupeeValuesByGame') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'parent-item-usage' 'Shared/Import-ParentItemUsage.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'link-items' 'Shared/Import-LinkItemData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'soundIds', 'allTexts', 'seasonFluteTexts') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'transformed-link' 'Shared/Import-TransformedLink.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'swimming' 'Shared/Import-SwimmingData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'common-effects' 'Shared/Import-CommonEffects.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'soundIds') `
        -functionInputs @('Read-MenuRomBytes', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Format-NpcAnimationFrame', 'Join-NpcAnimationFrames')
    New-ImportStageContract 'map-presentation' 'Shared/Import-MapPresentation.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Add-MenuRomOam', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'map-assets' 'Shared/Import-MapAssets.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'seasonMapTexts') `
        -functionInputs @('Read-MenuRomBytes', 'Expand-TransitionGraphics')
    New-ImportStageContract 'inventory-assets' 'Shared/Import-InventoryAssets.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'allTexts', 'seasonInventoryTexts') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'tile-properties' 'Shared/Import-TileProperties.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionOutputs @('Read-CollisionTableStreams')
    New-ImportStageContract 'enemy-placement' 'Shared/Import-EnemyPlacementData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-CollisionTableStreams')
    New-ImportStageContract 'tile-push-data' 'Shared/Import-TilePushData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-CollisionTableStreams', 'Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'tile-contact-data' 'Shared/Import-TileContactData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'allTexts', 'allTextFallthroughIds', 'seasonTileInteractionTexts', 'soundIds') `
        -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'overworld-keyholes' 'Shared/Import-OverworldKeyholes.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'allTexts', 'seasonTileInteractionTexts') `
        -functionInputs @('Read-MenuRomBytes', 'Read-CollisionTableStreams', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Format-NpcAnimationFrame', 'Join-NpcAnimationFrames')
    New-ImportStageContract 'room-shop-data' 'Shared/Import-RoomShopData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'standard-tile-substitutions' 'Shared/Import-StandardTileSubstitutions.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'terrain' 'Shared/Import-TerrainData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'soundIds') `
        -functionInputs @('Read-CollisionTableStreams', 'Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'warps' 'Shared/Import-Warps.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-CollisionTableStreams', 'Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'room-info' 'Shared/Import-RoomInfo.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource')
    New-ImportStageContract 'item-drops' 'Shared/Import-ItemDrops.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Read-CollisionTableStreams', 'Find-ImportSpriteSource')
    New-ImportStageContract 'seasons-enemy-catalog' 'Seasons/Import-EnemyCatalog.ps1' `
        -inputs @('seasonsRomBytes', 'seasonsSymbols') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'object-collisions' 'Shared/Import-ObjectCollisions.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'common-enemy-data' 'Shared/Import-CommonEnemyData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource') `
        -functionOutputs @('Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'companion-visuals' 'Shared/Import-CompanionVisuals.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Read-NativeObjectPointerLabels')
    New-ImportStageContract 'enemy-definitions' 'Shared/Import-EnemyDefinitions.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'commonEnemyRows', 'allTexts', 'seasonNpcTexts') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'seasons-poison-moth' 'Seasons/Import-PoisonMoth.ps1' `
        -inputs @('seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'seasons-dodongo' 'Seasons/Import-Dodongo.ps1' `
        -inputs @('seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'seasons-facade' 'Seasons/Import-Facade.ps1' `
        -inputs @('seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'volcano-rocks' 'Shared/Import-VolcanoRocks.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'owl-statues' 'Shared/Import-OwlStatues.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'allTexts', 'seasonNpcTexts') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'spiked-beetle' 'Shared/Import-SpikedBeetle.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'pincer' 'Shared/Import-Pincer.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'tektites-and-flowers' 'Shared/Import-TektitesAndFlowers.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'like-like-data' 'Shared/Import-LikeLikeData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'allTexts', 'seasonNpcTexts') `
        -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'buzzblob-data' 'Shared/Import-BuzzBlobData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'allTexts', 'seasonNpcTexts') `
        -functionInputs @('Read-MenuRomBytes', 'Read-PaletteBytes')
    New-ImportStageContract 'business-scrubs' 'Shared/Import-BusinessScrubs.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'allTexts', 'seasonNpcTexts') `
        -functionInputs @('Read-MenuRomBytes', 'Read-InteractionPresentation', 'Resolve-InteractionPresentation', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted')
    New-ImportStageContract 'moving-platforms' 'Shared/Import-MovingPlatforms.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'dungeon-rollers' 'Shared/Import-DungeonRollers.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'moblin-trap-data' 'Shared/Import-MoblinTrapData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'boss-death-data' 'Shared/Import-BossDeathData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'floormaster-data' 'Shared/Import-FloormasterData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes')
    New-ImportStageContract 'aquamentus' 'Seasons/Import-Aquamentus.ps1' `
        -inputs @('seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'root-dungeon-essence' 'Seasons/Import-RootDungeonEssence.ps1' `
        -inputs @('seasonsSymbols', 'seasonsRomBytes', 'seasonNpcTexts', 'cutsceneCommandSchemas') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation', 'Read-AssemblyCutsceneCommands', 'New-CutsceneCommandRow', 'ConvertTo-CutsceneCommandPayload', 'Test-GeneratedCutsceneCommandStreams')
    New-ImportStageContract 'brother-goriyas' 'Seasons/Import-BrotherGoriyas.ps1' `
        -inputs @('seasonsSymbols', 'seasonsRomBytes', 'seasonNpcTexts') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'digging-enemy-data' 'Shared/Import-DiggingEnemyData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'beamos-data' 'Shared/Import-BeamosData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'octorok-data' 'Shared/Import-OctorokData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'octorokDefinitionRows') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'archer-data' 'Shared/Import-ArcherData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Read-NativeObjectPointerLabels', 'Read-NativeEnemyAnimation')
    New-ImportStageContract 'carried-objects' 'Shared/Import-CarriedObjects.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'bombs' 'Shared/Import-Bombs.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'soundIds') `
        -functionInputs @('Read-MenuRomBytes', 'Read-NativeObjectPointerLabels', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource')
    New-ImportStageContract 'seeds' 'Shared/Import-Seeds.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'soundIds') `
        -functionInputs @('Read-MenuRomBytes', 'Read-NativeObjectPointerLabels', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource') `
        -functionOutputs @('Read-NativeItemAnimation')
    New-ImportStageContract 'boomerang' 'Shared/Import-Boomerang.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'soundIds') `
        -functionInputs @('Read-MenuRomBytes', 'Read-NativeObjectPointerLabels', 'Read-NativeItemAnimation', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'seasons-temple-orb' 'Seasons/Import-TempleOrb.ps1' `
        -inputs @('seasonsSymbols','seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes','Read-NativeObjectPointerLabels','Read-NativeEnemyAnimation','Start-AssemblySourceHost','Invoke-AssemblySourceHost','Find-ImportSpriteSource','Get-ImportSpriteSourceGrayscaleInverted')
    New-ImportStageContract 'ricky-data' 'Shared/Import-RickyData.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Read-NativeObjectPointerLabels', 'Read-NativeItemAnimation', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'bombchus' 'Shared/Import-Bombchus.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Read-NativeObjectPointerLabels', 'Read-NativeItemAnimation', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'bracelet' 'Shared/Import-Bracelet.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Read-MenuRomBytes', 'Start-AssemblySourceHost', 'Invoke-AssemblySourceHost')
    New-ImportStageContract 'screen-transition-palettes' 'Shared/Import-ScreenTransitionPalettes.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes', 'globalFlagValues')
    New-ImportStageContract 'screen-transition-graphics' 'Shared/Import-ScreenTransitionGraphics.ps1' `
        -inputs @('agesSymbols', 'seasonsSymbols', 'seasonsRomBytes') `
        -functionInputs @('Expand-TransitionGraphics')
    New-ImportStageContract 'cpu-graphics' 'Shared/Import-CpuGraphics.ps1' -inputs @('assemblySourceHost') -functionInputs @('Invoke-AssemblySourceHost')
    New-ImportStageContract 'manifest' 'Shared/Write-GeneratedTableManifest.ps1' -inputs @('assemblySourceHost') -functionInputs @('Invoke-AssemblySourceHost')
)

$commonStageInputs = @('destination', 'previewDestination', 'Disassembly', 'romBytes')
$commonStageFunctionInputs = @(
    'Read-NativePlacementRows',
    'Resolve-DialogueText',
    'Convert-AssemblyInteger', 'Convert-AssemblyOamCell', 'Copy-GeneratedAsset', 'Copy-GeneratedFile', 'Get-AssemblyLabelBody',
    'Find-AssemblySourceLine', 'Read-AssemblyNodeRange',
    'Read-AssemblyAnimationDefinitions', 'Read-AssemblyConstants',
    'Read-AssemblyDataDirectives',
    'Read-AssemblyDwTables', 'Read-AssemblyLabelBlock',
    'Read-AssemblyLabelNodes', 'Read-AssemblyLabels',
    'Read-AssemblyMacroInvocations', 'Read-AssemblyNodes',
    'Read-AssemblyInstructions', 'Read-AssemblyLiteralValues',
    'Read-ImportLines', 'Read-ImportText', 'Select-CleanUsAssemblyLines',
    'Resolve-AssemblySourceTextPath', 'Write-GeneratedBytes', 'Write-GeneratedGrayscalePng',
    'Write-GeneratedTable', 'Write-GeneratedBatch')
. (Join-Path $importModuleRoot 'Shared/Invoke-ImportStage.ps1')

$importSucceeded = $false
$assemblySourceStats = ''
$assemblySourceHost = $null
$importCacheReused = $false
$importValues = @{
    seasonsRomBytes = $seasonsRomBytes
    importRoot = $importRoot
    Disassembly = $Disassembly
    Rom = $Rom
    OutputDirectory = $OutputDirectory
    SkipBuild = $SkipBuild
    assemblySymbols = $assemblySymbols
}
$importFunctions = @{}
$stageModules = [Collections.Generic.List[Management.Automation.PSModuleInfo]]::new()
$initializeContract = New-ImportStageContract 'initialize' 'Shared/Initialize-Import.ps1' `
    -inputs @('importRoot', 'Disassembly', 'Rom', 'OutputDirectory', 'SkipBuild', 'assemblySymbols') `
    -outputs @('assetRoot', 'destination', 'previewDestination', 'romBytes', 'hash', 'assemblySourceHost', 'workspace', 'cutsceneVocabularyRows') `
    -functionOutputs (@($commonStageFunctionInputs) + @('Start-AssemblySourceHost', 'Invoke-AssemblySourceHost', 'Find-ImportSpriteSource', 'Get-ImportSpriteSourceGrayscaleInverted'))
try {
    $parallelStages = 0
    foreach ($contract in @($initializeContract) + @($stageContracts)) {
        if ($parallelStages -and $contract.Name -notin @('cpu-graphics','manifest')) { continue }
        $arguments = @{
            Contract = $contract
            StageRoot = $importModuleRoot
            Values = $importValues
            Functions = $importFunctions
        }
        if ($contract -ne $initializeContract) {
            $arguments.CommonInputs = $commonStageInputs
            $arguments.CommonFunctions = $commonStageFunctionInputs
        }
        $stageTimer = [Diagnostics.Stopwatch]::StartNew()
        $stage = Invoke-ImportStage @arguments
        $stageTimer.Stop()
        if ($Profile) {
            Write-Host ('Import stage {0}: {1:F3}s' -f $contract.Name, $stageTimer.Elapsed.TotalSeconds)
        }
        $stageModules.Add($stage)
        foreach ($output in $stage.ExportedVariables.GetEnumerator()) {
            $importValues[$output.Key] = $output.Value.Value
        }
        foreach ($output in $stage.ExportedFunctions.GetEnumerator()) {
            $importFunctions[$output.Key] = $output.Value.ScriptBlock
        }
        if ($contract -eq $initializeContract) {
            $assemblySourceHost = $importValues.assemblySourceHost
            $cacheTimer = [Diagnostics.Stopwatch]::StartNew()
            $cacheStatus = & $importFunctions['Invoke-AssemblySourceHost'] $assemblySourceHost 'CACHE_BEGIN' (
                "$importRoot`0$Rom`0$($importValues.assetRoot)`0$(if ($Force) { '1' } else { '0' })")
            $cacheFields = $cacheStatus.Split("`t", 2)
            if ($Profile) { Write-Host ('Import cache verification: {0:F3}s' -f $cacheTimer.Elapsed.TotalSeconds) }
            if ($cacheFields[0] -eq 'HIT') {
                $importCacheReused = $true
                Write-Host "Reused unchanged import after verifying all inputs and $($cacheFields[1]) generated assets."
                break
            }
            Write-Host "Generating complete import: $($cacheFields[1])."
            if ($null -ne $importValues.workspace) {
                $importValues.agesSymbols = $importValues.workspace.ReadSymbols($agesSymbolPath)
                $importValues.seasonsSymbols = $importValues.workspace.ReadSymbols($seasonsSymbolPath)
            } else {
                $importValues.agesSymbols = Read-CompiledRomSymbols $agesSymbolPath
                $importValues.seasonsSymbols = Read-CompiledRomSymbols $seasonsSymbolPath
            }
            if ($importValues.seasonsSymbols['wLinkHealth'] -ne 0xc6a2 -or $importValues.seasonsSymbols['wGlobalFlags'] -ne 0xc6ca) {
                throw 'Seasons build symbols do not match the supported WRAM layout.'
            }
            if ($Workers -gt 1 -and $null -ne $importValues.workspace) {
                . (Join-Path $importModuleRoot 'Shared/Invoke-ParallelImport.ps1')
                $parallel = @($stageContracts | Where-Object Name -NotIn @('cpu-graphics','manifest'))
                $parallelStages = Invoke-ParallelImport $parallel $stage $importValues $Workers
                if ($parallelStages -ne $parallel.Count) {
                    throw "Parallel scheduler completed $parallelStages of $($parallel.Count) stages."
                }
            }
        }
    }
    $assemblySourceStats = & $importFunctions['Invoke-AssemblySourceHost'] `
        $assemblySourceHost 'ASSERT'
    if (-not $importCacheReused) {
        $cacheTimer = [Diagnostics.Stopwatch]::StartNew()
        [void](& $importFunctions['Invoke-AssemblySourceHost'] $assemblySourceHost 'CACHE_COMPLETE')
        if ($Profile) { Write-Host ('Import cache publication: {0:F3}s' -f $cacheTimer.Elapsed.TotalSeconds) }
    }
    $importSucceeded = $true
}
finally {
    if ($null -ne $assemblySourceHost) {
        try {
            [void](& $importFunctions['Invoke-AssemblySourceHost'] $assemblySourceHost 'QUIT')
            if (-not $assemblySourceHost.WaitForExit(5000)) {
                $assemblySourceHost.Kill()
                throw 'Importer source host did not exit after QUIT.'
            }
            if ($assemblySourceHost.ExitCode -ne 0 -and $importSucceeded) {
                throw "Importer source host exited with code " +
                    "$($assemblySourceHost.ExitCode): " +
                    $assemblySourceHost.StandardError.ReadToEnd()
            }
        }
        finally {
            $assemblySourceHost.Dispose()
        }
    }
    foreach ($stage in $stageModules) {
        Remove-Module -ModuleInfo $stage -Force
    }
}

# only the project import owns the export input. Isolated verification roots stay self-contained.
$projectAssets = [IO.Path]::GetFullPath((Join-Path $importRoot '../assets'))
if ($importValues.assetRoot.TrimEnd('/','\') -eq (Join-Path $projectAssets 'oracle')) {
    $compiler = Join-Path $importRoot 'OracleImporter/bin/Debug/net10.0/Oracles.Importer.dll'
    & dotnet $compiler offline $importValues.assetRoot $Rom $SeasonsRom (Join-Path $projectAssets 'offline.contract') `
        $Disassembly $agesSymbolPath $seasonsSymbolPath
    if ($LASTEXITCODE -ne 0) { throw 'Offline import compilation failed.' }
    # retire the generated sidecar from pre-contract installations after a successful upgrade.
    [IO.File]::Delete((Join-Path $projectAssets 'offline.recipe'))
} elseif ($RequireNative) {
    throw '-RequireNative needs the project output directory.'
}

Write-Host ('Import completed in {0:F3}s ({1}).' -f $importTimer.Elapsed.TotalSeconds,
    $(if ($importCacheReused) { 'verified cache reuse' } else { "$($stageModules.Count + $parallelStages) stages executed" }))
if ($importCacheReused) { return }
# Verification reads this completion record from each worker's own stdout.
# The requested worker count alone cannot distinguish the serial fallback.
$scheduler = if ($parallelStages -gt 0) { 'parallel' } else { 'serial' }
Write-Host "IMPORT_SCHEDULER=$scheduler"
Write-Host "Validated clean US ROM: $($importValues.hash)"
& {
    $assemblySourceParts = $assemblySourceStats.Split("`t")
    Write-Host (
    "Parsed $($assemblySourceParts[0]) assembly sources with " +
    "$($assemblySourceParts[1]) physical reads and " +
    "$($assemblySourceParts[2]) indexed label-block / " +
        "$($assemblySourceParts[3]) structured-node queries.")
}
