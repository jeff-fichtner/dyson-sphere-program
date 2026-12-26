# Builds the live control mod and puts it into a BepInEx folder: the game's own, or another one for a test game.
# The tools go in beside the ones in use, so a running game takes them with the reload_tools tool. The host
# and the protocol are loaded for good, so a change to those needs the game closed.
param(
    # The BepInEx folder to publish into; the game's own when left out.
    [string]$BepInEx,
    # The port the mod listens on; DSP_LIVE_PORT when left out.
    [int]$Port,
    # A folder for this game's saves, blueprints and options instead of the player's own.
    [string]$DocumentsFolder
)

$ErrorActionPreference = 'Stop'
# The game reads these from its settings while it runs in a folder of its own, so they are written in full.
if ($BepInEx)
{
    $BepInEx = [IO.Path]::GetFullPath($BepInEx, $PWD.Path)
}
if ($DocumentsFolder)
{
    $DocumentsFolder = [IO.Path]::GetFullPath($DocumentsFolder, $PWD.Path)
}
Set-Location $PSScriptRoot
. ./read-env.ps1

$install = Get-Setting 'DSP_INSTALL'
$token = Get-Setting 'DSP_LIVE_TOKEN'
if (-not $Port)
{
    $Port = [int](Get-Setting 'DSP_LIVE_PORT')
}
if (-not $BepInEx)
{
    $BepInEx = Join-Path $install 'BepInEx'
}
if (-not (Test-Path (Join-Path $BepInEx 'core/BepInEx.dll')))
{
    throw "There is no BepInEx in $BepInEx"
}

# Each build of the tools has its own name: the game's runtime gives back the library it has when a name comes twice.
$build = Get-Date -Format 'yyyyMMddHHmmss'
dotnet build src/Dsp.Live.Host -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet build src/Dsp.Live.Tools -c Release --nologo -v q -p:ToolsBuild=$build
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$plugin = Join-Path $BepInEx 'plugins/dsp-live'
$tools = Join-Path $BepInEx 'dsp-live-tools'
New-Item -ItemType Directory -Force $plugin, $tools | Out-Null

$hostChanged = $false
foreach ($file in 'Dsp.Live.Host.dll', 'Dsp.Live.Protocol.dll')
{
    $from = "src/Dsp.Live.Host/bin/Release/$file"
    $to = Join-Path $plugin $file
    if ((Test-Path $to) -and (Get-FileHash $from).Hash -eq (Get-FileHash $to).Hash)
    {
        continue
    }
    if (Test-Path $to)
    {
        # A running game keeps its file open: that one can't be overwritten, but it can be moved aside.
        Get-ChildItem $plugin -Filter "$file.*.old" | Remove-Item -ErrorAction SilentlyContinue
        Move-Item $to "$to.$build.old"
    }
    Copy-Item $from $to
    $hostChanged = $true
}

$settings = [ordered]@{ port = $Port; token = $token; toolsFolder = $tools }
if ($DocumentsFolder)
{
    $settings.documentsFolder = $DocumentsFolder
}
$settings | ConvertTo-Json | Set-Content (Join-Path $plugin 'live.json')

Copy-Item "src/Dsp.Live.Tools/bin/Release/Dsp.Live.Tools$build.dll", "src/Dsp.Live.Tools/bin/Release/Dsp.Live.Tools$build.pdb" $tools
Remove-Item "src/Dsp.Live.Tools/bin/Release/Dsp.Live.Tools2*"
Get-ChildItem $tools -Filter 'Dsp.Live.Tools*' | Sort-Object Name -Descending | Select-Object -Skip 6 | Remove-Item

Write-Host "Published tools $build to $BepInEx"
if ($hostChanged)
{
    Write-Host 'The host changed: it is in use from the next start of the game.'
}
else
{
    Write-Host 'The host is unchanged: reload_tools takes the new tools into a running game.'
}
