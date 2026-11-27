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
    if (-not (Test-Path .env))
    {
        Write-Host 'FAILED: -Real needs .env with this machine''s locations (copy .env.example)'
        exit 1
    }
    foreach ($line in Get-Content .env)
    {
        if ($line -match '^\s*([A-Z_]+)\s*=\s*(.+?)\s*$')
        {
            [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2])
        }
    }
    Invoke-Step 'real tests' { dotnet test --project tests/Dsp.Real.Tests --no-build }
}

Write-Host 'All checks passed.'
