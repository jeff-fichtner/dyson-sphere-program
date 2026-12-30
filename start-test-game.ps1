# Starts a second copy of the game with a mod folder, saves and settings of its own, waits until its live
# control answers, and loads a save when one is named, once the game says its saves are in that folder. The
# game stays out of the player's way: a window behind the others, without sound, below normal priority. The mod
# keeps it from reporting to the player's Steam account or the Milky Way. publish-mod.ps1 -BepInEx … -Port … -DocumentsFolder …
# makes the folder ready first. It isn't started while any program runs from a Steam library folder. Prints the process id, which is what to stop it by.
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
. $PSScriptRoot/steam-programs.ps1
$game = Join-Path (Get-Setting 'DSP_INSTALL') 'DSPGAME.exe'
$Folder = (Resolve-Path $Folder).Path
Assert-TestFolder $Folder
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
foreach ($name in 'port', 'token', 'toolsFolder')
{
    if (-not $settings.$name)
    {
        throw "$settingsFile has no $name, so the mod wouldn't start; publish it again"
    }
}
# The game takes a relative folder from where it runs, not from here.
if (-not [IO.Path]::IsPathFullyQualified($settings.documentsFolder))
{
    throw "documentsFolder in $settingsFile is not a full path: '$($settings.documentsFolder)'; publish the mod again"
}
if ([IO.Path]::GetFullPath($settings.documentsFolder).TrimEnd('\', '/') -eq [Environment]::GetFolderPath('MyDocuments').TrimEnd('\', '/'))
{
    throw "documentsFolder in $settingsFile is the player's own Documents folder; publish the mod with another one"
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
Assert-NoSteamProgram
$free = (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB
if ($free -lt $FreeGigabytes)
{
    throw ('{0:0.0} GB of memory is free and {1:0.0} is needed, so the game was not started' -f $free, $FreeGigabytes)
}

# The game applies its options over the command line's, so the window and the sound are set there.
$documents = Join-Path $settings.documentsFolder 'Dyson Sphere Program'
$optionsFile = Join-Path $documents 'options.xml'
$options = [xml]'<Options><CurrentVersion><VersionNumber>6</VersionNumber></CurrentVersion></Options>'
if (Test-Path $optionsFile)
{
    $options.Load($optionsFile)
}
else
{
    New-Item -ItemType Directory -Force $documents | Out-Null
}
$quiet = @(
    @('Video', 'ResolutionWidth', '1280'), @('Video', 'ResolutionHeight', '720'), @('Video', 'DisplayMode', '3'), @('Video', 'MaxFPS', '30'), @('Video', 'VSync', '0'),
    @('Audio', 'GameMainVolume', '0'),
    @('Gameplay', 'DataUploadToTheMilkyWay', '2'), @('Gameplay', 'BackgroundPause', '0'))
foreach ($setting in $quiet)
{
    $part, $name, $value = $setting
    $place = $options.DocumentElement
    foreach ($step in $part, $name)
    {
        $next = $place.SelectSingleNode($step) ?? $place.AppendChild($options.CreateElement($step))
        $place = $next
    }
    $place.InnerText = $value
}
$options.Save($optionsFile)

$window = Add-Type -PassThru -Namespace TestGame -Name Window -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
'@
function Move-Behind
{
    $started.Refresh()
    if (-not $started.HasExited)
    {
        # The game raises its own priority while it starts.
        $started.PriorityClass = 'BelowNormal'
    }
    if (-not $started.HasExited -and $started.MainWindowHandle -ne [IntPtr]::Zero)
    {
        # To the bottom (1), with its size and place kept and without being made the active window.
        $window::SetWindowPos($started.MainWindowHandle, [IntPtr]1, 0, 0, 0, 0, 0x0001 -bor 0x0002 -bor 0x0010) | Out-Null
    }
}

function Invoke-Tool([string]$Name, $Arguments)
{
    $call = @{ jsonrpc = '2.0'; id = 1; method = 'tools/call'; params = @{ name = $Name; arguments = $Arguments } }
    $answer = Invoke-RestMethod "$address/mcp" -Method Post -ContentType 'application/json' -TimeoutSec 600 `
        -Headers @{ Authorization = "Bearer $($settings.token)" } -Body ($call | ConvertTo-Json -Depth 5)
    $problem = $answer.error.message ?? ($answer.result.isError ? $answer.result.content[0].text : $null)
    if ($problem)
    {
        throw "$Name didn't work in the game (process $($started.Id)): $problem"
    }
    return $answer.result.content[0].text
}

$log = Join-Path $Folder 'unity.log'
# Started outside Steam, the game closes unless it is told its number there. The mod reads the settings checked above.
$surroundings = @{ SteamAppId = '1366540'; SteamGameId = '1366540'; DSP_LIVE_CONFIG = $settingsFile }
$started = Start-Process $game -PassThru -Environment $surroundings -WorkingDirectory (Split-Path $game) -ArgumentList @(
    '--doorstop-enable', 'true', '--doorstop-target', "`"$loader`"",
    '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720', '-logFile', "`"$log`"")
$proven = $false
try
{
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
            throw "The game's live control didn't answer within $WaitSeconds seconds, so the game was stopped; $log and BepInEx/LogOutput.log say why"
        }
        Move-Behind
        Start-Sleep -Milliseconds 500
    }
    Move-Behind

    if (-not (Invoke-RestMethod "$address/health").nothingGoesOut)
    {
        throw "The mod in $Folder would let this game report to the player's Steam account and the Milky Way, so the game was stopped; publish the mod again"
    }
    $used = (Invoke-Tool 'get_value' @{ path = 'GameConfig.gameSaveFolder' } | ConvertFrom-Json).value
    $own = Join-Path $documents 'Save'
    if (-not $used -or [IO.Path]::GetFullPath($used).TrimEnd('\', '/') -ne [IO.Path]::GetFullPath($own).TrimEnd('\', '/'))
    {
        throw "The game keeps its saves in '$used' and not in $own, so it was stopped before it loaded one"
    }
    $proven = $true
}
finally
{
    # Until it is proven to keep to itself, the game may be on the player's own saves and account.
    if (-not $proven -and -not $started.HasExited)
    {
        Stop-Process -Id $started.Id
    }
}

if ($Save)
{
    Invoke-Tool 'load_game' @{ name = $Save } | Out-Null
    Move-Behind
}
$started.Id
