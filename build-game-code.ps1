# Builds the part that runs the installed game's own code (src/Dsp.GameCode) and puts it in game-code/
# in each folder given, beside the program that uses it. It builds against the game's files, so
# DSP_INSTALL has to be set. With -LiveTools, the live mod's tools and what calls them on a save go into
# live-tools/ in those folders too; the mod has to be built first (Dsp.Live.slnx).
param(
    [Parameter(Mandatory)][string[]]$To,
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [switch]$LiveTools
)

$ErrorActionPreference = 'Stop'
dotnet build (Join-Path $PSScriptRoot 'Dsp.Game.slnx') -c $Configuration -warnaserror --nologo -v q
if ($LASTEXITCODE -ne 0)
{
    exit $LASTEXITCODE
}
$parts = @{ 'game-code' = @("src/Dsp.GameCode/bin/$Configuration/net10.0/Dsp.GameCode.dll") }
if ($LiveTools)
{
    $parts['live-tools'] = @(
        "src/Dsp.Live.Protocol/bin/$Configuration/netstandard2.0/Dsp.Live.Protocol.dll",
        "src/Dsp.Live.Tools/bin/$Configuration/Dsp.Live.Tools.dll",
        "tests/Dsp.Live.Saves/bin/$Configuration/net10.0/Dsp.Live.Saves.dll"
    )
}
foreach ($folder in $To)
{
    foreach ($part in $parts.Keys)
    {
        $target = Join-Path $folder $part
        New-Item -ItemType Directory -Force $target | Out-Null
        foreach ($file in $parts[$part])
        {
            Copy-Item (Join-Path $PSScriptRoot $file) $target
        }
    }
}
