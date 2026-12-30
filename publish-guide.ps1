# Builds the guide and puts it into a BepInEx folder: the panel that says what to do next, and the playbook it judges by.
# The game has to be closed: it keeps the plugin's file open.
param(
    # The BepInEx folder to publish into. It is always named, so that no game gets the guide by accident.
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

dotnet build src/Dsp.Guide.Mod -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$plugin = Join-Path $BepInEx 'plugins/dsp-guide'
$book = Join-Path $plugin 'playbook.json'
if ((Test-Path $book) -and (Get-FileHash $book).Hash -ne (Get-FileHash 'src/Dsp.Guide.Mod/bin/Release/playbook.json').Hash)
{
    # The playbook is there to be edited: what was changed in it is kept beside the new one.
    $kept = "$book.$(Get-Date -Format 'yyyyMMddHHmmss').bak"
    Copy-Item $book $kept
    Write-Host "The playbook there was another one; it is kept as $kept"
}
New-Item -ItemType Directory -Force $plugin | Out-Null
Copy-Item 'src/Dsp.Guide.Mod/bin/Release/Dsp.Guide.Mod.dll', 'src/Dsp.Guide.Mod/bin/Release/Dsp.Guide.dll', 'src/Dsp.Guide.Mod/bin/Release/playbook.json' $plugin
Write-Host "The guide is in $plugin"
