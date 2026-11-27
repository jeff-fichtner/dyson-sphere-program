namespace Dsp.Core.Blueprints;

/// <summary>
/// A blueprint as the game stores it: the header shown in the blueprint browser, and the
/// content (areas, buildings, foundations) laid out on the planet's grid.
/// </summary>
public sealed class Blueprint
{
    public BlueprintHeader Header { get; set; } = new();

    /// <summary>The payload's own format number. The game writes 2.</summary>
    public int ContentVersion { get; set; } = 2;

    public int CursorOffsetX { get; set; }
    public int CursorOffsetY { get; set; }
    public int CursorTargetArea { get; set; }
    public int DragBoxSizeX { get; set; } = 1;
    public int DragBoxSizeY { get; set; } = 1;
    public int PrimaryAreaIndex { get; set; }

    public List<BlueprintArea> Areas { get; set; } = [];
    public List<BlueprintBuilding> Buildings { get; set; } = [];

    /// <summary>Foundations (terrain reform) the blueprint lays down. Empty when it lays none.</summary>
    public BlueprintReform Reform { get; set; } = new();
}

public sealed class BlueprintHeader
{
    /// <summary>0 for blueprints made before author and version fields existed; the game writes 1.</summary>
    public int Version { get; set; } = 1;

    /// <summary>How the browser arranges the icons (one icon, two side by side, and so on).</summary>
    public int Layout { get; set; } = 10;

    /// <summary>Up to five icons, as item or signal ids; 0 is no icon.</summary>
    public int[] Icons { get; set; } = [0, 0, 0, 0, 0];

    public DateTime Time { get; set; }
    public string GameVersion { get; set; } = "";
    public string ShortDescription { get; set; } = "";
    public string Author { get; set; } = "";
    public string CustomVersion { get; set; } = "";
    public string ExternalFields { get; set; } = "";
    public string Description { get; set; } = "";
}

public sealed class BlueprintArea
{
    public int Index { get; set; }
    public int ParentIndex { get; set; } = -1;
    public int TropicAnchor { get; set; }
    public int AreaSegments { get; set; } = 200;
    public int AnchorLocalOffsetX { get; set; }
    public int AnchorLocalOffsetY { get; set; }
    public int Width { get; set; } = 1;
    public int Height { get; set; } = 1;
}

/// <summary>
/// One building in a blueprint. Positions are in grid cells relative to its area's anchor.
/// Belts and sorters link to their neighbours by index in the blueprint's building list.
/// </summary>
public sealed class BlueprintBuilding
{
    /// <summary>The building's record format: -102 is current; older blueprints carry -101, -100 or none.</summary>
    public int RecordVersion { get; set; } = -102;

    public int Index { get; set; }
    public int AreaIndex { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float X2 { get; set; }
    public float Y2 { get; set; }
    public float Z2 { get; set; }
    public float Yaw { get; set; }
    public float Yaw2 { get; set; }
    public float Tilt { get; set; }
    public float Tilt2 { get; set; }
    public float Pitch { get; set; }
    public float Pitch2 { get; set; }

    /// <summary>The item that places this building (for example 2303 for an assembling machine Mk.I).</summary>
    public short ItemId { get; set; }

    public short ModelIndex { get; set; }

    /// <summary>The building this one outputs to, by index; -1 for none.</summary>
    public int OutputObjIndex { get; set; } = -1;

    /// <summary>The building this one takes input from, by index; -1 for none.</summary>
    public int InputObjIndex { get; set; } = -1;

    public int OutputToSlot { get; set; }
    public int InputFromSlot { get; set; }
    public int OutputFromSlot { get; set; }
    public int InputToSlot { get; set; }
    public int OutputOffset { get; set; }
    public int InputOffset { get; set; }
    public int RecipeId { get; set; }
    public int FilterId { get; set; }
    public int[] Parameters { get; set; } = [];

    /// <summary>Free text some buildings carry (a sign's text, for example); null when none.</summary>
    public string? Content { get; set; }

    /// <summary>Sorters (items 2011..2019) store a second end point, with tilt and pitch at each end.</summary>
    internal static bool HasTwoEnds(short itemId)
    {
        return itemId is > 2010 and < 2020;
    }

    /// <summary>Belts (items 2001..2009) store a tilt.</summary>
    internal static bool HasTilt(short itemId)
    {
        return itemId is > 2000 and < 2010;
    }
}

public sealed class BlueprintReform
{
    public List<BlueprintReformRect> Rects { get; set; } = [];
    public uint CustomColorMask { get; set; }
    public uint[] CustomColors { get; set; } = new uint[16];
}

public struct BlueprintReformRect
{
    public short X { get; set; }
    public short Y { get; set; }
    public byte Width { get; set; }
    public byte Height { get; set; }

    /// <summary>The foundation's style and colour, packed the way the game packs them.</summary>
    public byte Data { get; set; }

    public byte AreaIndex { get; set; }
}
