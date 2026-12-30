# Builds the chores and puts them into a BepInEx folder: the keys that place miners, turrets, launchers and receivers.
# The game has to be closed: it keeps the plugin's file open.
param(
    # The BepInEx folder to publish into. It is always named, so that no game gets the chores by accident.
    [Parameter(Mandatory)]
    [string]$BepInEx
)

$ErrorActionPreference = 'Stop'
$BepInEx = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($BepInEx)
Set-Location $PSScriptRoot
. ./read-env.ps1
$null = Get-Setting 'DSP_INSTALL'

if (-not (Test-Path (Join-Path $BepInEx 'core/BepInEx.dll')))
{
    throw "There is no BepInEx in $BepInEx"
}

dotnet build src/Dsp.Chores.Mod -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$plugin = Join-Path $BepInEx 'plugins/dsp-chores'
New-Item -ItemType Directory -Force $plugin | Out-Null
Copy-Item 'src/Dsp.Chores.Mod/bin/Release/Dsp.Chores.Mod.dll', 'src/Dsp.Chores.Mod/bin/Release/Dsp.Chores.dll' $plugin
Write-Host "The chores are in $plugin"
