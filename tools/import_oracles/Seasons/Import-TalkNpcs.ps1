# native table selectors and complete reachable scripts for dialogue-only actors.
$root = Split-Path $previewDestination -Parent
# The shop's text continuation belongs only to this normalized program.
$seasonNpcTexts = $seasonNpcTexts.Clone()
# Only this stage extends animation tables through adjacent labels.
$presentation = (Read-InteractionPresentation 'seasons').Clone()
$presentation.Tables = $presentation.Tables.Clone()
$bytes = $seasonsRomBytes
$nativeConstants=@{}
foreach($table in @($seasonsGlobalFlagValues,$treasureIds)){foreach($key in $table.Keys){$nativeConstants[$key]=$table[$key]}}
# quest IDs above $41 are game-specific. Resolve script treasure operands from the selected catalog.
foreach ($label in $seasonTreasureObjectRecords.Keys) {
    if ($label -match '^TREASURE_OBJECT_(.+)_00$') {
        $nativeConstants['TREASURE_' + $Matches[1]] = $seasonTreasureObjectRecords[$label].Treasure
    }
}
if($nativeConstants['GLOBALFLAG_FINISHEDGAME'] -ne 0x28 -or $nativeConstants['GLOBALFLAG_MOBLINS_KEEP_DESTROYED'] -ne 0x16){throw 'Seasons NPC global flag layout changed.'}
function Read-NpcWord([int]$address) { return [int]$bytes[$address] -bor ([int]$bytes[$address+1] -shl 8) }
function Npc-Physical([int]$pointer,[int]$bankAddress) { return ($bankAddress -band (-bnot 0x3fff)) + ($pointer -band 0x3fff) }
function Npc-Symbol([string]$name,[int]$id){
    $bank=[int][Math]::Floor($seasonsSymbols[('interactionCode'+$id.ToString('x2'))]/0x4000)
    $key='bank:{0:x2}:{1}' -f $bank,$name
    if(!$seasonsSymbols.ContainsKey($key)){throw "Seasons NPC `$$($id.ToString('x2')): missing native label $key."}
    return [int]$seasonsSymbols[$key]
}
$scriptAddress = @{}
$scriptBankBase=$seasonsSymbols['fickleLadyScript_text1'] -band (-bnot 0x3fff)
$scriptPrefix='bank:{0:x2}:' -f ([int]($scriptBankBase/0x4000))
foreach ($name in @(($seasonsSymbols.Keys -clike ($scriptPrefix + '*')) | Sort-Object)) {
    if ($name.StartsWith($scriptPrefix)) { $scriptAddress[$seasonsSymbols[$name]] = $name.Substring($scriptPrefix.Length) }
}
$selectors = [Collections.Generic.List[string]]::new()
$selectors.Add("# id`tvariant`tstate`tscript`tsource")
$scripts = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$smelterScripts=@('zeldaScript_blessingBeforeFightingOnox','impaScript_gotMakuSeedDidntSeeZeldaKidnapped','blainoScript','blainoFightDoneScript','headSmelterAtTempleScript','headSmelterAtTempleScript_hideFromBomb','bombflower_unblockAutumnTemple')
$secretScripts=@('unluckySailorScript','dekuScrubScript_notFinishedGame','dekuScrubScript_beginningSecret','dekuScrubScript_gaveSecret','dekuScrubScript_doneSecret')
$secretScripts+=@('troyScript_beginningSecret','troyScript_beganSecret','troyScript_gameBegun','troyScript_doneSecret')
foreach($script in ($smelterScripts+$secretScripts)){[void]$scripts.Add($script)}
[void]$scripts.Add('script710b')
[void]$scripts.Add('makuTreeScript_gateHit')
[void]$scripts.Add('gnarledKeyholeScript')
foreach ($name in 'ZeldaBeingKidnappedScript','script73d8','script5fee','script7443','script7456','script7469','zeldaNPCScript_ba_subid3') {
    [void]$scripts.Add($name)
}
$fountain = Npc-Symbol 'interactionCoded8@state0' 0xd8
if ([Convert]::ToHexString($bytes[$fountain..($fountain+29)]) -notmatch '^CD....CA....3E18CD....CA....CD....CD....2E7E360121(?<script>....)CD....$' -or
    (Npc-Physical (Read-NpcWord ($fountain+25)) $scriptBankBase) -ne $seasonsSymbols['linkedGameNpcScript']) {
    throw 'linkedFountainLady.s: expected linked and Gnarled Key gates, Fairy secret $01 and linkedGameNpcScript.'
}
[void]$scripts.Add('linkedGameNpcScript')
$selectors.Add("d8`t00`t0`tlinkedGameNpcScript`tobject_code/seasons/interactions/linkedFountainLady.s")
$selectors.Add("bc`t04`t0`tlinkedGameNpcScript`tobject_code/seasons/interactions/bc_bd_be.s")
foreach ($name in 'shopkeeperScript_notOpenYet','shopkeeperScript_lynnaShopWelcome','shopkeeperScript_boughtEverything',
    'shopkeeperScript_purchaseItem','shopkeeperScript_blockLinkAccess','shopkeeperSubid2Script_stopLink') {
    [void]$scripts.Add($name)
}
foreach ($entry in @(@(0,'floodgateKeeperScript'), @(1,'floodgateSwitchScript'),
    @(2,'floodgateKeyholeScript_keyEntered'), @(4,'floodgateKeyScript_keeperNoticesKey'))) {
    [void]$scripts.Add($entry[1])
    $selectors.Add("6b`t$($entry[0].ToString('x2'))`t0`t$($entry[1])`tobject_code/seasons/interactions/miscellaneous1.s")
}
foreach($entry in @(@(0,'hollyScript_enteredNormally'), @(1,'hollyScript_enteredFromChimney'))){
    [void]$scripts.Add($entry[1])
    $selectors.Add("70`t00`t$($entry[0])`t$($entry[1])`tobject_code/seasons/interactions/holly.s:interactionCode70")
}
[void]$scripts.Add('subrosianScript_templeFallenText')
[void]$scripts.Add('rosaScript_goOnDate')
[void]$scripts.Add('rosaScript_dateEnded')
foreach($name in @('dancecLeaderScript_promptToStartDancing','danceLeaderScript_promptForTutorial',
    'danceLeaderScript_boomerang','danceLeaderScript_giveFlute','danceLeaderScript_gashaSeed',
    'danceLeaderScript_giveOreChunks','danceLeaderScript_itemGiven','danceLeaderScript_showLoadedText')){[void]$scripts.Add($name)}
function Add-NpcSelector([int]$id,[int]$variant,[int]$state,[int]$address,[string]$source) {
    $target = $scriptBankBase + ((Read-NpcWord $address) -band 0x3fff)
    if (!$scriptAddress.ContainsKey($target)) { throw "${source}: unresolved script pointer at `$$($address.ToString('x5'))." }
    $name = $scriptAddress[$target]
    [void]$scripts.Add($name)
    $selectors.Add("$($id.ToString('x2'))`t$($variant.ToString('x2'))`t$state`t$name`t$source")
}
$marketScripts = Npc-Symbol 'table_7994' 0x81
foreach ($shelf in 0..14) {
    Add-NpcSelector 0x81 $shelf 0 ($marketScripts + 2 * $shelf) 'subrosianShop.s:table_7994'
}
# the state-zero tail loads HL with the conversation pointer and jumps to interactionSetScript.
$rickyTail=(Npc-Symbol 'companionScript_subid03@state2' 0x71)-6
if($bytes[$rickyTail] -ne 0x21 -or $bytes[$rickyTail+3] -ne 0xc3){throw 'Unexpected North Horon Ricky script dispatch.'}
Add-NpcSelector 0x71 3 0 ($rickyTail+1) 'companionScripts.s:companionScript_subid03'
$departureTail=(Npc-Symbol 'companionScript_subid01' 0x71)-6
if($bytes[$departureTail] -ne 0x21 -or $bytes[$departureTail+3] -ne 0xc3){throw 'Unexpected Spool Swamp Ricky script dispatch.'}
Add-NpcSelector 0x71 0 0 ($departureTail+1) 'companionScripts.s:companionScript_subid00'
$misc = $seasonsSymbols['miscNPC_scriptTable']
$mayorTable = Npc-Physical (Read-NpcWord $misc) $misc
foreach ($subid in 0,3) {
    Add-NpcSelector 0x24 0 $subid ($mayorTable + 2 * $subid) 'miscNpcs.s:miscNPC_scriptTable@mayorsHouseScripts'
}
foreach ($id in @(0x29,0x2c,0x2d,0x33,0x36,0x37,0x38,0x39,0x3c,0x3d,0x3f)) {
    $table = Npc-Physical (Read-NpcWord ($misc+($id-0x24)*2)) $misc
    $count = if ($id -in @(0x2d,0x3c,0x3d)) {11} elseif ($id -eq 0x37) {12} elseif ($id -eq 0x33) {4} elseif ($id -in @(0x36,0x39)) {5} else {1}
    foreach ($state in 0..($count-1)) { Add-NpcSelector $id 0 $state ($table+$state*2) 'miscNpcs.s:miscNPC_scriptTable' }
}
foreach ($spec in @(
    @(0x80,0,'interactionCode80@table_7717',11),
    @(0x8a,0,'interactionCode8d@floodedHouseGirlScripts',5),
    @(0x8b,0,'interactionCode8d@masterDiversWifeScripts',5),
    @(0x42,0,'table_6d14',2),
    @(0x32,0,'interactionCode32@scriptTable',8),
    @(0x2e,0,'table_5f7e',5),
    @(0x3e,0,'table_6ac9@var03_00',11),
    @(0x3e,1,'table_6ac9@var03_01',11),
    @(0x3e,2,'table_6ac9@var03_02',11),
    @(0x3e,3,'table_6ac9@var03_03',5))) {
    $table=Npc-Symbol $spec[2] $spec[0]
    if (!$table) { throw "Missing Seasons NPC table $($spec[2])." }
    foreach($state in 0..($spec[3]-1)){Add-NpcSelector $spec[0] $spec[1] $state ($table+$state*2) $spec[2]}
}
foreach ($subid in @(@(0)+(2..0x0f)+(0x14..0x24))) {
    Add-NpcSelector 0x30 $subid 0 ((Npc-Symbol 'table_607f' 0x30)+$subid*2) 'subrosian.s:table_607f'
}
Add-NpcSelector 0x40 7 0 ((Npc-Symbol 'table_6cbf' 0x40)+14) 'piratian.s:table_6cbf'
foreach ($subid in 0x10..0x16) {
    Add-NpcSelector 0xb1 $subid 0 ((Npc-Symbol 'table_6f4b' 0xb1)+$subid*2) 'shipPiratian.s:table_6f4b'
}
foreach($spec in @(@(0xc2,'mayorsHouseGirlScript'),@(0x40,'piratianRoofScript'),@(0xa5,'dinScript_subid8Init'),@(0x4e,'troupeScript_inHoronVillage'),
    @(0x25,'mittensScript'),@(0x26,'mittensOwnerScript'),@(0x58,'guruGuruScript'))) {
    [void]$scripts.Add($spec[1]);$selectors.Add("$($spec[0].ToString('x2'))`t00`t0`t$($spec[1])`tscripts/seasons/scripts.s:$($spec[1])")
}
foreach($spec in @(@(0,'sokraScript_inVillage'),@(1,'sokraScript_easternSuburbsPortal'),@(2,'sokraScript_needSummerForD3'))){
    [void]$scripts.Add($spec[1]);$selectors.Add("27`t$($spec[0].ToString('x2'))`t0`t$($spec[1])`tscripts/seasons/scripts.s:$($spec[1])")
}
foreach($subid in 0..1){
    $name="ringHelpBookSubid${subid}Script";[void]$scripts.Add($name)
    $selectors.Add("e5`t00`t$subid`t$name`tscripts/common/commonScripts.s:$name")
}
foreach($state in 0..3){Add-NpcSelector 0x8d 0 $state ((Npc-Symbol 'interactionCode8d@masterDiverScripts' 0x8d)+$state*2) 'sunkenCityNpcs.s:masterDiverScripts'}
foreach($spec in @(@(0x2a,0,'knowItAllBirdScript'),@(0x2a,0x0b,'panickingBirdScript'),@(0xc8,0,'boomerangSubrosianScript'))){
    [void]$scripts.Add($spec[2]);$selectors.Add("$($spec[0].ToString('x2'))`t$($spec[1].ToString('x2'))`t0`t$($spec[2])`tscripts/seasons/scripts.s:$($spec[2])")
}
foreach($healed in 0..1){
    $table=$seasonsSymbols[$(if($healed){'interactionCode3b@biggoronColdHealed'}else{'interactionCode3b@biggoronColdNotHealed'})]
    if(!$table){throw 'Missing native Goron script selector.'}
    foreach($subid in 0..5){Add-NpcSelector 0x3b $subid $healed ($table+$subid*2) 'goron.s:biggoronColdNotHealed/biggoronColdHealed'}
}
foreach($subid in @(0,1,2,4)){Add-NpcSelector 0xb8 $subid 0 ((Npc-Symbol 'table_7432' 0xb8)+$subid*2) 'ambi.s:table_7432'}
foreach($state in @((0..7)+@(11,12))){Add-NpcSelector 0x9d 0 $state ((Npc-Symbol 'table_5ec8' 0x9d)+$state*2) 'impa.s:table_5ec8'}
foreach ($subid in 7,9) {
    Add-NpcSelector 0x44 $subid 0 ((Npc-Symbol 'table_6ea3' 0x44)+$subid*2) 'zelda.s:table_6ea3'
}
Add-NpcSelector 0x9d 2 0 ((Npc-Symbol 'table_5ec8' 0x9d)+8*2) 'impa.s:table_5ec8'
foreach ($id in 0xbc..0xbe) {
    $label = $id.ToString('x2') + 'Scripts'
    $address = Npc-Symbol $label $id
    foreach ($subid in 1..2) {
        Add-NpcSelector $id $subid 0 ($address+2*$subid) "bc_bd_be.s:$label"
    }
}
$oldManScripts = Npc-Symbol 'table_587b' 0x99
foreach ($subid in 0..7) {
    Add-NpcSelector 0x99 $subid 0 ($oldManScripts + 2 * $subid) 'oldManWithRupees.s:table_587b'
}
foreach($step in 0..5){Add-NpcSelector 0x6c 1 $step ((Npc-Symbol 'table_6931' 0x6c)+$step*2) 'subrosiansHiding.s:table_6931'}
Write-GeneratedTable((Join-Path $root 'npcs/selectors.tsv'),$selectors)

# the eight native conditional families contain stage+1 bytes terminated by zero.
$visibility=[Collections.Generic.List[string]]::new();$visibility.Add("# id`tsubid`tvar03`talternative`tkind`tgroup`troom`tvalue`texpected-set`tsource")
function Add-NpcVisibility([int]$id,[int]$subid,[int]$alternative,[string[]]$conditions,[string]$source='object_code/seasons/interactions'){
    foreach($condition in $conditions){
        $fields=$condition.Split('/')
        if($fields.Count -ne 5){throw "Invalid NPC visibility condition $condition."}
        $visibility.Add("$($id.ToString('x2'))`t$($subid.ToString('x2'))`t*`t$alternative`t$($fields -join "`t")`t$source")
    }
}
foreach($family in 0..7){
    $base=$seasonsSymbols['conditionalHoronNPCLookupTable']
    $table=Npc-Physical (Read-NpcWord ($base+$family*2)) $base
    $count=@(7,6,1,1,5,4,1,4)[$family]
    foreach($subid in 0..($count-1)){
        $cursor=Npc-Physical (Read-NpcWord ($table+$subid*2)) $table
        $values=[Collections.Generic.List[string]]::new()
        while($bytes[$cursor] -ne 0){
            if($values.Count -ge 11 -or $bytes[$cursor] -gt 11){throw 'Invalid conditionalHoronNPCLookupTable stage stream.'}
            $values.Add([string]($bytes[$cursor]-1));$cursor++
        }
        $id=@(0x2d,0x37,0x3c,0x3d,0x3e,0x3e,0x3e,0x80)[$family]
        $placedSubid=$subid+@(0x80,0x80,0x80,0x80,0,0x10,0x20,0)[$family]
        $alternative=0
        foreach($state in $values){
            $conditions=@("seasons-horon/-/-/$(([int]$state).ToString('x2'))/1")
            if($family -eq 6){$conditions+="runtime-equals/-/$($seasonsSymbols['wRoomStateModifier'].ToString('x4'))/03/0"}
            Add-NpcVisibility $id $placedSubid $alternative $conditions 'miscNpcs.s:conditionalHoronNPCLookupTable'
            $alternative++
        }
    }
}
foreach($id in @(0x2e,0x36,0x39,0x3e,0x8a,0x8b,0x8d)){
    foreach($state in 0..4){
        if($id -eq 0x8d -and $state -gt 3){continue}
        $subid=$state+$(if($id -eq 0x36){0x80}elseif($id -eq 0x3e){0x30}else{0})
        $conditions=@("seasons-sunken/-/-/$($state.ToString('x2'))/1")
        if($id -eq 0x8d){$conditions+=@('treasure/-/-/40/1','essence/-/-/fc/1')}
        if($state -eq 1 -and $id -in @(0x8b,0x3e)){
            foreach($destroyed in 0..1){
                $target=if($id -eq 0x8b){@(0xb6,0x5d)[$destroyed]}else{@(0x5e,0x6e)[$destroyed]}
                Add-NpcVisibility $id $subid $destroyed ($conditions+@("global/-/-/16/$destroyed","room-id/-/-/$($target.ToString('x2'))/1")) 'sunkenCityNpcs.s/miscBoyNpcs.s'
            }
        }else{Add-NpcVisibility $id $subid 0 $conditions 'sunkenCityNpcs.s/miscNpcs.s'}
    }
}
foreach($subid in 0..1){
    Add-NpcVisibility 0x42 $subid 0 @("global/-/-/13/$subid") 'pirateHouseSubrosian.s'
    Add-NpcVisibility 0x25 $subid 0 @("current-room/-/-/40/$subid") 'mittensAndOwner.s'
    Add-NpcVisibility 0x26 $subid 0 @("current-room/-/-/40/$subid") 'mittensAndOwner.s'
}
Add-NpcVisibility 0x40 9 0 @('global/-/-/13/0') 'piratian.s'
$zeldaGate = Npc-Symbol 'zelda_state0@subid9' 0x44
if ([Convert]::ToHexString($bytes[$zeldaGate..($zeldaGate+15)]) -notmatch '^3E(..)CD(....)CA(....)3E(..)CD\2C2\3$') {
    throw 'zelda.s @subid9: expected global flag checks with delete on clear, then delete on set.'
}
Add-NpcVisibility 0x44 9 0 @("global/-/-/$($Matches[1])/1","global/-/-/$($Matches[4])/0") 'zelda.s:zelda_state0@subid9'
Add-NpcVisibility 0xa5 8 0 @('global/-/-/28/1') 'din.s'
Add-NpcVisibility 0x4e 0x0a 0 @('global/-/-/28/1') 'dinDancingEvent.s'
Add-NpcVisibility 0x27 2 0 @('global/-/-/28/0',"wram/-/$($seasonsSymbols['wObtainedSeasons'].ToString('x4'))/02/0") 'sokra.s'
Add-NpcVisibility 0x27 0 0 @('global/-/-/28/0',"wram/-/$($seasonsSymbols['wObtainedSeasons'].ToString('x4'))/02/1") 'sokra.s'
Add-NpcVisibility 0x27 0 1 @('global/-/-/28/0','specific-room/0/71/40/0') 'sokra.s'
Add-NpcVisibility 0x27 1 0 @('global/-/-/28/0') 'sokra.s'
Add-NpcVisibility 0x2a 0x0b 0 @('global/-/-/22/1','global/-/-/23/0') 'bird.s'
Add-NpcVisibility 0x9d 5 0 @('global/-/-/28/0','global/-/-/22/1','global/-/-/23/0') 'impa.s'
$linked="runtime-equals/-/$($seasonsSymbols['wIsLinkedGame'].ToString('x4'))/01"
# miscNpcs.s:checkMayorsHouseNPCshouldBeSeen. In a linked game only the
# interval between the villagers and kidnapping scenes hides the mayor.
$mayorGate = 'miscNpcs.s:checkMayorsHouseNPCshouldBeSeen'
Add-NpcVisibility 0x24 0 0 @("$linked/0",'global/-/-/28/0') $mayorGate
Add-NpcVisibility 0x24 0 1 @("$linked/1",'global/-/-/1e/0') $mayorGate
Add-NpcVisibility 0x24 0 2 @("$linked/1",'global/-/-/1f/1') $mayorGate
Add-NpcVisibility 0x24 3 0 @("$linked/0",'global/-/-/28/1') $mayorGate
$normalImpa=@(@('global/-/-/22/0'),@('global/-/-/23/1'))
$impaLinked=@(@("$linked/0"),@("$linked/1",'global/-/-/19/0','global/-/-/1e/0'),@("$linked/1",'global/-/-/19/1','global/-/-/1f/1'))
$alternative=0
foreach($talk in $normalImpa){foreach($story in $impaLinked){
    Add-NpcVisibility 0x9d 1 $alternative (@('global/-/-/28/0')+$talk+$story) 'impa.s'
    $alternative++
}}
foreach($spec in @(@(0,@('treasure/-/-/40/0')),@(0,@('essence/-/-/fc/0')),
    @(1,@('treasure/-/-/40/1','essence/-/-/fc/1','essence/-/-/f0/0')),@(2,@('treasure/-/-/40/1','essence/-/-/f0/1')))){
    Add-NpcVisibility 0xb8 $spec[0] $alternative (@("$linked/1",'global/-/-/13/0')+$spec[1]) 'ambi.s:func_740a'
    $alternative++
}
Add-NpcVisibility 0xb8 4 0 @("$linked/1",'global/-/-/13/1') 'ambi.s:func_740a'
Add-NpcVisibility 0xd8 0 0 @("$linked/1",'global/-/-/18/1') 'linkedFountainLady.s:interactionCoded8@state0'
# bc_bd_be.s:func_78ce compares the obtained Essence byte with $07, not a population count.
$pupilGate = @("$linked/1",'treasure/-/-/40/1')
Add-NpcVisibility 0xbc 4 0 ($pupilGate + 'essence/-/-/f8/1') 'bc_bd_be.s:func_78ce'
Add-NpcVisibility 0xbc 4 1 ($pupilGate + @('essence/-/-/01/1','essence/-/-/02/1','essence/-/-/04/1')) 'bc_bd_be.s:func_78ce'
Add-NpcVisibility 0xca 0 0 @('global/-/-/28/1') 'troy.s:interactionCodeca@state0'
Write-GeneratedTable((Join-Path $root 'objects/npc_visibility.tsv'),$visibility)
$texts=[Collections.Generic.List[string]]::new();$texts.Add("# id`tmessage-base64`tsource")
$tutorialTextAddress=Npc-Symbol 'interactionCoded0@tutorialTextToShow' 0xd0
$rickyTutorialTexts=@((Read-NpcWord $tutorialTextAddress),(Read-NpcWord ($tutorialTextAddress+2)))
# textbox.s: command $08/$0f dispatches on wcbad after the non-exitable choice.
$shopContinuation = $seasonsSymbols['extraTextIndices@index0f']
if (!$shopContinuation -or [Convert]::ToHexString($bytes[$shopContinuation..($shopContinuation+5)]) -ne 'ADCBFF0605FF') {
    throw 'Seasons shop choice continuation no longer selects TX_0e06/TX_0e05 from wcbad.'
}
$shopMessages = Npc-Symbol 'shopItemTextTable' 0x47
$shopTexts = @(0x0e02,0x0e03,0x0e04,0x0e05,0x0e1b,0x0e1d,0x0e29,0x0e2a)
foreach ($subid in 1,3,4,0x0d,0x11,0x12,0x13) { $shopTexts += [int]$bytes[$shopMessages+$subid] }
foreach ($id in $shopTexts) {
    if ($id -ge 0x0e00 -and $id -ne 0x0e05) {
        if (!$seasonNpcTexts[$id].Contains('\opt()OK')) { throw ('Invalid shop choice TX_{0:x4}.' -f $id) }
        $seasonNpcTexts[$id] = $seasonNpcTexts[$id].Replace('\cmd8(0x0f)', '')
    }
}
$marketMessages = Npc-Symbol 'interactionCode81@table_78b1' 0x81
$marketTexts = @($bytes[$marketMessages..($marketMessages+14)] | Where-Object { $_ -ne 0 } | ForEach-Object { [int]$_ } | Sort-Object -Unique)
foreach($id in @((0x0100..0x0115)+(0x0b02..0x0b11)+(0x1700..0x1739)+(0x5306..0x5311)+(0x3200..0x3213)+$rickyTutorialTexts+@(($marketTexts+$shopTexts) | Sort-Object -Unique)+(0x2b00..0x2b12)+@(0x0609,0x3300,0x3301,0x3302,0x3700,0x3019,0x301a,0x3020,0x3025,0x3026,0x303d))){
    if (!$seasonNpcTexts.ContainsKey($id)) { throw ('Missing NPC text TX_{0:x4}.' -f $id) }
    $texts.Add("$($id.ToString('x4'))`t$([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($seasonNpcTexts[$id])))`ttext/seasons/text.yaml")
}
Write-GeneratedTable((Join-Path $root 'npcs/texts.tsv'),$texts)
$placements = [Collections.Generic.List[string]]::new()
$placements.Add("# side`tstage`tpersonality`tid`tsubid`tvar03`ty`tx`tanimation")
foreach ($actor in $familyPlacements['seasons']) {
    $placements.Add(("{0}`t{1}`t{2}`t{3:x2}`t{4:x2}`t{5:x2}`t{6:x2}`t{7:x2}`t{8}" -f
        $actor.Side, $actor.Stage, $actor.Personality, $actor.Id, $actor.Subid,
        $actor.Var03, $actor.Y, $actor.X, $actor.InitialAnimation))
}
Write-GeneratedTable((Join-Path $root 'npcs/family_placements.tsv'), $placements)
$tables=[Collections.Generic.List[string]]::new();$tables.Add("# name`tbytes`tsource")
# INTERAC $c3 uses the request and rescue flags without a separate linked check.
$rescueGate = Npc-Symbol 'interactionCodec3@state0' 0xc3
if ([Convert]::ToHexString($bytes[$rescueGate..($rescueGate+20)]) -notmatch '^CD....201B3E(..)CD(....)CA(....)3E(..)CD\2C2\3$' -or
    $bytes[$rescueGate+6] -ne $nativeConstants['GLOBALFLAG_IMPA_ASKED_TO_SAVE_ZELDA'] -or
    $bytes[$rescueGate+14] -ne $nativeConstants['GLOBALFLAG_ZELDA_SAVED_FROM_VIRE']) {
    throw 'zeldaKidnappedRoom.s: expected request and rescue flag checks.'
}
$spawnCode=$seasonsSymbols['moblin_spawnMaskedMoblin']
if ([Convert]::ToHexString($bytes[$spawnCode..($spawnCode+20)]) -notmatch '^CD....C036202C3601C3....CD....C0364AC3....$') {
    throw 'scriptHelper.s: unexpected masked Moblin helper operands.'
}
$groups = Npc-Symbol 'zeldaVillagersRoom_interactionsTableLookup' 0xc4
foreach ($group in 0..1) {
    $address = Npc-Physical (Read-NpcWord ($groups+2*$group)) $groups
    $count = $bytes[$address]
    if ($count -ne @(5,3)[$group]) { throw "zeldaVillagersRoom.s: unexpected group $group size $count." }
    $rows = $bytes[($address+1)..($address+4*$count)] | ForEach-Object { $_.ToString('x2') }
    $tables.Add("zelda-villagers-$group`t$($rows -join ',')`tzeldaVillagersRoom.s:zeldaVillagersRoom_interactionsTableLookup")
}
$torch = Npc-Symbol 'mrWrite_spawnLightableTorch' 0x2c
# Room flag mask, then PART_LIGHTABLE_TORCH's centered Y/X operands.
if ([Convert]::ToHexString($bytes[$torch..($torch+27)]) -notmatch '^CD....E6402803C3....CD....200A36062ECB36.82ECD36.8C3....$') {
    throw 'miscNpcs.s: unexpected Mr. Write torch gate, part allocation or position.'
}
$torchPosition = ($bytes[$torch+20] -band 0xf0) -bor ($bytes[$torch+24] -shr 4)
$tables.Add(("mr-write-torch`t{0:x2},{1:x2}`tmiscNpcs.s:mrWrite_spawnLightableTorch" -f $bytes[$torch+4],$torchPosition))
$dig = Npc-Symbol 'interactionCode60@m5State1' 0x60
$bounce = Npc-Symbol 'interactionCode60@m5State2' 0x60
if ([Convert]::ToHexString($bytes[$dig..($bounce+7)]) -notmatch '0100FFCD.{4}2E4534FA08D0CB370F2E49772E503614C3.{4}CD.{4}D4.{4}0E10$') {
    throw 'treasure.s: buried treasure launch speed, facing or bounce gravity changed.'
}
$tutorialFlagAddress=Npc-Symbol 'interactionCoded0@flagNumbers' 0xd0
foreach($i in 0..1){
    $values=@($bytes[$tutorialTextAddress+2*$i],$bytes[$tutorialTextAddress+2*$i+1],$bytes[$tutorialFlagAddress+$i])
    $tables.Add("ricky-tutorial-$i`t$(($values | ForEach-Object {$_.ToString('x2')}) -join ',')`tcompanionTutorial.s:@tutorialTextToShow/@flagNumbers")
}
foreach($spec in @(@('spring-flower-poses','table_5d08',16,0x9c),@('companion-presets','interactionCode5f@presetCompanionData',24,0x5f),@('ball-speeds','table_7b59',8,0x83),@('bubble-speeds','partCode32@table_68b9',4,-1),@('piratian-counters','table_6c09',32,0x40),@('deku-companions','interactionCoded6@table_7f74',3,0xd6),@('maku-seed-sparkle-offsets','interactionCode93@table_5328',16,0x93),@('deku-full-counts','table_65cf',3,-1),@('old-man-rupee-values','oldMan_rupeeValues',8,-1))){
    $address=if($spec[3] -ge 0){Npc-Symbol $spec[1] $spec[3]}else{$seasonsSymbols[$spec[1]]}
    if(!$address){throw "Missing Seasons native NPC table $($spec[1])."}
    $values=@($bytes[$address..($address+$spec[2]-1)] | ForEach-Object {$_.ToString('x2')})
    $tables.Add("$($spec[0])`t$($values -join ',')`t$($spec[1])")
}

$oldMan = Read-ImportText (Join-Path $Disassembly 'object_code/seasons/interactions/oldManWithRupees.s')
$oldManHelper = Read-ImportText (Join-Path $Disassembly 'scripts/seasons/scriptHelper.s')
if ($oldMan -notmatch '(?s)interactionInitGraphics.*?>TX_1f00.*?interactionSetHighTextIndex.*?table_587b.*?interactionSetScript.*?ld l,\$4b\s+ld \(hl\),\$38\s+ld l,\$4d\s+ld \(hl\),\$80.*?interactionRunScript\s+jp npcFaceLinkAndAnimate' -or
    $oldManHelper -notmatch '(?s)oldMan_giveRupees:\s+ld e,\$42\s+ld a,\(de\)\s+ld hl,oldMan_rupeeValues\s+rst_addAToHl\s+ld c,\(hl\)\s+ld a,\$28\s+jp giveTreasure') {
    throw 'oldManWithRupees.s initialization or scriptHelp.oldMan_giveRupees changed.'
}
if ($oldManHelper -notmatch '(?m)^oldMan_takeRupees:\s+ld hl,wNumRupees\s+ldi a,\(hl\)\s+or \(hl\)\s+ld e,\$7f\s+ld \(de\),a\s+ret z\s+ld a,\$01\s+ld \(de\),a\s+ld e,\$42\s+ld a,\(de\)\s+ld hl,oldMan_rupeeValues\s+rst_addAToHl\s+ld a,\(hl\)\s+jp removeRupeeValue') {
    throw 'scripts/seasons/scriptHelper.s: oldMan_takeRupees wallet test, var3f or rupee lookup changed.'
}

$paths=@((Join-Path $Disassembly 'scripts/common/commonScripts.s'),(Join-Path $Disassembly 'scripts/seasons/scripts.s'),(Join-Path $Disassembly 'scripts/seasons/scripts2.s'))
$sourceHost = Start-AssemblySourceHost 'ROM_SEASONS;SEASONS_ENGINE;REGION_US;BUILD_VANILLA;ENABLE_US_BUGFIXES'
try {
    $programRows=@(Read-AssemblyNpcProgramRows $paths @($scripts) @{} $sourceHost)
} finally {
    [void](Invoke-AssemblySourceHost $sourceHost 'QUIT' '')
}
$bindings=@{};$memoryBindings=@{};$symbols=@{}
# mayorsScript has no high text page. scriptFunc_getTextIndex reads the
# apparent scriptend ($00) after showtextlowindex $31 as part of TX_3100.
# The following absolute jump returns to enableinput, as on the reward path.
$mayor = $seasonsSymbols['mayorsScript']
$repeat = Npc-Physical (Read-NpcWord ($mayor + 6)) $mayor
$loop = $mayor + 1
if ($bytes[$mayor] -ne 0xeb -or $bytes[$loop] -ne 0xbe -or
    [Convert]::ToHexString($bytes[($mayor+4)..($mayor+5)]) -ne 'B020' -or
    [Convert]::ToHexString($bytes[$repeat..($repeat+2)]) -ne '983100' -or
    (Npc-Physical (([int]$bytes[$repeat+3] -shl 8) -bor $bytes[$repeat+4]) $mayor) -ne $loop) {
    throw 'scripts/seasons/scripts.s: mayorsScript repeat text or return jump changed.'
}
$bindings['mayorsScript|showtextlowindex|$31'] = @{Opcode='showtext';Arg0='3100';Payload=$seasonNpcTexts[0x3100]}
$bindings['mayorsScript|scriptend|'] = @{Opcode='scriptjump';Arg0='1'}
# Retain one command per source instruction. Only this script adds $04/$01 to
# the offer to select refusal/explanation. Its sixth text is the repeat prompt.
$linkedHelpers = @{
    'asm15|scriptHelp.linkedNpc_checkSecretBegun' = 'linkedNpc_checkSecretBegun'
    'asm15|scriptHelp.linkedNpc_initHighTextIndex, $00' = 'linkedNpc_selectOffer'
    'addobjectbyte|Interaction.textID, $04' = 'linkedNpc_selectRefusal'
    'addobjectbyte|Interaction.textID, $01' = 'linkedNpc_selectExplanation'
    'asm15|scriptHelp.linkedNpc_initHighTextIndex, $05' = 'linkedNpc_selectRepeatExplanation'
    'asm15|scriptHelp.linkedNpc_generateSecret' = 'linkedNpc_generateSecret'
    'asm15|scriptHelp.linkedNpc_calcLowTextIndex, <TX_5302' = 'linkedNpc_selectSecret'
    'asm15|scriptHelp.linkedNpc_calcLowTextIndex, <TX_5303' = 'linkedNpc_selectFinal'
}
foreach ($key in $linkedHelpers.Keys) {
    $bindings['linkedGameNpcScript|'+$key] = @{Opcode='native';Payload=$linkedHelpers[$key]}
}
# getTextAddress adds four dictionary groups before indexing the US text table.
# The keeper reads past group $24's last entry into the first pointer in group $25.
$textTable = $seasonsSymbols['textTableENG']
if ((Read-NpcWord ($textTable + 2 * (4 + 0x24))) + 2 * 4 -ne (Read-NpcWord ($textTable + 2 * (4 + 0x25)))) {
    throw 'textbox.s: keeper text $2404 no longer aliases TX_2500.'
}
$bindings['showtext|$2404'] = @{Opcode='showtext';Arg0='2404';Payload=$seasonNpcTexts[0x2500]}
$musicSource = Read-ImportText (Join-Path $Disassembly 'constants/common/music.s')
foreach ($control in 'SNDCTRL_STOPMUSIC','SNDCTRL_STOPSFX') {
    if ($musicSource -notmatch ('(?m)^\.define ' + $control + '\s+\$([0-9a-f]+)')) { throw "Missing $control." }
    $symbols[$control] = [Convert]::ToInt32($Matches[1],16)
}
foreach($key in $nativeConstants.Keys){
    $symbols[$key]=$nativeConstants[$key]
    $prefix=if($key.StartsWith('GLOBALFLAG_')){'flag:'}else{'treasure:'}
    $memoryBindings[$key]=$prefix+$nativeConstants[$key].ToString('x2')
}
$memoryBindings['Interaction.var37']='$77';$memoryBindings['Interaction.var38']='$78'
$symbols['SPEED_060']=0x0f;$symbols['SPEED_200']=0x50;$symbols['SPEED_080']=0x14;$symbols['SPEED_100']=0x28;$symbols['ANGLE_LEFT']=0x18;$symbols['ANGLE_RIGHT']=8;$symbols['ANGLE_DOWN']=0x10
foreach($match in [regex]::Matches((Read-ImportText (Join-Path $Disassembly 'constants/common/music.s')),'(?m)^\s*(?<name>\w+)\s+db\s*;\s*\$(?<value>[0-9a-f]+)')){
    $symbols[$match.Groups['name'].Value]=[Convert]::ToInt32($match.Groups['value'].Value,16)
}
$secretConstants=@{}
foreach($match in [regex]::Matches((Read-ImportText (Join-Path $Disassembly 'constants/common/secrets.s')),'(?m)^\s*(?<name>\w+)\s+db\s*;\s*\$(?<value>[0-9a-f]+)')){
    $secretConstants[$match.Groups['name'].Value]=[Convert]::ToInt32($match.Groups['value'].Value,16)
}
foreach($row in $programRows | Select-Object -Skip 1){
    $fields=$row.Split([char]9);$op=$fields[4];$operands=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($fields[5]))
    $p=@($operands -split ',\s*');$binding=$null
    switch($op){
        'createpuff'{$binding=@{Opcode='nativeyield';Payload='CreatePuff'}}
        # scriptCmd_checkHeartDisplayUpdated sets carry on equality, continuing in this update.
        'checkheartdisplayupdated'{$binding=@{Opcode='gatecontinue';Payload='HeartDisplayUpdated'}}
        'checkrupeedisplayupdated'{$binding=@{Opcode='checkrupeedisplayupdated'}}
        'setsubstate'{$binding=@{Opcode='nativeyield';Payload=($op+' '+$operands)}}
        'spawninteraction'{$binding=@{Opcode='nativeyield';Payload=($op+' '+$operands)}}
        'setcounter1'{$binding=@{Opcode='nativeyield';Payload=($op+' '+$operands)}}
        {$_ -in @('setangleandanimation','settilehere')}{$binding=@{Opcode='native';Payload=($op+' '+$operands)}}
        'checkflagset'{$binding=@{Opcode='gate';Payload=('flagset '+$operands)}}
        'checkpalettefadedone'{$binding=@{Opcode='gate';Payload='PaletteDone'}}
        'settileat'{$binding=@{Opcode='native';Payload=($op+' '+$operands)}}
        'ormemory'{
            if($operands -eq 'wRickyState, $10'){$binding=@{Opcode='native';Payload='remember-ricky-conversation'}}
            elseif($operands -eq '$cceb, $01'){$binding=@{Opcode='native';Payload='signal-mittens'}}
            elseif($p[0] -in @('wBoughtShopItems1','wBoughtShopItems2','wRickyState')){$binding=@{Opcode='native';Payload=('shop-purchase '+$operands)}}
            elseif($p[0] -eq 'wBoughtSubrosianShopItems'){$binding=@{Opcode='native';Payload=('market-purchase '+$p[1])}}
            else {throw "Unexpected Seasons NPC ormemory $operands."}
        }
        'setstate'{$binding=@{Opcode='writeobjectbyte';Actor='Self';Arg0='44';Arg1=$p[0].TrimStart('$')}}
        'resetmusic'{$binding=@{Opcode='setmusic';Arg0='ff'}}
        'delay'{
            $address=$seasonsSymbols['scriptCmd_delay@delayLengths']
            if(!$address){throw 'Missing scripting.s:scriptCmd_delay@delayLengths.'}
            $index=Convert-AssemblyInteger $p[0]
            if($index -lt 0 -or $index -ge 13){throw "$($fields[7]): invalid delay index $index."}
            $binding=@{Opcode='wait';Arg0=[string]$bytes[$address+$index]}
        }
        {$_ -in @('showtextnonexitable','showtextnonexitablelowindex')}{
            if($p[0] -notmatch 'TX_([0-9a-f]{4})$'){throw "$($fields[7]):$($fields[3]): unresolved text $($p[0])."}
            $binding=@{Opcode='nativeyield';Payload=('nonexitabletext '+$Matches[1])}
        }
        {$_ -in @('setanimationfromobjectbyte','setanimationfromangle')}{
            $binding=@{Opcode='nativeyield';Payload=($op+' '+$operands).Trim()}
        }
        {$_ -in @('asm15','cplinkx','setzspeed','addobjectbyte')}{
            $binding=@{Opcode='native';Payload=($op+' '+$operands).Trim()}
        }
        {$_ -in @('jumpifmemoryeq','writememory','checkmemoryeq','checkobjectbyteeq')}{$symbols[$p[0]]=$p[0]}
        'jumpifmemoryset'{$memoryBindings[$p[0]+','+$p[1]]='mask:'+$p[0]+':'+$p[1].TrimStart('$')}
        'writeobjectbyte'{
            $offset=switch($p[0]){'Interaction.var31' {'71'} 'Interaction.var37' {'77'} 'Interaction.var3a' {'7a'} 'Interaction.pressedAButton' {'71'} default {$p[0].TrimStart('$')}}
            $binding=@{Opcode='writeobjectbyte';Actor='Self';Arg0=$offset;Arg1=$p[1].TrimStart('$')}
        }
        'incstate'{$binding=@{Opcode='nativeyield';Payload='incstate'}}
        'shakescreen'{
            if($operands -ne '120'){throw "Seasons keyhole: unexpected shake $operands."}
            $binding=@{Opcode='nativeyield';Payload='ShakeScreen120'}
        }
        'setmusic'{
            if ($operands -in @('$2d','$39')) { $music=Convert-AssemblyInteger $operands }
            elseif ($operands -in @('SNDCTRL_STOPMUSIC','MUS_MAKU_TREE','MUS_MINIBOSS')) { $music=$symbols[$operands] }
            else {throw "Seasons NPC: unknown setmusic $operands."}
            $binding=@{Opcode='setmusic';Arg0=$music.ToString('x2')}
        }
        'giveitem'{
            if($operands -eq 'ITEM_SWORD, $03'){$binding=@{Opcode='nativeyield';Payload='gate-sword-grant'}}
            elseif($p[0] -eq 'TREASURE_SWORD' -and $p[1] -in @('$01','$02','$04','$05')){
                if (!$seasonTreasureObjectRecords.ContainsKey('TREASURE_OBJECT_SWORD_' + $p[1].Substring(1))) { throw "Missing sword reward $operands." }
            }
            elseif($operands -in @('TREASURE_GASHA_SEED, $04','TREASURE_RING_BOX, $01','TREASURE_RING_BOX, $02','TREASURE_RING_BOX, $03')){
                $objectName = 'TREASURE_OBJECT_' + $p[0].Substring('TREASURE_'.Length) + '_' + $p[1].Substring(1)
                if (!$seasonTreasureObjectRecords.ContainsKey($objectName)) { throw "Missing mayor's house reward $operands." }
            }
            elseif($p[0] -eq 'TREASURE_TRADEITEM'){
                $objectName = 'TREASURE_OBJECT_TRADEITEM_{0:x2}' -f (Convert-AssemblyInteger $p[1])
                if (!$seasonTreasureObjectRecords.ContainsKey($objectName)) { throw "Seasons NPC: unknown trade reward $operands." }
            }
            elseif($p[0] -notin @('TREASURE_BOOMERANG','TREASURE_FLUTE','TREASURE_GASHA_SEED','TREASURE_ORE_CHUNKS','TREASURE_SHOVEL','TREASURE_FLIPPERS','TREASURE_BOMB_UPGRADE','TREASURE_SATCHEL_UPGRADE','TREASURE_MAKU_SEED','TREASURE_RICKY_GLOVES') -or $p[1] -ne '$00'){
                throw "Seasons NPC: unexpected grant $operands."
            }
        }
        'playsound'{
            if ($p[0].StartsWith('$')) { $value = Convert-AssemblyInteger $p[0] }
            elseif ($symbols.ContainsKey($p[0])) { $value = [int]$symbols[$p[0]] }
            else { throw "$($fields[7]): unbound sound $($p[0])." }
            $binding=@{Opcode='playsound';Arg0=$value.ToString('x2')}
        }
    }
    if($op -in @('askforsecret','generatesecret')){
        if(!$secretConstants.ContainsKey($operands)){throw "Unknown Seasons secret $operands."}
        $binding=@{Opcode='nativeyield';Payload=($op+' '+$secretConstants[$operands].ToString('x2'))}
    }
    if($null -ne $binding){$bindings[$op+'|'+$operands]=$binding}
}
$animations=@{};foreach($i in 0..15){$animations[$i]=[string]$i}
# Seasons scriptCmd_jump continues at the target. Its jump-table opcodes return through scriptFunc_jump.
$bindings['checknoenemies|']=@{Opcode='gate';Payload='NoEnemies'}
$commands=@(ConvertTo-NpcProgramRows $programRows 'Self' $seasonNpcTexts $animations $symbols -sourceBindings $bindings -memoryBindings $memoryBindings -yieldOnMemoryJumpTable $true)
Write-CutsceneGeneratedTable((Join-Path $root 'npcs/commands.tsv'),$commands)

$visuals=[Collections.Generic.List[string]]::new();$visuals.Add("# id`tsubid`tsprite`ttile-base`tpalette`tdefault-animation`tappend-sprites`tsource-offset`tsource`tsource-inverted")
$animations=[Collections.Generic.List[string]]::new();$animations.Add("# id`tindex`tframes`tsource")
$dataPath=Join-Path $Disassembly 'data/seasons/interactionData.s'
$gfx=@(Read-AssemblyMacroInvocations (Join-Path $Disassembly 'data/seasons/objectGfxHeaders.s') '' 'm_ObjectGfxHeader')
$graphicsById = @{}
foreach ($node in Read-AssemblyMacroInvocations $dataPath '' 'm_InteractionData') {
    $graphicsById[$node.Comment] += @($node)
}
$npcSheets = @{}
$animationLabels=@{}
foreach($name in @($presentation.Definitions.Keys | Sort-Object)){
    if($seasonsSymbols.ContainsKey($name)){$animationLabels[$seasonsSymbols[$name]]=$name}
}
foreach($id in @(0x24,0x25,0x26,0x27,0x28,0x29,0x2a,0x2b,0x2c,0x2d,0x2e,0x30,0x31,0x32,0x33,0x35,0x36,0x37,0x38,0x39,0x3b,0x3c,0x3d,0x3e,0x3f,0x40,0x42,0x44,0x46,0x47,0x4b,0x4c,0x4e,0x50,0x53,0x58,0x5d,0x6a,0x6b,0x6c,0x6f,0x70,0x71,0x72,0x80,0x81,0x82,0x83,0x84,0x87,0x89,0x8a,0x8b,0x8d,0x8e,0x93,0x95,0x96,0x98,0x99,0x9c,0x9d,0xa5,0xb1,0xb8,0xba,0xbc,0xbd,0xbe,0xc2,0xc8,0xc9,0xca,0xd6,0xd8,0xe1,0xe5,0xe6)){
    $hex=$id.ToString('x2')
    $entry=$graphicsById["`$$hex"]
    if($entry.Count -ne 1){throw "NPC `$$hex has no unique graphics data."}
    $records=@(if($entry[0].Operands[0].StartsWith('$')){$entry}else{Read-AssemblyMacroInvocations $dataPath $entry[0].Operands[0] 'm_InteractionSubidData'})
    $lastAnimation=$presentation.Tables["interaction${hex}Animations"].Count-1
    for($subid=0;$subid -lt $records.Count;$subid++){
        if($id -eq 0x95 -and $subid -ne 5){continue} # $c3 selects King Moblin's extra graphics.
        if($id -eq 0x5d -and $subid -ne 6){continue} # mittensOwnerScript displays the fish.
        if($id -eq 0x71 -and $subid -ne 1){continue} # companionScript_giveFlute selects graphic subid $01.
        if($id -eq 0xe6 -and $subid -eq 0){continue} # invisible script controller has no OBJ graphics.
        if($id -eq 0x84 -and $subid -notin @(0,1,3,7,8)){continue}
        $fields=$records[$subid].Operands;$header=Convert-AssemblyInteger $fields[0];$tile=(Convert-AssemblyInteger $fields[1]) -band 0x7f;$flags=Convert-AssemblyInteger $fields[2]
        $lastAnimation=[Math]::Max($lastAnimation,$flags -band 15)
        # addIndexToLoadedObjectGfx returns zero without loading: bank1 uses the resident common sheet.
        $sprite=if($header -ne 0){$gfx[$header].Operands[0]}
            elseif(($flags -band 0x80) -ne 0){'spr_common_sprites'}
            else{throw "data/seasons/interactionData.s:`$$hex subid`$$($subid.ToString('x2')): unbound resident bank0 OBJ graphics."}
        if ($null -eq $npcSheets[$sprite]) {
            $sheet = Find-ImportSpriteSource $sprite 'seasons'
            Copy-GeneratedAsset $sheet.FullName (Join-Path $root "gfx/$sprite.png")
            $npcSheets[$sprite] = [int](Get-ImportSpriteSourceGrayscaleInverted $sprite 'seasons')
        }
        $append=''
        if($sprite -in @('spr_din_1','spr_subrosian')){
            # Subrosian animation $04 ends on tiles $30/$32 from object-GFX header $08.
            $extra=if($sprite -eq 'spr_subrosian'){'spr_subrosian_2'}else{'spr_din_2'}
            Copy-GeneratedFile ([IO.Path]::GetRelativePath($Disassembly,(Find-ImportSpriteSource $extra 'seasons').FullName)) "gfx/$extra.png" $root
            $append="${extra}:$([int](Get-ImportSpriteSourceGrayscaleInverted $extra 'seasons'))"
        }
        if($sprite -eq 'spr_maku_tree_1'){
            $append=@(foreach($extra in @('spr_maku_tree_2','spr_maku_tree_3')){
                Copy-GeneratedFile ([IO.Path]::GetRelativePath($Disassembly,(Find-ImportSpriteSource $extra 'seasons').FullName)) "gfx/$extra.png" $root
                "${extra}:$([int](Get-ImportSpriteSourceGrayscaleInverted $extra 'seasons'))"
            }) -join ','
        }
        $offset=if($header -ne 0 -and $gfx[$header].Operands.Count -ge 3){$gfx[$header].Operands[2].TrimStart('$')}else{'0000'}
        $visuals.Add("$hex`t$($subid.ToString('x2'))`t$sprite`t$tile`t$(($flags -shr 4) -band 7)`t$($flags -band 15)`t$append`t$offset`tdata/seasons/interactionData.s:`$$hex`t$($npcSheets[$sprite])")
    }
    # native indexing continues through adjacent .dw labels (notably $36 animation $04).
    while($presentation.Tables["interaction${hex}Animations"].Count -le $lastAnimation){
        $table=$seasonsSymbols["interaction${hex}Animations"]
        $target=Npc-Physical (Read-NpcWord ($table+$presentation.Tables["interaction${hex}Animations"].Count*2)) $table
        if(!$animationLabels.ContainsKey($target)){throw "NPC `$${hex}: native animation pointer `$$($target.ToString('x5')) has no source definition."}
        $presentation.Tables["interaction${hex}Animations"]+=@($animationLabels[$target])
    }
    # Fairy code only uses animation 0; Rod children use 0-2. Their following pointers contain empty OAM.
    $animationCount=if($id -eq 0x50){1}elseif($id -eq 0xe6){3}elseif($id -eq 0x84){2}else{$presentation.Tables["interaction${hex}Animations"].Count}
    for($index=0;$index -lt $animationCount;$index++){
        $animation=Resolve-InteractionPresentation $presentation $id $index
        if(!$animation -or $animation -match '@(?:\||$)'){throw "NPC `$$hex animation $index has unresolved OAM."}
        $animations.Add("$hex`t$($index.ToString('x2'))`t$animation`tdata/seasons/interactionAnimations.s")
    }
}
Write-GeneratedTable((Join-Path $root 'npcs/visuals.tsv'),$visuals)
Write-GeneratedTable((Join-Path $root 'npcs/animations.tsv'),$animations)

# INTERAC $74:$0c uses the flag sheet and animation, not the ship graphics from $00-$0b.
$flagEntry = $seasonsSymbols['interactionData'] + 3 * 0x74
$flagTable = $seasonsSymbols['interaction74SubidData']
$flagRow = $flagTable + 3 * 0x0c
$flagPalette = $seasonsSymbols['paletteHeader57']
$flagPointer = ([int]$bytes[$flagEntry+2] -shl 8) -bor $bytes[$flagEntry]
if ($bytes[$flagEntry+1] -ne 0x80 -or (Npc-Physical $flagPointer $flagEntry) -ne $flagTable -or
    ($bytes[$flagRow..($flagRow+2)] -join ',') -ne '83,128,86' -or
    ($bytes[$flagPalette..($flagPalette+2)] -join ',') -ne '112,160,222') {
    throw 'Seasons INTERAC $74:$0c graphics or PALH_57 (BG4 to OBJ6) changed.'
}
$flagSprite = $gfx[$bytes[$flagRow]].Operands[0]
$flagFlags = $bytes[$flagRow+2]
$flagAnimation = Resolve-InteractionPresentation $presentation 0x74 ($flagFlags -band 15)
if (!$flagAnimation -or $flagAnimation -match '@(?:\||$)') { throw 'Seasons INTERAC $74:$0c has unresolved OAM.' }
if (!$npcSheets.ContainsKey($flagSprite)) {
    Copy-GeneratedAsset (Find-ImportSpriteSource $flagSprite 'seasons').FullName (Join-Path $root "gfx/$flagSprite.png")
    $npcSheets[$flagSprite] = [int](Get-ImportSpriteSourceGrayscaleInverted $flagSprite 'seasons')
}
Write-GeneratedTable((Join-Path $root 'objects/moblin_flag_decoration.tsv'), @(
    "# sprite`ttile-base`tpalette`tsource-grayscale-inverted`tanimation`tsource",
    "$flagSprite`t$($bytes[$flagRow+1] -band 0x7f)`t$($flagFlags -shr 4)`t$($npcSheets[$flagSprite])`t$flagAnimation`tobject_code/seasons/interactions/74.s:@subidC;interaction74SubidData"))

# INTERAC_SHOP_ITEM uses the final subid after replacement for all four lookups.
foreach ($spec in @(@('shop-price-positions','shopItemGetTilesForRupeeDisplay@itemPricePositions',40),
    @('shop-prices','shopItemPrices',20),@('shop-rewards','shopItemTreasureToGive',40),
    @('shop-replacements','shopItemReplacementTable',80),@('shop-messages','shopItemTextTable',20))) {
    $address = Npc-Symbol $spec[1] 0x47
    $values = @($bytes[$address..($address+$spec[2]-1)] | ForEach-Object { $_.ToString('x2') })
    $tables.Add("$($spec[0])`t$($values -join ',')`tobject_code/common/interactions/shopItem.s:$($spec[1])")
}
# INTERAC$21 and its $4b children retain the native table bytes and order.
foreach($spec in @(@('gnarled-positions','table_5482',9,0x21),
    @('rescue-king','zeldaKidnapped_kingMoblinData',5,-1),
    @('rescue-zelda','zeldaKidnapped_zeldaData',5,-1),
    @('rescue-impa','zeldaKidnapped_impaData',5,-1),
    @('rescue-moblins','zeldaKidnapped_moblinData',20,-1),
    @('rescue-poses','interactionCode96@table_5630',8,0x96),
    @('rescue-destination','checkCloseToY48X50@destination',2,-1),
    @('rescue-directions','angleToDirectionTable',32,-1),
    @('rescue-link-animation','specialObject08AnimationDataPointers',2,-1),
    @('troy-waves','table_7a3d',12,0xca),@('troy-enemies','table_7a76',16,0xca),
    @('troy-positions','table_7a86',8,0xca),
    @('star-ore-locations','interactionCode31@subid2@table_62d3',8,0x31),
    @('rosa-beach','interactionCode31@subid1@group1',4,0x31),
    @('rosa-houses','interactionCode31@subid1@group3',4,0x31),
    @('rosa-cave','interactionCode31@subid1@group4',2,0x31),
    @('market-prices','interactionCode81@table_779e',60,0x81),
    @('market-rewards','interactionCode81@table_77da',30,0x81),
    @('market-messages','interactionCode81@table_78b1',15,0x81),
    @('gnarled-closed-collisions','table_548b',9,0x21),@('gnarled-open-collisions','table_5494',9,0x21),
    @('gnarled-counters','interactionCode21@table_542d',10,0x21),@('gnarled-graphics','table_54a9',5,0x21),
    @('gnarled-stone-subids','table_54e4',4,0x21),@('gnarled-stone-speed-z','interactionCode4b@table_7260',8,0x4b),
    @('gnarled-stone-speeds','interactionCode4b@table_7268',4,0x4b),@('gnarled-stone-gravity','interactionCode4b@table_726c',4,0x4b),
    @('gnarled-stone-angles','interactionCode4b@table_7270',16,0x4b),
    @('rosa-start-positions','rosaSubId0@table_67f1',10,0x6c),@('rosa-rooms','rosaSubId0@table_686c',5,0x6c),
    @('dance-speed-tempo','interactionCode6a@subid1@state4@table_5ced',30,0x6a),
    @('dance-round-counts','interactionCode6a@subid1@state4@table_5d0b',9,0x6a),
    @('dance-random-moves','interactionCode6a@table_5ed1',16,0x6a),
    @('dance-cues','interactionCode6a@table_5f17',6,0x6a),
    @('dance-grid','interactionCode6a@subid2@table_5ff1',40,0x6a),
    @('dance-texts','interactionCode6a@subid2@table_5f72',9,0x6a),
    @('dance-tutorial-poses','interactionCode6a@table_60e2',12,0x6a),
    @('dance-link-animations','specialObject01AnimationDataPointers',6,-1),
    @('dance-prize-rings','seasonsFunc_15_5e20@table_5e4a',4,-1))){
    $address=if($spec[3] -lt 0){$seasonsSymbols[$spec[1]]}else{Npc-Symbol $spec[1] $spec[3]}
    if(!$address){throw "Missing Seasons native NPC table $($spec[1])."}
    $values=@($bytes[$address..($address+$spec[2]-1)] | ForEach-Object {$_.ToString('x2')})
    $tables.Add("$($spec[0])`t$($values -join ',')`tobject_code/seasons/interactions:$($spec[1])")
}

$danceWarp=Npc-Symbol 'interactionCode6a@subid1@state4@warpDestVariables' 0x6a
$tables.Add("dance-exit`t$((@($bytes[$danceWarp..($danceWarp+4)] | ForEach-Object {$_.ToString('x2')})) -join ',')`tdanceHallMinigame.s:warpDestVariables")

# ENEMY$56 shares Maku's three uploaded sprite sheets, but has its own OAM stream.
$enemyPath=Join-Path $Disassembly 'data/seasons/enemyAnimations.s'
$enemyDefinitions=Read-AssemblyAnimationDefinitions $enemyPath 'enemyAnimation[0-9a-f]+(?:Loop)?'
$enemyPointers=@(Read-AssemblyDataDirectives $enemyPath 'enemy56OamDataPointers' '.dw' | ForEach-Object {$_.Operands[0]})
$bubbleAnimations=@(foreach($entry in Read-AssemblyDataDirectives $enemyPath 'enemy56Animations' '.dw'){
    $definition=$enemyDefinitions[$entry.Operands[0]]
    $frames=@(foreach($frame in $definition.Frames){
        $oam=Read-IntroOamParts (Join-Path $Disassembly 'data/seasons/enemyOamData.s') $enemyPointers[$frame.PointerOffset/2]
        $decimal=if([string]::IsNullOrEmpty($oam)){''}else{(@($oam.Split(';') | ForEach-Object {(@($_.Split(',') | ForEach-Object {[Convert]::ToInt32($_,16)}) -join ',')}) -join ';')}
        Format-NpcAnimationFrame $frame $decimal
    })
    Join-NpcAnimationFrames $frames $definition.LoopStart
})
if($bubbleAnimations.Count -ne 2){throw 'ENEMY$56 must retain its two native animations.'}
$bubbleData=@($bytes[($seasonsSymbols['enemyData']+0x56*4)..($seasonsSymbols['enemyData']+0x56*4+3)])
if(($bubbleData -join ',') -ne '5,130,58,53'){throw 'Seasons ENEMY$56 native graphics/collision/property record changed.'}
$bubbleSprites=@($gfx[$bubbleData[0]].Operands[0],$gfx[$bubbleData[0]+1].Operands[0]) -join ','
Write-GeneratedTable((Join-Path $root 'npcs/maku_bubble_visual.tsv'),@("# sprites`ttile-base`tpalette`tanimations-base64`tsource",
    "$bubbleSprites`t$(($bubbleData[3] -band 15)*2)`t$(($bubbleData[3] -shr 4) -band 7)`t$([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($bubbleAnimations -join "`n")))`tdata/seasons/enemyAnimations.s:enemy56Animations;enemyData.s:`$56"))
foreach($spec in @(@('maku-bubble-offsets','enemyCode56@bubbleOffsetAndCollisionRadius',24),
    @('blaino-retreat','seasonsTable_0d_73d7',8),@('blaino-guard','seasonsTable_0d_78a3',8),
    @('blaino-jab','enemyCode5f@seasonsTable_0d_772b',16),@('blaino-stunned','seasonsTable_0d_7982',4),
    @('maku-gate-tiles','interactionCode22@tileChangeTable',16),@('maku-gate-puffs','interactionCode22@table_563f',16))){
    $address=$seasonsSymbols[$spec[1]]
    if(!$address){throw "Maku native table $($spec[1]) is missing."}
    $values=@($bytes[$address..($address+$spec[2]-1)] | ForEach-Object {$_.ToString('x2')})
    $tables.Add("$($spec[0])`t$($values -join ',')`t$($spec[1])")
}
$partPath=Join-Path $Disassembly 'data/seasons/partAnimations.s'
$partDefinitions=Read-AssemblyAnimationDefinitions $partPath 'partAnimation[0-9a-f]+(?:Loop)?'
$pointers=@(Read-AssemblyDataDirectives $partPath 'part32OamDataPointers' '.dw' | ForEach-Object {$_.Operands[0]})
$sequences=@(foreach($entry in Read-AssemblyDataDirectives $partPath 'part32Animations' '.dw'){
    $definition=$partDefinitions[$entry.Operands[0]]
    $frames=@(foreach($frame in $definition.Frames){
        $oam=Read-IntroOamParts (Join-Path $Disassembly 'data/seasons/partOamData.s') $pointers[$frame.PointerOffset/2]
        $decimal=(@($oam.Split(';') | ForEach-Object {(@($_.Split(',') | ForEach-Object {[Convert]::ToInt32($_,16)}) -join ',')}) -join ';')
        Format-NpcAnimationFrame $frame $decimal
    })
    Join-NpcAnimationFrames $frames $definition.LoopStart
})
if($sequences.Count -ne 3){throw 'PART$32 must retain three bubble animation entries.'}
$part=@($bytes[($seasonsSymbols['partData']+0x32*8)..($seasonsSymbols['partData']+0x32*8+7)])
if(($part -join ',') -ne '56,242,34,0,1,2,1,0'){throw 'Seasons PART$32 attributes changed.'}
$sprite=$gfx[$part[0]].Operands[0]
Copy-GeneratedFile ([IO.Path]::GetRelativePath($Disassembly,(Find-ImportSpriteSource $sprite 'seasons').FullName)) "gfx/$sprite.png" $root
Write-GeneratedTable((Join-Path $root 'npcs/bubble_visual.tsv'),@("# sprite`ttile-base`tpalette`tinverted`tanimations-base64`tsource",
    "$sprite`t$($part[5])`t$($part[6] -band 7)`t$([int](Get-ImportSpriteSourceGrayscaleInverted $sprite 'seasons'))`t$([Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($sequences -join "`n")))`tdata/seasons/partData.s:PART`$32"))
Write-GeneratedTable((Join-Path $root 'npcs/native_tables.tsv'),$tables)

$snore=$bytes[$seasonsSymbols['interactiona0SubidData']..($seasonsSymbols['interactiona0SubidData']+2)]
if(($snore -join ',') -ne '56,0,48'){throw 'Seasons INTERAC$a0:$00 native snore graphics changed.'}
$snoreSprite=$gfx[$snore[0]].Operands[0]
Copy-GeneratedFile ([IO.Path]::GetRelativePath($Disassembly,(Find-ImportSpriteSource $snoreSprite 'seasons').FullName)) "gfx/$snoreSprite.png" $root
$snoreAnimation=Resolve-InteractionPresentation $presentation 0xa0 0
Write-GeneratedTable((Join-Path $root 'effects/snore.tsv'),@(
    '# tile-base`tpalette`tduration`tspeed-raw`tleft-angle`tright-angle`tsway`tanimation`tsource`tsprite',
    "0`t3`t70`t0f`t1d`t03`t-1,-2,-1,0,1,2,1,0`t$snoreAnimation`tobject_code/common/interactions/floatingImage.s:interactionCodea0`t$snoreSprite"))
