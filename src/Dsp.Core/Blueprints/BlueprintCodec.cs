using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Dsp.Core.Blueprints;

/// <summary>
/// Reads and writes blueprint strings in the game's format:
/// <c>BLUEPRINT:</c> header fields, a quote, the gzip payload in base64, a quote, and the
/// checksum of everything before that second quote.
/// </summary>
public static class BlueprintCodec
{
    /// <summary>What every blueprint's text starts with.</summary>
    public const string Prefix = "BLUEPRINT:";

    public static Blueprint Parse(string text)
    {
        if (!text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new BlueprintFormatException("does not start with BLUEPRINT:");
        }
        var firstQuote = text.IndexOf('"');
        var lastQuote = text.LastIndexOf('"');
        if (firstQuote < 0 || lastQuote < firstQuote + 32)
        {
            throw new BlueprintFormatException("has no payload between quotes");
        }
        var signature = text[(lastQuote + 1)..].TrimEnd();
        if (signature.Length < 32)
        {
            throw new BlueprintFormatException("has no checksum after the payload");
        }
        var expected = Md5F.Compute(text[..lastQuote]);
        if (!string.Equals(expected, signature[..32], StringComparison.Ordinal))
        {
            throw new BlueprintFormatException($"checksum {signature[..32]} does not match its content ({expected})");
        }

        var blueprint = new Blueprint { Header = ParseHeaderFields(text[Prefix.Length..firstQuote]) };
        var compressed = Convert.FromBase64String(text[(firstQuote + 1)..lastQuote]);
        using var input = new MemoryStream(compressed);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var payload = new MemoryStream();
        gzip.CopyTo(payload);
        payload.Position = 0;
        using var reader = new BinaryReader(payload);
        ReadContent(reader, blueprint);
        return blueprint;
    }

    /// <summary>The header alone, without checking the checksum or reading the payload.</summary>
    public static BlueprintHeader ParseHeader(string text)
    {
        if (!text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new BlueprintFormatException("does not start with BLUEPRINT:");
        }
        var firstQuote = text.IndexOf('"');
        if (firstQuote < 0)
        {
            throw new BlueprintFormatException("has no payload");
        }
        return ParseHeaderFields(text[Prefix.Length..firstQuote]);
    }

    /// <summary>The checksum at the end of a blueprint string; two blueprints with the same one hold the same content.</summary>
    public static string Signature(string text)
    {
        var lastQuote = text.LastIndexOf('"');
        return lastQuote < 0 ? "" : text[(lastQuote + 1)..].Trim();
    }

    public static string Write(Blueprint blueprint)
    {
        var payload = WriteContentBytes(blueprint);
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal))
        {
            gzip.Write(payload);
        }
        var signed = new StringBuilder();
        signed.Append(HeaderString(blueprint.Header));
        signed.Append(Convert.ToBase64String(compressed.ToArray()));
        var checksum = Md5F.Compute(signed.ToString());
        signed.Append('"');
        signed.Append(checksum);
        return signed.ToString();
    }

    /// <summary>The uncompressed payload, exactly as the game's export would write it.</summary>
    public static byte[] WriteContentBytes(Blueprint blueprint)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            WriteContent(writer, blueprint);
        }
        return stream.ToArray();
    }

    /// <summary>The uncompressed payload of a blueprint string, as stored.</summary>
    public static byte[] ReadContentBytes(string text)
    {
        var firstQuote = text.IndexOf('"');
        var lastQuote = text.LastIndexOf('"');
        using var input = new MemoryStream(Convert.FromBase64String(text[(firstQuote + 1)..lastQuote]));
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var payload = new MemoryStream();
        gzip.CopyTo(payload);
        return payload.ToArray();
    }

    private static BlueprintHeader ParseHeaderFields(string fields)
    {
        var parts = fields.Split(',');
        if (parts.Length < 12)
        {
            throw new BlueprintFormatException($"header has {parts.Length} fields, at least 12 expected");
        }
        var header = new BlueprintHeader
        {
            Version = ParseInt(parts[0]),
            Layout = ParseInt(parts[1]),
            Icons = [ParseInt(parts[2]), ParseInt(parts[3]), ParseInt(parts[4]), ParseInt(parts[5]), ParseInt(parts[6])],
            Time = new DateTime(long.Parse(parts[8], CultureInfo.InvariantCulture)),
            GameVersion = parts[9],
            ShortDescription = Uri.UnescapeDataString(parts[10]),
        };
        if (header.Version >= 1)
        {
            if (parts.Length < 15)
            {
                throw new BlueprintFormatException($"version {header.Version} header has {parts.Length} fields, 15 expected");
            }
            header.Author = Uri.UnescapeDataString(parts[11]);
            header.CustomVersion = Uri.UnescapeDataString(parts[12]);
            header.ExternalFields = Uri.UnescapeDataString(parts[13]);
            header.Description = Uri.UnescapeDataString(parts[14]);
        }
        else
        {
            header.Description = Uri.UnescapeDataString(parts[11]);
        }
        return header;
    }

    private static int ParseInt(string s)
    {
        return int.Parse(s, CultureInfo.InvariantCulture);
    }

    /// <summary>The header as the game writes it (always the current version), ending with the opening quote.</summary>
    private static string HeaderString(BlueprintHeader h)
    {
        var icons = h.Icons.Length == 5 ? h.Icons : throw new BlueprintFormatException("a header has exactly five icons");
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Prefix}1,{h.Layout},{icons[0]},{icons[1]},{icons[2]},{icons[3]},{icons[4]},0,{h.Time.Ticks},{h.GameVersion}," +
            $"{Uri.EscapeDataString(h.ShortDescription)},{Uri.EscapeDataString(h.Author)},{Uri.EscapeDataString(h.CustomVersion)}," +
            $"{Uri.EscapeDataString(h.ExternalFields)},{Uri.EscapeDataString(h.Description)}\"");
    }

    private static void ReadContent(BinaryReader r, Blueprint bp)
    {
        bp.ContentVersion = r.ReadInt32();
        bp.CursorOffsetX = r.ReadInt32();
        bp.CursorOffsetY = r.ReadInt32();
        bp.CursorTargetArea = r.ReadInt32();
        bp.DragBoxSizeX = r.ReadInt32();
        bp.DragBoxSizeY = r.ReadInt32();
        bp.PrimaryAreaIndex = r.ReadInt32();
        int areaCount = r.ReadByte();
        if (areaCount > 64 || bp.PrimaryAreaIndex < -1 || bp.PrimaryAreaIndex > areaCount)
        {
            throw new BlueprintFormatException($"{areaCount} areas with primary area {bp.PrimaryAreaIndex}");
        }
        bp.Areas = [];
        for (var i = 0; i < areaCount; i++)
        {
            bp.Areas.Add(new BlueprintArea
            {
                Index = r.ReadSByte(),
                ParentIndex = r.ReadSByte(),
                TropicAnchor = r.ReadInt16(),
                AreaSegments = r.ReadInt16(),
                AnchorLocalOffsetX = r.ReadInt16(),
                AnchorLocalOffsetY = r.ReadInt16(),
                Width = r.ReadInt16(),
                Height = r.ReadInt16(),
            });
        }
        var buildingCount = r.ReadInt32();
        if (buildingCount is < 0 or > 1048576)
        {
            throw new BlueprintFormatException($"{buildingCount} buildings");
        }
        bp.Buildings = new List<BlueprintBuilding>(buildingCount);
        for (var i = 0; i < buildingCount; i++)
        {
            bp.Buildings.Add(ReadBuilding(r));
        }
        bp.Reform = new BlueprintReform();
        if (bp.ContentVersion >= 2)
        {
            r.ReadInt32();
            if (r.ReadByte() != 0)
            {
                ReadReform(r, bp.Reform);
            }
        }
    }

    private static BlueprintBuilding ReadBuilding(BinaryReader r)
    {
        var b = new BlueprintBuilding();
        var first = r.ReadInt32();
        if (first <= -101)
        {
            b.RecordVersion = first <= -102 ? -102 : -101;
            b.Index = r.ReadInt32();
            b.ItemId = r.ReadInt16();
            b.ModelIndex = r.ReadInt16();
            b.AreaIndex = r.ReadSByte();
            b.X = r.ReadSingle();
            b.Y = r.ReadSingle();
            b.Z = r.ReadSingle();
            b.Yaw = r.ReadSingle();
            if (BlueprintBuilding.HasTilt(b.ItemId))
            {
                b.Tilt = r.ReadSingle();
                b.Tilt2 = b.Tilt;
                (b.X2, b.Y2, b.Z2, b.Yaw2) = (b.X, b.Y, b.Z, b.Yaw);
            }
            else if (BlueprintBuilding.HasTwoEnds(b.ItemId))
            {
                b.Tilt = r.ReadSingle();
                b.Pitch = r.ReadSingle();
                b.X2 = r.ReadSingle();
                b.Y2 = r.ReadSingle();
                b.Z2 = r.ReadSingle();
                b.Yaw2 = r.ReadSingle();
                b.Tilt2 = r.ReadSingle();
                b.Pitch2 = r.ReadSingle();
            }
            else
            {
                (b.X2, b.Y2, b.Z2, b.Yaw2) = (b.X, b.Y, b.Z, b.Yaw);
            }
            ReadLinks(r, b);
            if (b.RecordVersion == -102 && r.ReadInt32() > 0)
            {
                b.Content = r.ReadString();
            }
            return b;
        }
        if (first <= -100)
        {
            b.RecordVersion = -100;
            b.Index = r.ReadInt32();
        }
        else
        {
            b.RecordVersion = 0;
            b.Index = first;
        }
        b.AreaIndex = r.ReadSByte();
        b.X = r.ReadSingle();
        b.Y = r.ReadSingle();
        b.Z = r.ReadSingle();
        b.X2 = r.ReadSingle();
        b.Y2 = r.ReadSingle();
        b.Z2 = r.ReadSingle();
        b.Yaw = r.ReadSingle();
        b.Yaw2 = r.ReadSingle();
        if (b.RecordVersion == -100)
        {
            b.Tilt = r.ReadSingle();
        }
        b.ItemId = r.ReadInt16();
        b.ModelIndex = r.ReadInt16();
        ReadLinks(r, b);
        return b;
    }

    private static void ReadLinks(BinaryReader r, BlueprintBuilding b)
    {
        b.OutputObjIndex = r.ReadInt32();
        b.InputObjIndex = r.ReadInt32();
        b.OutputToSlot = r.ReadSByte();
        b.InputFromSlot = r.ReadSByte();
        b.OutputFromSlot = r.ReadSByte();
        b.InputToSlot = r.ReadSByte();
        b.OutputOffset = r.ReadSByte();
        b.InputOffset = r.ReadSByte();
        b.RecipeId = r.ReadInt16();
        b.FilterId = r.ReadInt16();
        var count = r.ReadInt16();
        b.Parameters = new int[count];
        for (var i = 0; i < count; i++)
        {
            b.Parameters[i] = r.ReadInt32();
        }
    }

    private static void ReadReform(BinaryReader r, BlueprintReform reform)
    {
        r.ReadByte();
        var count = r.ReadInt32();
        if (count is < 0 or > 2930400)
        {
            throw new BlueprintFormatException($"{count} foundation rectangles");
        }
        for (var i = 0; i < count; i++)
        {
            r.ReadByte();
            reform.Rects.Add(new BlueprintReformRect
            {
                X = r.ReadInt16(),
                Y = r.ReadInt16(),
                Width = r.ReadByte(),
                Height = r.ReadByte(),
                Data = r.ReadByte(),
                AreaIndex = r.ReadByte(),
            });
        }
        reform.CustomColorMask = r.ReadUInt32();
        var colorCount = r.ReadInt32();
        reform.CustomColors = new uint[16];
        for (var i = 0; i < colorCount; i++)
        {
            var color = r.ReadUInt32();
            if (i < 16)
            {
                reform.CustomColors[i] = color;
            }
        }
    }

    private static void WriteContent(BinaryWriter w, Blueprint bp)
    {
        w.Write(2);
        w.Write(bp.CursorOffsetX);
        w.Write(bp.CursorOffsetY);
        w.Write(bp.CursorTargetArea);
        w.Write(bp.DragBoxSizeX);
        w.Write(bp.DragBoxSizeY);
        w.Write(bp.PrimaryAreaIndex);
        w.Write((byte)bp.Areas.Count);
        foreach (var a in bp.Areas)
        {
            w.Write((sbyte)a.Index);
            w.Write((sbyte)a.ParentIndex);
            w.Write((short)a.TropicAnchor);
            w.Write((short)a.AreaSegments);
            w.Write((short)a.AnchorLocalOffsetX);
            w.Write((short)a.AnchorLocalOffsetY);
            w.Write((short)a.Width);
            w.Write((short)a.Height);
        }
        w.Write(bp.Buildings.Count);
        foreach (var b in bp.Buildings)
        {
            WriteBuilding(w, b);
        }
        w.Write(1);
        if (bp.Reform.Rects.Count == 0)
        {
            w.Write((byte)0);
            return;
        }
        w.Write((byte)1);
        w.Write((byte)0);
        w.Write(bp.Reform.Rects.Count);
        foreach (var rect in bp.Reform.Rects)
        {
            w.Write((byte)0);
            w.Write(rect.X);
            w.Write(rect.Y);
            w.Write(rect.Width);
            w.Write(rect.Height);
            w.Write(rect.Data);
            w.Write(rect.AreaIndex);
        }
        w.Write(bp.Reform.CustomColorMask);
        var colors = bp.Reform.CustomColorMask != 0 ? bp.Reform.CustomColors : [];
        w.Write(colors.Length);
        foreach (var c in colors)
        {
            w.Write(c);
        }
    }

    private static void WriteBuilding(BinaryWriter w, BlueprintBuilding b)
    {
        w.Write(-102);
        w.Write(b.Index);
        w.Write(b.ItemId);
        w.Write(b.ModelIndex);
        w.Write((sbyte)b.AreaIndex);
        w.Write(b.X);
        w.Write(b.Y);
        w.Write(b.Z);
        w.Write(b.Yaw);
        if (BlueprintBuilding.HasTilt(b.ItemId))
        {
            w.Write(b.Tilt);
        }
        else if (BlueprintBuilding.HasTwoEnds(b.ItemId))
        {
            w.Write(b.Tilt);
            w.Write(b.Pitch);
            w.Write(b.X2);
            w.Write(b.Y2);
            w.Write(b.Z2);
            w.Write(b.Yaw2);
            w.Write(b.Tilt2);
            w.Write(b.Pitch2);
        }
        w.Write(b.OutputObjIndex);
        w.Write(b.InputObjIndex);
        w.Write((sbyte)b.OutputToSlot);
        w.Write((sbyte)b.InputFromSlot);
        w.Write((sbyte)b.OutputFromSlot);
        w.Write((sbyte)b.InputToSlot);
        w.Write((sbyte)b.OutputOffset);
        w.Write((sbyte)b.InputOffset);
        w.Write((short)b.RecipeId);
        w.Write((short)b.FilterId);
        w.Write((short)b.Parameters.Length);
        foreach (var p in b.Parameters)
        {
            w.Write(p);
        }
        if (string.IsNullOrEmpty(b.Content))
        {
            w.Write(0);
            return;
        }
        w.Write(b.Content.Length);
        w.Write(b.Content);
    }
}

public sealed class BlueprintFormatException(string message) : Exception($"Blueprint {message}");
