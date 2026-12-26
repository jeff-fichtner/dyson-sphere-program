# Dot-sourced by the scripts that start a test game, after read-env.ps1. Get-SteamProgram gives every program that runs from a Steam
# library folder, whatever it is: the player's own game goes before a test game.
function Get-SteamProgram
{
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction Ignore).SteamPath
    $list = $steam ? (Join-Path $steam 'steamapps/libraryfolders.vdf') : $null
    if (-not $list -or -not (Test-Path $list))
    {
        throw "Steam's list of library folders wasn't found, so nothing can tell whether the player is in a game"
    }
    $libraries = @($steam) + @(Select-String -Path $list -Pattern '^\s*"path"\s+"(.+)"\s*$' | ForEach-Object { $_.Matches[0].Groups[1].Value -replace '\\\\', '\' })
    $common = @($libraries | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $_ 'steamapps/common')) + '\' } | Sort-Object -Unique)
    # Get-Process doesn't tell the path of a program that runs with more rights than this one; Windows does.
    $windows = Add-Type -PassThru -Namespace TestGame -Name Programs -MemberDefinition @'
[DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int id);
[DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
[DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, uint flags, System.Text.StringBuilder name, ref int size);
public static string PathOf(int id)
{
    const uint QueryLimitedInformation = 0x1000;
    var process = OpenProcess(QueryLimitedInformation, false, id);
    if (process == IntPtr.Zero)
    {
        return null;
    }
    var name = new System.Text.StringBuilder(32768);
    var size = name.Capacity;
    var isKnown = QueryFullProcessImageName(process, 0, name, ref size);
    CloseHandle(process);
    return isKnown ? name.ToString() : null;
}
'@
    foreach ($process in Get-Process)
    {
        $path = $windows::PathOf($process.Id)
        if ($path -and ($common | Where-Object { $path.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) }))
        {
            [pscustomobject]@{ Id = $process.Id; Name = $process.ProcessName; Path = $path }
        }
    }
}

# A test game's folder is written to freely, so it can't be the game's own, nor one whose documents folder is the player's.
function Assert-TestFolder([string]$Folder)
{
    $full = [IO.Path]::GetFullPath($Folder).TrimEnd('\', '/') + '\'
    $install = [IO.Path]::GetFullPath((Get-Setting 'DSP_INSTALL')).TrimEnd('\', '/') + '\'
    $own = [Environment]::GetFolderPath('MyDocuments').TrimEnd('\', '/') + '\'
    if ($full.StartsWith($install, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path (Join-Path $full 'DSPGAME.exe')))
    {
        throw "$Folder is the game's own folder; a test game needs one of its own"
    }
    if ("$($full)documents\".StartsWith($own, [StringComparison]::OrdinalIgnoreCase))
    {
        throw "The test game's documents would lie in the player's own Documents folder; name another folder than $Folder"
    }
}

function Assert-NoSteamProgram
{
    $running = @(Get-SteamProgram)
    if ($running.Count -gt 0)
    {
        throw "A program runs from a Steam library folder, so no test game is started: $(($running | ForEach-Object { "$($_.Name) ($($_.Id))" }) -join ', ')"
    }
}
