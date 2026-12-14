function Resolve-CutscenePredicateOpcode([string]$nativeOpcode) {
    switch ($nativeOpcode) {
        # scriptCmd_df returns with carry clear after either outcome, including a copied-script jump.
        'jumpifitemobtained' { return 'jumpifmemoryeqyield' }
        'jumpifglobalflagset' { return 'jumpifmemoryeq' }
        default { throw "Unsupported script predicate '$nativeOpcode'." }
    }
}

function Resolve-CutsceneRandomBits([string[]]$operands, [string]$where) {
    # script_commands.s $93 stores the low address byte, then an immediate mask.
    if ($operands.Count -ne 2 -or $operands[1] -notmatch '^\$[0-9a-f]{2}$') {
        throw "$where getrandombits expects a destination and a byte mask."
    }
    $address = switch -Regex ($operands[0]) {
        '^Interaction\.textID$' { '72' }
        '^Interaction\.var3d$' { '7d' }
        '^\$[4-7][0-9a-f]$' { $operands[0].Substring(1) }
        default { throw "$where unsupported getrandombits destination '$($operands[0])'." }
    }
    return @{ Arg0=$address; Arg1=$operands[1].Substring(1) }
}

function ConvertTo-NpcProgramRows {
    param([string[]]$sourceRows, [string]$actor, [hashtable]$texts, [hashtable]$animations = @{}, [hashtable]$symbols = @{},
        [hashtable]$sourceBindings=@{}, [hashtable]$memoryBindings=@{}, [bool]$yieldOnJump=$false,
        [bool]$yieldOnMemoryJumpTable=$false)
    $programs = [ordered]@{}
    foreach ($row in $sourceRows | Select-Object -Skip 1) {
        $fields = $row.Split([char]9)
        $name = $fields[0]
        if (-not $programs.Contains($name)) { $programs[$name] = [Collections.Generic.List[object]]::new() }
        $programs[$name].Add([pscustomobject]@{ Path=$(if($fields.Length -gt 7){$fields[7]}else{$name}); Script=$name; Label=$fields[1]; Line=[int]$fields[3]
            Opcode=$fields[4]; Operands=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($fields[5])); JumpTargets=$fields[6] })
    }
    $result = [Collections.Generic.List[string]]::new()
    $result.Add($cutsceneCommandHeader)
    $branchBindings = $memoryBindings.Clone()
    foreach ($program in $programs.Values) {
        $expanded = [Collections.Generic.List[object]]::new()
        foreach ($command in $program) {
            if ($command.Opcode -in @('rungenericnpc','rungenericnpclowindex')) {
                $expanded.Add([pscustomobject]@{ Path=$command.Path; Script=$command.Script; Label=$command.Label
                    Line=$command.Line; Index=$expanded.Count; Opcode='settextid'; Operands=$command.Operands; JumpTargets='' })
                $expanded.Add([pscustomobject]@{ Path=$command.Path; Script=$command.Script; Label=$command.Label
                    Line=$command.Line; Index=$expanded.Count; Opcode='entergenericnpc'; Operands=''; JumpTargets='' })
            } else {
                $command | Add-Member Index $expanded.Count
                $expanded.Add($command)
            }
        }
        $targets = @{}
        foreach ($c in $expanded) { if (-not $targets.ContainsKey($c.Label)) { $targets[$c.Label]=$c.Index } }
        $bindings = @{}
        foreach ($c in $expanded) {
            $parts = @($c.Operands -split ',\s*')
            $binding = $null
            switch ($c.Opcode) {
                'enableallobjects' { $binding=@{Opcode='setdisabledobjects';Arg0='00'} }
                { $_ -in @('jumpifglobalflagset','jumpifitemobtained') } {
                    if (!$branchBindings.ContainsKey($parts[0])) { $branchBindings[$parts[0]] = $parts[0] }
                }
                { $_ -in @('jumpifmemoryeq','jumpifobjectbyteeq') } {
                    $target = $parts[-1]
                    if (-not $targets.ContainsKey($target)) { throw "$($c.Path):$($c.Line): unresolved target $target." }
                    $payload=if($memoryBindings.ContainsKey($parts[0])){$memoryBindings[$parts[0]]}else{$parts[0]}
                    $binding=@{Opcode='jumpifmemoryeq';Arg0=$parts[1].TrimStart('$');Arg1=[string]$targets[$target];Payload=$payload}
                }
                'jumpifmemoryset' {
                    $key=$parts[0]+','+$parts[1]
                    if(!$memoryBindings.ContainsKey($key)){throw "$($c.Path):$($c.Line): unbound memory mask $key."}
                    if(!$targets.ContainsKey($parts[2])){throw "$($c.Path):$($c.Line): unresolved target $($parts[2])."}
                    # $c7 selects scriptFunc_jump_scf only when the mask matches.
                    $binding=@{Opcode='jumpifmemoryeqyieldonmiss';Arg0='01';Arg1=[string]$targets[$parts[2]];Payload=$memoryBindings[$key]}
                }
                { $_ -in @('jumprandom','jumptable_memoryaddress','jumptable_objectbyte') } {
                    $indices = foreach ($target in $c.JumpTargets.Split(',')) {
                        if (-not $targets.ContainsKey($target)) { throw "$($c.Path):$($c.Line): unresolved table target $target." }
                        $targets[$target]
                    }
                    # $c4 uses scriptFunc_jump_scf, unlike the memory and object tables.
                    $selector = if ($c.Opcode -eq 'jumprandom') { 'random-bit' } else { $parts[0] }
                    $opcode = if ($c.Opcode -ne 'jumprandom' -and $yieldOnMemoryJumpTable) { 'jumptablememoryyield' } else { 'jumptablememory' }
                    $binding=@{Opcode=$opcode;Payload=($selector+'|'+($indices -join ','))}
                }
                { $_ -in @('asm15','writeobjectbyte','addobjectbyte') } {
                    if ($actor -eq 'Family' -and $c.Opcode -eq 'writeobjectbyte' -and
                        $c.Operands -match '^Interaction\.textID\+1,\s*>TX_([0-9a-f]{2})[0-9a-f]{2}$') {
                        $binding=@{Opcode='writeobjectbyte';Actor=$actor;Arg0='73';Arg1=$Matches[1]}
                        break
                    }
                    $payload = if ($actor -eq 'Family') { $c.Opcode+' '+$c.Operands } else { $c.Operands }
                    $binding=@{Opcode='native';Payload=$payload}
                }
                'askforsecret' {
                    if ($sourceBindings.ContainsKey($c.Opcode+'|'+$c.Operands)) { break }
                    if ($c.Operands -ne '$ff') { throw "$($c.Path):$($c.Line): expected askforsecret `$ff." }
                    $binding=@{Opcode='nativeyield';Payload='AskAnySecret'}
                }
                'checkcfc0bit' {
                    if ($c.Operands -notmatch '^[0-7]$') { throw "$($c.Path):$($c.Line): unsupported cfc0 bit." }
                    $binding=@{Opcode='checkmemoryeq';Arg0='01';Payload=('cfc0bit'+$c.Operands)}
                }
                'xorcfc0bit' {
                    if ($c.Operands -notin @('0','1','2','3','4','5','6','7')) { throw "$($c.Path):$($c.Line): unsupported cfc0 bit." }
                    $binding=@{Opcode='nativeyield';Payload=('ClearCfc0Bit'+$c.Operands)}
                }
            }
            if($c.Label.StartsWith('__fallthrough')){$binding=@{Opcode='scriptjump';Arg0=[string]$targets[$c.Operands]}}
            $key=$c.Opcode+'|'+$c.Operands
            $scriptKey=$c.Script+'|'+$key
            if($sourceBindings.ContainsKey($scriptKey)){$binding=$sourceBindings[$scriptKey]}
            elseif($sourceBindings.ContainsKey($key)){$binding=$sourceBindings[$key]}
            if ($null -ne $binding) { $bindings[$c.Index.ToString()+'|'+$c.Opcode+'|'+$c.Operands]=$binding }
        }
        $positions = @{}
        if ($actor -eq 'Farore') { foreach ($id in $texts.Keys) { $positions[$id]=2 } }
        $rows = @(ConvertTo-CutsceneCommandRows @($expanded) $actor -texts $texts -animations $animations `
            -symbols $symbols -bindings $bindings -positions $positions -yieldOnJump $yieldOnJump -branchBindings $branchBindings)
        foreach ($row in $rows | Select-Object -Skip 1) { $result.Add($row) }
    }
    return $result
}

function ConvertTo-CutsceneCommandRows {
    param(
        [object[]]$commands,
        [string]$actor,
        [hashtable]$symbols = @{},
        [hashtable]$texts = @{},
        [hashtable]$animations = @{},
        [hashtable]$bindings = @{},
        [hashtable]$positions = @{},
        [bool]$yieldOnJump = $false,
        [hashtable]$externalTargets = @{},
        [hashtable]$branchBindings = @{})
    $targets = @{}
    foreach ($command in $commands) {
        if (-not $targets.ContainsKey($command.Label)) {
            $targets[$command.Label] = $command.Index
        }
    }
    $rows = [Collections.Generic.List[string]]::new()
    $rows.Add($cutsceneCommandHeader)
    foreach ($command in $commands) {
        $where = "$($command.Path):$($command.Line): $($command.Script)/$($command.Label)"
        $operands = @()
        if (-not [string]::IsNullOrWhiteSpace($command.Operands)) {
            $operands = @($command.Operands.Split(',') | ForEach-Object { $_.Trim() })
        }
        $number = {
            param([string]$operand)
            if ($symbols.ContainsKey($operand)) { return [int]$symbols[$operand] }
            if ($operand -match '^\$([0-9a-fA-F]+)$') { return [Convert]::ToInt32($Matches[1], 16) }
            if ($operand -match '^[0-9]+$') { return [int]$operand }
            throw "$where unresolved scalar '$operand'."
        }
        $target = {
            param([string]$operand)
            if ($externalTargets.ContainsKey($operand)) { return $externalTargets[$operand].ToString() }
            if (-not $targets.ContainsKey($operand)) { throw "$where unresolved branch '$operand'." }
            return $targets[$operand].ToString()
        }
        $arity = {
            param([int]$expected)
            if ($operands.Count -ne $expected) {
                throw "$where $($command.Opcode) expects $expected operands, got $($operands.Count)."
            }
        }
        $opcode = $command.Opcode
        $commandActor = ''; $arg0 = ''; $arg1 = ''; $payload = ''
        $bindingKey = "$opcode|$($command.Operands)"
        $instructionKey = "$($command.Index)|$bindingKey"
        if ($bindings.ContainsKey($instructionKey)) { $bindingKey = $instructionKey }
        if ($bindings.ContainsKey($bindingKey)) {
            $binding = $bindings[$bindingKey]
            foreach ($key in $binding.Keys) {
                if ($key -notin @('Opcode', 'Actor', 'Arg0', 'Arg1', 'Payload')) {
                    throw "$where unknown native binding field '$key'."
                }
            }
            $opcode = $binding.Opcode
            $commandActor = $binding.Actor
            $arg0 = $binding.Arg0; $arg1 = $binding.Arg1; $payload = $binding.Payload
        } else {
            switch ($opcode) {
                { $_ -in @('disableinput','enableinput','disablemenu','enablemenu','scriptend','showloadedtext','checktext') } { & $arity 0 }
                { $_ -in @('setdisabledobjectsto11','setdisabledobjectsto91') } {
                    & $arity 0; $arg0 = $opcode.Substring(20); $opcode = 'setdisabledobjects'
                }
                { $_ -in @('initcollisions','makeabuttonsensitive','checkabutton','entergenericnpc') } {
                    & $arity 0; $commandActor = $actor
                }
                'setcollisionradii' {
                    & $arity 2; $commandActor = $actor
                    $arg0 = (& $number $operands[0]).ToString('x2')
                    $arg1 = (& $number $operands[1]).ToString('x2')
                }
                'setanimation' {
                    & $arity 1; $commandActor = $actor
                    $value = & $number $operands[0]
                    if (-not $animations.ContainsKey($value)) { throw "$where unbound animation $value." }
                    $arg0 = $value.ToString('x2'); $payload = $animations[$value]
                }
                { $_ -in @('showtext','showtextlowindex','settextid') } {
                    & $arity 1
                    if ($operands[0] -notmatch '^<?TX_([0-9a-fA-F]{4})$') { throw "$where malformed text operand." }
                    $id = [Convert]::ToInt32($Matches[1],16)
                    if (-not $texts.ContainsKey($id)) { throw "$where unbound text TX_$($id.ToString('x4'))." }
                    $arg0 = $id.ToString('x4'); $payload = $texts[$id]
                    if ($opcode -eq 'settextid') { $commandActor = $actor }
                    else {
                        $opcode = 'showtext'
                        if ($positions.ContainsKey($id)) { $arg1 = $positions[$id].ToString() }
                    }
                }
                'wait' { & $arity 1; $arg0 = (& $number $operands[0]).ToString() }
                { $_ -in @('setglobalflag','orroomflag') } {
                    & $arity 1; $arg0 = (& $number $operands[0]).ToString('x2')
                }
                { $_ -in @('setspeed','setangle','applyspeed') } {
                    & $arity 1; $commandActor = $actor
                    $arg0 = (& $number $operands[0]).ToString('x2')
                }
                'setcoords' {
                    & $arity 2; $commandActor = $actor
                    $arg0 = (& $number $operands[0]).ToString('x2')
                    $arg1 = (& $number $operands[1]).ToString('x2')
                }
                { $_ -in @('jumpifroomflagset','jumpiftradeitemeq','jumpiftextoptioneq') } {
                    & $arity 2
                    $arg0 = (& $number $operands[0]).ToString('x2'); $arg1 = & $target $operands[1]
                }
                { $_ -in @('jumpifitemobtained','jumpifglobalflagset') } {
                    & $arity 2
                    if (!$branchBindings.ContainsKey($operands[0])) { throw "$where unbound $opcode operand '$($operands[0])'." }
                    $payload = $branchBindings[$operands[0]]
                    $arg0 = '01'; $arg1 = & $target $operands[1]
                    $opcode = Resolve-CutscenePredicateOpcode $opcode
                }
                'scriptjump' {
                    & $arity 1; $arg0 = & $target $operands[0]
                    # scriptCmd_jump relocates copied-buffer local targets and
                    # returns without carry. A jump out to ROM still continues.
                    # Conditional branches use scriptFunc_jump_scf instead.
                    if ($yieldOnJump -and -not $externalTargets.ContainsKey($operands[0])) { $opcode = 'scriptjumpyield' }
                }
                'callscript' { & $arity 1; $arg0 = & $target $operands[0] }
                'retscript' { & $arity 0; $opcode = 'return' }
                { $_ -in @('moveup','moveright','movedown','moveleft') } {
                    & $arity 1; $commandActor = $actor
                    $direction = @('moveup','moveright','movedown','moveleft').IndexOf($opcode)
                    if (-not $animations.ContainsKey($direction)) { throw "$where unbound movement animation $direction." }
                    $opcode = 'move'; $arg0 = ($direction * 8).ToString('x2')
                    $arg1 = (& $number $operands[0]).ToString('x2'); $payload = $animations[$direction]
                }
                'getrandombits' {
                    $bytes = Resolve-CutsceneRandomBits $operands $where
                    $commandActor = $actor; $arg0 = $bytes.Arg0; $arg1 = $bytes.Arg1
                }
                { $_ -in @('giveitem','writeobjectbyte') } {
                    & $arity 2
                    if ($opcode -eq 'writeobjectbyte') { $commandActor = $actor }
                    $arg0 = (& $number $operands[0]).ToString('x2')
                    $arg1 = (& $number $operands[1]).ToString('x2')
                }
                { $_ -in @('checkmemoryeq','writememory','checkobjectbyteeq') } {
                    & $arity 2
                    if (-not $symbols.ContainsKey($operands[0])) { throw "$where unbound memory '$($operands[0])'." }
                    $payload = [string]$symbols[$operands[0]]
                    $arg0 = (& $number $operands[1]).ToString('x2')
                    if ($opcode -eq 'checkobjectbyteeq') { $opcode = 'checkmemoryeq' }
                }
                'jumpifmemoryeq' {
                    & $arity 3
                    if (-not $symbols.ContainsKey($operands[0])) { throw "$where unbound memory '$($operands[0])'." }
                    $payload = [string]$symbols[$operands[0]]
                    $arg0 = (& $number $operands[1]).ToString('x2'); $arg1 = & $target $operands[2]
                }
                default { throw "$where unsupported command '$opcode $($command.Operands)'." }
            }
        }
        $rows.Add((New-CutsceneCommandRow $command.Script $command.Index $command.Label $command.Line $opcode $commandActor $arg0 $arg1 $payload))
    }
    return $rows
}
