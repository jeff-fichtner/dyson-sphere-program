# Publishes the MCP server to server/, which Claude Code runs. Sessions that are running it keep the
# build they started with; a session started afterwards gets this one.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
. ./read-env.ps1
$staged = Join-Path $PSScriptRoot 'src/Dsp.Mcp/obj/publish'
$server = Join-Path $PSScriptRoot 'server'
if (Test-Path $staged)
{
    Remove-Item $staged -Recurse
}
dotnet publish src/Dsp.Mcp -c Release -o $staged --nologo -v q
if ($LASTEXITCODE -ne 0)
{
    Write-Host 'FAILED: publish'
    exit $LASTEXITCODE
}
./build-game-code.ps1 -To $staged -Configuration Release
if ($LASTEXITCODE -ne 0)
{
    Write-Host 'FAILED: build of the game code part'
    exit $LASTEXITCODE
}

New-Item -ItemType Directory -Force $server | Out-Null
# What an earlier publish moved aside goes once no session has it open.
Get-ChildItem $server -Filter '*.old' | Remove-Item -ErrorAction SilentlyContinue
$stamp = Get-Date -Format 'yyyyMMddHHmmss'
foreach ($file in Get-ChildItem $staged -File -Recurse)
{
    $to = Join-Path $server ([IO.Path]::GetRelativePath($staged, $file.FullName))
    if (Test-Path $to)
    {
        if ((Get-FileHash $file.FullName).Hash -eq (Get-FileHash $to).Hash)
        {
            continue
        }
        # A running session keeps its file open: that one can't be overwritten, but it can be moved aside.
        Move-Item $to "$to.$stamp.old"
    }
    New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null
    Copy-Item $file.FullName $to
}
Write-Host "Published to $server"
