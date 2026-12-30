# Tries the live tools in the game itself, in one go: makes a test game with a mod folder, saves and settings of
# its own, puts a copy of a save into it, starts it, goes through the steps of tools/live-play/try-tools.mjs, and
# stops it. The results and pictures go into the test game's results folder. The save named is only read.
# Nothing is done while any program runs from a Steam library folder, a game of the player's or a test game.
# start-test-game.ps1 says what else it refuses: too little memory, or saves that aren't its own.
param(
    # A save file to copy: one with a planet that is built on and with the player on it.
    [Parameter(Mandatory)][string]$Save,
    # The test game's folder.
    [string]$Folder = 'live-test/try-tools',
    # A port nothing else uses.
    [int]$Port = 8793,
    # Only these steps, by name with commas between; all when left out.
    [string]$Steps,
    # Leaves the game running afterwards.
    [switch]$KeepRunning
)

$ErrorActionPreference = 'Stop'
$Save = (Resolve-Path $Save).Path
Set-Location $PSScriptRoot
. ./read-env.ps1
. ./steam-programs.ps1
Assert-NoSteamProgram
$Folder = [IO.Path]::GetFullPath($Folder, $PSScriptRoot)
Assert-TestFolder $Folder
$loader = Join-Path $Folder 'BepInEx'
if (-not (Test-Path (Join-Path $loader 'core/BepInEx.dll')))
{
    New-Item -ItemType Directory -Force $loader | Out-Null
    Copy-Item (Join-Path (Get-Setting 'DSP_INSTALL') 'BepInEx/core') $loader -Recurse
}
$documents = Join-Path $Folder 'documents'
./publish-mod.ps1 -BepInEx $loader -Port $Port -DocumentsFolder $documents
if ($LASTEXITCODE)
{
    throw "The mod couldn't be published"
}

$saves = Join-Path $documents 'Dyson Sphere Program/Save'
New-Item -ItemType Directory -Force $saves | Out-Null
$copy = 'try-tools-start'
Copy-Item $Save (Join-Path $saves "$copy.dsv") -Force

$pidFile = Join-Path $Folder 'pid.txt'
Remove-Item $pidFile -ErrorAction Ignore
$results = Join-Path $Folder ('results/{0:yyyy-MM-dd-HHmm}' -f (Get-Date))
try
{
    ./start-test-game.ps1 -Folder $Folder -Save $copy
    $env:DSP_LIVE_SETTINGS = Join-Path $loader 'plugins/dsp-live/live.json'
    node tools/live-play/try-tools.mjs $results @($Steps -split ',' | Where-Object { $_ })
    $code = $LASTEXITCODE
}
finally
{
    $env:DSP_LIVE_SETTINGS = $null
    if (-not $KeepRunning -and (Test-Path $pidFile))
    {
        $game = Get-Process -Id ([int](Get-Content $pidFile)) -ErrorAction Ignore
        if ($game -and $game.ProcessName -eq 'DSPGAME')
        {
            $game | Stop-Process
        }
    }
    # The next start writes this log anew.
    if ((Test-Path $results) -and (Test-Path (Join-Path $Folder 'unity.log')))
    {
        Copy-Item (Join-Path $Folder 'unity.log') $results
    }
}
Write-Host "Results: $results"
exit $code
