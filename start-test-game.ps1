# Starts a second copy of the game with a mod folder, saves and settings of its own, waits until its live
# control answers, and loads a save when one is named. publish-mod.ps1 -BepInEx … -Port … -DocumentsFolder …
# makes the folder ready first. Prints the process id, which is what to stop it by.
param(
    # The test game's folder: it holds BepInEx, and gets unity.log and pid.txt.
    [Parameter(Mandatory)][string]$Folder,
    # A save in the test game's own documents folder.
    [string]$Save,
    # What has to be free before the game starts: about 4 GB for the game and 4 GB for everything else.
    [double]$FreeGigabytes = 8,
    [int]$WaitSeconds = 240
)

$ErrorActionPreference = 'Stop'
. $PSScriptRoot/read-env.ps1
$game = Join-Path (Get-Setting 'DSP_INSTALL') 'DSPGAME.exe'
$Folder = (Resolve-Path $Folder).Path
$loader = Join-Path $Folder 'BepInEx/core/BepInEx.Preloader.dll'
$settingsFile = Join-Path $Folder 'BepInEx/plugins/dsp-live/live.json'
foreach ($needed in $game, $loader, $settingsFile)
{
    if (-not (Test-Path $needed))
    {
        throw "$needed doesn't exist"
    }
}
$settings = Get-Content $settingsFile -Raw | ConvertFrom-Json
if (-not $settings.documentsFolder)
{
    throw "$settingsFile names no documentsFolder, so this game would use the player's own saves; publish the mod with -DocumentsFolder"
}
$address = "http://127.0.0.1:$($settings.port)"

function Test-Answering
{
    try
    {
        return (Invoke-RestMethod "$address/health" -TimeoutSec 2).game -eq 'Dyson Sphere Program'
    }
    catch
    {
        return $false
    }
}

if (Test-Answering)
{
    throw "A game already answers at $address"
}
$free = (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB
if ($free -lt $FreeGigabytes)
{
    throw ('{0:0.0} GB of memory is free and {1:0.0} is needed, so the game was not started' -f $free, $FreeGigabytes)
}

$log = Join-Path $Folder 'unity.log'
$started = Start-Process $game -PassThru -WorkingDirectory (Split-Path $game) -ArgumentList @(
    '--doorstop-enable', 'true', '--doorstop-target', "`"$loader`"",
    '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720', '-logFile', "`"$log`"")
$started.PriorityClass = 'BelowNormal'
$started.Id | Set-Content (Join-Path $Folder 'pid.txt')

$end = (Get-Date).AddSeconds($WaitSeconds)
while (-not (Test-Answering))
{
    if ($started.HasExited)
    {
        throw "The game closed while it was starting; $log says why"
    }
    if ((Get-Date) -gt $end)
    {
        throw "The game (process $($started.Id)) runs, but its live control didn't answer within $WaitSeconds seconds; $log and BepInEx/LogOutput.log say why"
    }
    Start-Sleep -Milliseconds 500
}

if ($Save)
{
    $call = @{ jsonrpc = '2.0'; id = 1; method = 'tools/call'; params = @{ name = 'load_game'; arguments = @{ name = $Save } } }
    $answer = Invoke-RestMethod "$address/mcp" -Method Post -ContentType 'application/json' -TimeoutSec 600 `
        -Headers @{ Authorization = "Bearer $($settings.token)" } -Body ($call | ConvertTo-Json -Depth 5)
    $problem = $answer.error.message ?? ($answer.result.isError ? $answer.result.content[0].text : $null)
    if ($problem)
    {
        throw "The game runs (process $($started.Id)) but didn't load ${Save}: $problem"
    }
}
$started.Id
