# Builds the part that runs the installed game's own code (src/Dsp.GameCode) and puts it in game-code/
# in each folder given, beside the program that uses it. It builds against the game's files, so
# DSP_INSTALL has to be set.
param(
    [Parameter(Mandatory)][string[]]$To,
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug'
)

$ErrorActionPreference = 'Stop'
dotnet build (Join-Path $PSScriptRoot 'Dsp.Game.slnx') -c $Configuration -warnaserror --nologo -v q
if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}
$built = Join-Path $PSScriptRoot "src/Dsp.GameCode/bin/$Configuration/net10.0/Dsp.GameCode.dll"
foreach ($folder in $To)
{
    $part = Join-Path $folder 'game-code'
    New-Item -ItemType Directory -Force $part | Out-Null
    Copy-Item $built $part
}
