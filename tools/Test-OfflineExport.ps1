param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$Ages,
    [Parameter(Mandatory)][string]$Seasons
)

$ErrorActionPreference = 'Stop'
$executablePath = (Resolve-Path -LiteralPath $Executable).Path
$previousAppData = $env:APPDATA
$profileRoot = [IO.Directory]::CreateTempSubdirectory('oracles-export-')
function Invoke-OfflineLaunch([string[]]$Expected, [string]$Arguments = '') {
    $stdout = Join-Path $profileRoot.FullName 'stdout.log'
    $stderr = Join-Path $profileRoot.FullName 'stderr.log'
    $process = Start-Process -FilePath $executablePath -WindowStyle Hidden -PassThru `
        -ArgumentList "--headless --quit-after 480 $Arguments" `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    if (-not $process.WaitForExit(90000)) {
        $process.Kill($true)
        throw 'Offline launch timed out.'
    }
    $process.WaitForExit()
    $log = [IO.File]::ReadAllText($stdout) + [IO.File]::ReadAllText($stderr)
    $missing = $Expected | Where-Object { -not $log.Contains($_) }
    if ($process.ExitCode -ne 0 -or $missing -or $log -match '(?m)^(ERROR|WARNING):') {
        # keep repeated frame errors out of PowerShell's exception formatter.
        $previewLength = [Math]::Min(4096, $log.Length)
        Write-Host $log.Substring(0, $previewLength)
        throw "Expected '$Expected' from the Windows export ($Arguments). Exit $($process.ExitCode)."
    }
}

try {
    $env:APPDATA = $profileRoot.FullName
    $content = Join-Path $env:APPDATA 'Godot/app_userdata/oracle-of-ages/content'
    Invoke-OfflineLaunch 'ROM setup ready.' '-- --game=seasons'
    # stage remembered paths only. The exported application must create and mount the pack itself.
    [void][IO.Directory]::CreateDirectory($content)
    $active = Join-Path $content 'active.json'
    @{
        Generation = [guid]::NewGuid()
        Ages = (Resolve-Path -LiteralPath $Ages).Path
        Seasons = (Resolve-Path -LiteralPath $Seasons).Path
        KeepCopies = $false
    } | ConvertTo-Json | Set-Content -LiteralPath $active -Encoding utf8
    $mounted = 'Verified local game data mounted.'
    Invoke-OfflineLaunch $mounted
    $state = Get-Content -LiteralPath $active -Raw | ConvertFrom-Json
    $pack = Join-Path $content "$(([guid]$state.Generation).ToString('N')).zip"
    $digest = (Get-FileHash -LiteralPath $pack).Hash
    if (Get-ChildItem -LiteralPath $content -Filter '*.gbc') { throw 'Unexpected ROM retention.' }
    $state.Ages = $null
    $state.Seasons = $null
    $state | ConvertTo-Json | Set-Content -LiteralPath $active -Encoding utf8
    foreach ($game in 'Ages', 'Seasons') {
        $id = $game.ToLowerInvariant()
        if ($env:RELEASE_TAG -ceq 'v0.0.8') {
            # this tag predates the session diagnostic. Require its game-specific scene to finish loading.
            Invoke-OfflineLaunch @($mounted, "Completed load for: 'res://scenes/$id/gameplay.tscn'") "--verbose -- --game=$id"
        } else {
            Invoke-OfflineLaunch @($mounted, "Gameplay session ready for $game.") "-- --game=$id"
        }
    }
    if ((Get-FileHash -LiteralPath $pack).Hash -ne $digest) { throw 'Compatible content changed on launch.' }
    [IO.File]::WriteAllText($pack, 'corrupt')
    Invoke-OfflineLaunch 'ROM setup ready.'
    Write-Host 'Offline export passed clean setup, installation, both direct launches and damage detection.'
}
finally {
    $env:APPDATA = $previousAppData
    $profileRoot.Delete($true)
}
