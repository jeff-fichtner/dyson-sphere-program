# Reads this machine's settings from .env into the environment, for the other scripts to dot-source.
if (-not (Test-Path (Join-Path $PSScriptRoot '.env')))
{
    throw 'There is no .env with this machine''s settings (copy .env.example)'
}
foreach ($line in Get-Content (Join-Path $PSScriptRoot '.env'))
{
    if ($line -match '^\s*([A-Z_]+)\s*=\s*(.+?)\s*$')
    {
        [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2])
    }
}

function Get-Setting([string]$name)
{
    $value = [Environment]::GetEnvironmentVariable($name)
    if ([string]::IsNullOrWhiteSpace($value))
    {
        throw "$name is not set in .env (see .env.example)"
    }
    return $value
}
