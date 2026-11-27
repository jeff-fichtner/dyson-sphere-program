using System.Reflection;
using System.Text;
using Dsp.Core.Saves;

namespace Dsp.Extract;

/// <summary>What a save has researched: the recipes it has unlocked.</summary>
public sealed record SaveProgress(SaveHeader Header, long GameTick, int HistoryVersion, IReadOnlySet<int> RecipesUnlocked);

/// <summary>
/// Reads a save as far as its research history, past the achievements and preferences that come
/// before it. Achievement data and preferences are read by the installed game's own code, loaded
/// from its assembly; the history's opening list (the unlocked recipes) is read here.
/// </summary>
public sealed class SaveProgressReader
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, SaveProgressReader> Loaded = new(StringComparer.OrdinalIgnoreCase);

    private readonly Assembly _game;
    private readonly Type _prefs;
    private readonly IReadOnlyDictionary<int, string> _achievementData;

    private SaveProgressReader(string managed, IReadOnlyDictionary<int, string> achievementData)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            var path = Path.Combine(managed, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        _game = Assembly.LoadFrom(Path.Combine(managed, "Assembly-CSharp.dll"));
        _prefs = _game.GetType("GamePrefsData") ?? throw new InvalidOperationException("The game's code has no GamePrefsData");
        _achievementData = achievementData;
        GiveTheGameAnEmptyItemTable();
    }

    /// <summary>
    /// The game's preferences reader checks the items in the control panel's filter against its item
    /// table, which outside the game it would load through the engine and fail. An empty table, made
    /// without running the engine's constructors and marked alive, lets that check pass; the filter's
    /// contents are not used here.
    /// </summary>
    private void GiveTheGameAnEmptyItemTable()
    {
        var tableType = _game.GetType("ItemProtoSet") ?? throw new InvalidOperationException("The game's code has no ItemProtoSet");
        var protoType = _game.GetType("ItemProto") ?? throw new InvalidOperationException("The game's code has no ItemProto");
        var table = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(tableType);
        Field(tableType, "dataArray").SetValue(table, Array.CreateInstance(protoType, 0));
        Field(tableType, "dataIndices").SetValue(table, new Dictionary<int, int>());
        Field(tableType, "m_CachedPtr").SetValue(table, (IntPtr)1);
        var items = _game.GetType("LDB")?.GetField("_items", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The game's code has no LDB._items");
        items.SetValue(null, table);
    }

    private static FieldInfo Field(Type type, string name)
    {
        for (var t = type; t is not null; t = t.BaseType)
        {
            if (t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is { } field)
            {
                return field;
            }
        }
        throw new InvalidOperationException($"The game's {type.Name} has no field {name}");
    }

    /// <summary>
    /// The reader for an installed game. <paramref name="achievementData"/> names, by achievement
    /// id, the game class that holds each achievement's saved data (from the game's own tables).
    /// </summary>
    public static SaveProgressReader For(string install, IReadOnlyDictionary<int, string> achievementData)
    {
        var managed = Path.Combine(install, "DSPGAME_Data", "Managed");
        lock (Gate)
        {
            if (!Loaded.TryGetValue(managed, out var reader))
            {
                reader = new SaveProgressReader(managed, achievementData);
                Loaded[managed] = reader;
            }
            return reader;
        }
    }

    public SaveProgress Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var r = new BinaryReader(stream, Encoding.UTF8);
        var header = SaveHeaderReader.Read(r, path, out _, withScreenshot: false);
        if (header.Galaxy is null)
        {
            throw new InvalidDataException($"{header.Name} is too old to hold its research where this reader looks (header version {header.HeaderVersion})");
        }
        var gameTick = r.ReadInt64();
        lock (Gate)
        {
            SkipAchievements(r, header.Name);
            var prefs = Activator.CreateInstance(_prefs)!;
            try
            {
                _prefs.GetMethod("Import", [typeof(BinaryReader)])!.Invoke(prefs, [r]);
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                throw new InvalidDataException($"{header.Name}: the game's own code couldn't read its preferences ({ex.InnerException.GetType().Name}: {ex.InnerException.Message})", ex.InnerException);
            }
        }
        var historyVersion = r.ReadInt32();
        var count = r.ReadInt32();
        if (count is < 0 or > 10000)
        {
            throw new InvalidDataException($"{header.Name}: its research history lists {count} recipes, which isn't plausible; the save's layout isn't what this reader expects");
        }
        var recipes = new HashSet<int>();
        for (var i = 0; i < count; i++)
        {
            recipes.Add(r.ReadInt32());
        }
        return new SaveProgress(header, gameTick, historyVersion, recipes);
    }

    private void SkipAchievements(BinaryReader r, string save)
    {
        r.ReadInt32();
        var count = r.ReadInt32();
        for (var i = 0; i < count; i++)
        {
            var id = r.ReadInt32();
            if (!_achievementData.TryGetValue(id, out var className))
            {
                throw new InvalidDataException($"{save}: achievement {id} has saved data of a kind the game's tables don't name");
            }
            var type = _game.GetType(className) ?? throw new InvalidDataException($"{save}: the game's code has no {className}");
            var data = Activator.CreateInstance(type)!;
            type.GetMethod("Import", [typeof(BinaryReader)])!.Invoke(data, [r]);
        }
    }
}
