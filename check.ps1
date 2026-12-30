# The check gate: formatting, a build with warnings as errors, and the unit tests.
# -Real also runs the suite against this machine's game and blueprints, with the locations in .env.
param([switch]$Real)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Invoke-Step([string]$name, [scriptblock]$step)
{
    Write-Host "== $name"
    & $step
    if ($LASTEXITCODE -ne 0)
    {
        Write-Host "FAILED: $name"
        exit $LASTEXITCODE
    }
}

Invoke-Step 'format' { dotnet format Dsp.slnx --verify-no-changes }
Invoke-Step 'build' { dotnet build Dsp.slnx -warnaserror --nologo -v q }
Invoke-Step 'unit tests' { dotnet test --project tests/Dsp.Core.Tests --no-build }

if ($Real)
{
    . ./read-env.ps1
    Invoke-Step 'live mod format' { dotnet format Dsp.Live.slnx --verify-no-changes }
    Invoke-Step 'live mod build' { dotnet build Dsp.Live.slnx -warnaserror --nologo -v q }
    Invoke-Step 'game code format' { dotnet format Dsp.Game.slnx --verify-no-changes }
    Invoke-Step 'game code build' { ./build-game-code.ps1 -To src/Dsp.Mcp/bin/Debug/net10.0 }
    Invoke-Step 'live tools on saves build' { ./build-game-code.ps1 -To tests/Dsp.Real.Tests/bin/Debug/net10.0 -LiveTools }
    Invoke-Step 'real tests' { dotnet test --project tests/Dsp.Real.Tests --no-build }
}

Write-Host 'All checks passed.'
