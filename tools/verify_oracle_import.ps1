param(
    [string]$Disassembly = (Join-Path $PSScriptRoot '..\external\oracles-disasm'),
    [string]$Rom,
    [ValidateRange(1, 2)][int]$Workers = 2,
    [ValidateRange(0, 86400)][int]$TimeoutSeconds = 600,
    [switch]$RequireParallel
)

$ErrorActionPreference = 'Stop'
if ($RequireParallel -and $Workers -lt 2) { throw '-RequireParallel requires two workers.' }
$project = Split-Path $PSScriptRoot -Parent
$tests = Join-Path $PSScriptRoot 'OracleImporter.Tests/OracleImporter.Tests.csproj'
& (Join-Path $PSScriptRoot 'verify_source_ownership.ps1') -Project $project
& (Join-Path $PSScriptRoot 'OracleImporter.Tests/Test-SourceOwnership.ps1')
& (Join-Path $PSScriptRoot 'OracleImporter.Tests/Test-OracleRom.ps1')
& dotnet build $tests -t:Rebuild -p:Optimize=true --nologo --warnaserror
if ($LASTEXITCODE) { throw "Importer test build failed ($LASTEXITCODE)." }
& dotnet run --project $tests --configuration Debug --no-build -- --verify-import-source $Disassembly
if ($LASTEXITCODE) { throw "Importer unit tests failed ($LASTEXITCODE)." }
& (Join-Path $PSScriptRoot 'import_oracles.ps1') -Disassembly $Disassembly -Rom $Rom `
    -Workers $Workers -TimeoutSeconds $TimeoutSeconds -SkipBuild -Verify
