# Publishes the MCP server to server/, which Claude Code runs. A running session keeps that
# folder's files open, so building the solution never touches it; publish again after a change
# and start a new session to pick it up.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet publish src/Dsp.Mcp -c Release -o server --nologo -v q
if ($LASTEXITCODE -ne 0)
{
    Write-Host 'FAILED: publish (is a session still running the server? Close it and try again)'
    exit $LASTEXITCODE
}
Write-Host "Published to $(Join-Path $PSScriptRoot 'server')"
