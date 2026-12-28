$ErrorActionPreference = 'Stop'
$env:OOA_ROM_BUILD_BASH = '/usr/bin/bash'
# Import and verification workers must reuse the same Bash installation.
"OOA_ROM_BUILD_BASH=$env:OOA_ROM_BUILD_BASH" | Out-File -FilePath $env:GITHUB_ENV -Append -Encoding utf8
. (Join-Path $PSScriptRoot 'Resolve-OracleRom.ps1')
$rom = Resolve-OracleRom -Game ages -RequireSymbols -LockTimeoutSeconds 0
$null = Resolve-OracleRom -Game seasons -RequireSymbols -LockTimeoutSeconds 0
"ORACLES_ROM=$rom" | Out-File -FilePath $env:GITHUB_ENV -Append -Encoding utf8
