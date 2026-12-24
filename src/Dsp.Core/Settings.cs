namespace Dsp.Core;

/// <summary>
/// Locations on this machine, all from environment variables. A missing or wrong one stops
/// the program with the setting's name; nothing falls back to a guess.
/// </summary>
public sealed class Settings
{
    /// <summary>The game install folder, holding DSPGAME.exe.</summary>
    public required string Install { get; init; }

    /// <summary>The game's blueprint folder.</summary>
    public required string GameBlueprints { get; init; }

    /// <summary>This repo's blueprints folder (library, wip, imported).</summary>
    public required string RepoBlueprints { get; init; }

    /// <summary>Where extracted game data is written and read.</summary>
    public required string GameData { get; init; }

    /// <summary>The game's save folder (.dsv files).</summary>
    public required string Saves { get; init; }

    /// <summary>Where edited copies of saves are written: a folder outside the game's save folder.</summary>
    public required string EditedSaves { get; init; }

    public string DataFolder => Path.Combine(Install, "DSPGAME_Data");

    public static Settings FromEnvironment()
    {
        return FromVariables(Environment.GetEnvironmentVariable);
    }

    public static Settings FromVariables(Func<string, string?> variable)
    {
        var install = RequiredFolder(variable, "DSP_INSTALL");
        if (!File.Exists(Path.Combine(install, "DSPGAME.exe")))
        {
            throw new SettingsException($"DSP_INSTALL ({install}) holds no DSPGAME.exe");
        }
        var saves = RequiredFolder(variable, "DSP_SAVE_DIR");
        var editedSaves = RequiredFolder(variable, "DSP_EDITED_SAVE_DIR");
        var fromSaves = Path.GetRelativePath(saves, editedSaves);
        if (!Path.IsPathRooted(fromSaves) && fromSaves.Split(Path.DirectorySeparatorChar)[0] != "..")
        {
            throw new SettingsException($"DSP_EDITED_SAVE_DIR ({editedSaves}) is the game's save folder or inside it; edited saves go to a folder of their own");
        }
        return new Settings
        {
            Install = install,
            GameBlueprints = RequiredFolder(variable, "DSP_BLUEPRINT_DIR"),
            RepoBlueprints = RequiredFolder(variable, "DSP_REPO_BLUEPRINTS"),
            GameData = RequiredFolder(variable, "DSP_GAME_DATA"),
            Saves = saves,
            EditedSaves = editedSaves,
        };
    }

    /// <summary>The installed build, from the last line of the game's own version list.</summary>
    public string InstalledGameVersion()
    {
        var path = Path.Combine(Install, "Updates", "Versions.txt");
        if (!File.Exists(path))
        {
            throw new SettingsException($"DSP_INSTALL ({Install}) has no Updates/Versions.txt to read the game build from");
        }
        var last = File.ReadLines(path).Last(l => l.Trim().Length > 0);
        return last.Split(',')[0].Trim().TrimStart('﻿');
    }

    public string GameDataFile(string gameVersion)
    {
        return Path.Combine(GameData, $"game-{gameVersion}.json");
    }

    private static string RequiredFolder(Func<string, string?> variable, string name)
    {
        var value = variable(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new SettingsException($"{name} is not set");
        }
        if (!Directory.Exists(value))
        {
            throw new SettingsException($"{name} ({value}) is not a folder");
        }
        return Path.GetFullPath(value);
    }
}

public sealed class SettingsException(string message) : Exception(message);
