$pincerSource = Read-ImportText (Join-Path $Disassembly 'object_code/common/enemies/pincer.s')
if ($pincerSource -notmatch '(?ms)^pincer_state1:.*?ld b,\$04.*?checkBEnemySlotsAvailable.*?Enemy.enabled.*?objectCopyPosition.*?pincer_setChildRelatedObj1.*?enemyDelete' -or
    $pincerSource -notmatch '(?ms)^pincer_body:.*?ld a,\$09.*?enemySetAnimation.*?Object.id.*?enemyDelete.*?Enemy.angle.*?Enemy.invincibilityCounter.*?cp \$0b') {
    throw 'object_code/common/enemies/pincer.s: four-slot allocation, head extension/cooldown, or body lifetime contract changed.'
}

foreach ($pack in @(
    @{Name='ages'; Bytes=$romBytes; Symbols=$agesSymbols; Root=$destination},
    @{Name='seasons'; Bytes=$seasonsRomBytes; Symbols=$seasonsSymbols; Root=(Split-Path $previewDestination -Parent)}
)) {
    $spawn = Read-MenuRomBytes $pack 'pincer_state1' 8
    $wait = Read-MenuRomBytes $pack 'pincer_head_state9' 2
    $extend = Read-MenuRomBytes $pack 'pincer_head_stateB' 21
    $retract = Read-MenuRomBytes $pack 'pincer_head_stateD' 12
    $body = Read-MenuRomBytes $pack 'pincer_body@state8' 24
    if ($spawn[0] -ne 0x06 -or $spawn[1] -ne 4 -or $spawn[7] -ne 0x45 -or $wait[0] -ne 0x0e -or
        $extend[6] -ne 0xc6 -or $extend[8] -ne 0xfe -or $extend[19] -ne 0x36 -or
        $retract[10] -ne 0x36 -or $body[22] -ne 0x3e) {
        throw "$($pack.Name): ENEMY_PINCER allocation, extension, cooldown or body instructions changed."
    }

    # only Ages checks water and allocates INTERAC_SPLASH after tryToBreakTile.
    $length = $pack.Symbols['pincer_head_stateB'] - $pack.Symbols['pincer_head_stateA']
    $emerge = Read-MenuRomBytes $pack 'pincer_head_stateA' $length
    $splashY = 0
    if ($length -eq 60 -and $emerge[32] -eq 0x30 -and $emerge[39] -eq 0x36 -and
        $emerge[40] -eq 3 -and $emerge[41] -eq 0x01 -and $emerge[42] -eq 0) {
        $splashY = [int]$emerge[43] - 256
    } elseif ($length -ne 42 -or $emerge[32] -ne 0xc6) {
        throw "$($pack.Name): ENEMY_PINCER emergence sequence changed."
    }
    $values = @($spawn[1],$wait[1],$extend[7],$extend[9],$extend[20],$retract[11],$body[23],$splashY)
    Write-GeneratedTable((Join-Path $pack.Root 'metadata/pincer.tsv'), @(
        "# slots`tapproach-distance`textend-step`textend-limit`thold-updates`tcooldown-updates`tbody-animation`tsplash-y-offset`tsource",
        (($values + 'object_code/common/enemies/pincer.s:enemyCode45') -join "`t")))
}
