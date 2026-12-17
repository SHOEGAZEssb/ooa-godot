param(
    [string]$Disassembly = (Join-Path $PSScriptRoot '..\external\oracles-disasm'),
    [string]$Rom,
    [string]$SeasonsRom,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\assets\oracle'),
    [switch]$SkipBuild,
    [switch]$RequireNative,
    [switch]$Force,
    [ValidateRange(1, 32)][int]$Workers = [Math]::Min(4, [Environment]::ProcessorCount),
    [switch]$Profile,
    [switch]$Verify,
    [ValidateRange(0, 86400)][int]$TimeoutSeconds = 0
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Resolve-OracleRom.ps1')
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if ($RequireNative -and $output.TrimEnd('/','\') -ne [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../assets/oracle'))) {
    throw '-RequireNative needs the project output directory to publish the offline contract.'
}

# use the pinned symbols even when the caller provides a matching cartridge image.
$agesBuild = Resolve-OracleRom -Game ages -RequireSymbols
$seasonsBuild = Resolve-OracleRom -Game seasons -RequireSymbols
$ages = if ($Rom) { Resolve-OracleRom -Rom $Rom } else { $agesBuild }
$seasons = if ($SeasonsRom) { Resolve-OracleRom -Game seasons -Rom $SeasonsRom } else { $seasonsBuild }
if (!$SkipBuild) {
    & dotnet build (Join-Path $PSScriptRoot 'OracleImporter/OracleImporter.csproj') -p:Optimize=true --nologo -v:q
    if ($LASTEXITCODE) { throw "Importer build failed ($LASTEXITCODE)." }
}
$arguments = @(
    (Join-Path $PSScriptRoot 'OracleImporter/bin/Debug/net10.0/Oracles.Importer.dll')
    'import'
    $PSScriptRoot
    (Resolve-Path -LiteralPath $Disassembly).Path
    $ages
    $seasons
    [IO.Path]::ChangeExtension($agesBuild, '.sym')
    [IO.Path]::ChangeExtension($seasonsBuild, '.sym')
    $output
    $Workers
    if ($Force) { '--force' }
    if ($Profile) { '--profile' }
    if ($Verify) { '--verify' }
)
if (!$TimeoutSeconds) {
    & dotnet @arguments
    if ($LASTEXITCODE) { throw "C# importer failed ($LASTEXITCODE)." }
    return
}

$start = [Diagnostics.ProcessStartInfo]::new('dotnet')
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
if ($null -eq $start.ArgumentList) {
    # Windows PowerShell 5.1 has no ArgumentList. Paths are absolute, with no trailing separators.
    $start.Arguments = ($arguments | ForEach-Object { '"' + ([string]$_).TrimEnd('\') + '"' }) -join ' '
} else {
    foreach ($value in $arguments) { $start.ArgumentList.Add([string]$value) }
}
$process = [Diagnostics.Process]::Start($start)
try {
    if (!$process.WaitForExit($TimeoutSeconds * 1000)) {
        $process.Kill()
        $process.WaitForExit()
        throw "C# importer timed out after $TimeoutSeconds seconds."
    }
    if ($process.ExitCode) { throw "C# importer failed ($($process.ExitCode))." }
}
finally { $process.Dispose() }
