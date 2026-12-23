using System.Text;

namespace Dsp.Extract;

/// <summary>
/// Passes over a part's fields in the order the save holds them, either filling them from the save's
/// bytes or writing them back. A record states its layout once and is read and written by it, so the
/// two can't drift apart.
/// </summary>
internal sealed class SaveFields
{
    /// <summary>More entries than any list in a save holds; a count above it is a misread.</summary>
    private const int MaxCount = 64 << 20;

    private readonly BinaryReader? _reader;
    private readonly BinaryWriter? _writer;

    private SaveFields(BinaryReader? reader, BinaryWriter? writer, int detail)
    {
        _reader = reader;
        _writer = writer;
        Detail = detail;
    }

    /// <summary>The number from outside the part that its layout depends on (see <see cref="SavePartLocation.Detail"/>).</summary>
    public int Detail { get; }

    public static T Read<T>(byte[] bytes, SavePartLocation location) where T : ISaveRecord, new()
    {
        using var stream = new MemoryStream(bytes);
        using var reader = new BinaryReader(stream, Encoding.UTF8);
        var part = new T();
        part.Layout(new SaveFields(reader, null, location.Detail));
        if (stream.Position != stream.Length)
        {
            throw new InvalidDataException($"{location.Name}: reading it stopped {stream.Length - stream.Position} bytes before its end");
        }
        return part;
    }

    public static byte[] Write(ISaveRecord part, SavePartLocation location)
    {
        using var stream = new MemoryStream(checked((int)(location.End - location.Start)) + 1024);
        using var writer = new BinaryWriter(stream, Encoding.UTF8);
        part.Layout(new SaveFields(null, writer, location.Detail));
        writer.Flush();
        return stream.ToArray();
    }

    public void Bool(ref bool value)
    {
        if (_reader is not null)
        {
            value = _reader.ReadBoolean();
        }
        else
        {
            _writer!.Write(value);
        }
    }

    public void Byte(ref byte value)
    {
        if (_reader is not null)
        {
            value = _reader.ReadByte();
        }
        else
        {
            _writer!.Write(value);
        }
    }

    public void Short(ref short value)
    {
        if (_reader is not null)
        {
            value = _reader.ReadInt16();
        }
        else
        {
            _writer!.Write(value);
        }
    }

    public void UShort(ref ushort value)
    {
        if (_reader is not null)
        {
            value = _reader.ReadUInt16();
        }
        else
        {
            _writer!.Write(value);
        }
    }

    public void Int(ref int value)
    {
        if (_reader is not null)
        {
            value = _reader.ReadInt32();
        }
        else
        {
            _writer!.Write(value);
        }
    }

    public void UInt(ref uint value)
    {
        if (_reader is not null)
        {
            value = _reader.ReadUInt32();
        }
        else
        {
            _writer!.Write(value);
        }
    }

    public void Long(ref long value)
    {
        if (_reader is not null)
        {
            value = _reader.ReadInt64();
        }
        else
        {
            _writer!.Write(value);
        }
    }

    public void Float(ref float value)
    {
        if (_reader is not null)
        {
            value = _reader.ReadSingle();
        }
        else
        {
            _writer!.Write(value);
        }
    }

    public void Double(ref double value)
    {
        if (_reader is not null)
        {
            value = _reader.ReadDouble();
        }
        else
        {
            _writer!.Write(value);
        }
    }

    public void Text(ref string value)
    {
        if (_reader is not null)
        {
            value = _reader.ReadString();
        }
        else
        {
            _writer!.Write(value);
        }
    }

    public void Vector(ref Vector3f value)
    {
        Float(ref value.X);
        Float(ref value.Y);
        Float(ref value.Z);
    }

    public void Rotation(ref Rotation value)
    {
        Float(ref value.X);
        Float(ref value.Y);
        Float(ref value.Z);
        Float(ref value.W);
    }

    /// <summary>Bytes no edit looks into, kept as they are.</summary>
    public void Raw(ref byte[] value, long length)
    {
        if (_reader is not null)
        {
            value = _reader.ReadBytes(checked((int)length));
            if (value.Length != length)
            {
                throw new EndOfStreamException("A part of the save ends before its fields do");
            }
        }
        else
        {
            _writer!.Write(value);
        }
    }

    /// <summary>Everything from here to the part's end, kept as it is.</summary>
    public void Rest(ref byte[] value)
    {
        Raw(ref value, _reader is null ? value.Length : _reader.BaseStream.Length - _reader.BaseStream.Position);
    }

    public void Ints(ref int[] value, int count)
    {
        if (_reader is not null)
        {
            value = new int[Checked(count)];
        }
        for (var i = 0; i < count; i++)
        {
            Int(ref value[i]);
        }
    }

    /// <summary>A count, then that many whole numbers.</summary>
    public void CountedInts(ref int[] value)
    {
        Ints(ref value, Count(value.Length));
    }

    /// <summary>A count in one byte, then that many whole numbers.</summary>
    public void ByteCountedInts(ref int[] value)
    {
        Ints(ref value, ByteCount(value.Length));
    }

    /// <summary>A count in one byte, then that many numbers of two bytes each.</summary>
    public void ByteCountedShorts(ref int[] value)
    {
        var count = ByteCount(value.Length);
        if (_reader is not null)
        {
            value = new int[count];
        }
        for (var i = 0; i < count; i++)
        {
            var item = checked((short)value[i]);
            Short(ref item);
            value[i] = item;
        }
    }

    public int Count(int current)
    {
        Int(ref current);
        return Checked(current);
    }

    /// <summary>A count, then that many records.</summary>
    public void Counted<T>(ref List<T> records) where T : ISaveRecord, new()
    {
        Records(ref records, Count(records.Count));
    }

    public void Records<T>(ref List<T> records, int count) where T : ISaveRecord, new()
    {
        Records(ref records, count, record => record.Layout(this));
    }

    /// <summary>Records whose layout also depends on something outside them, which <paramref name="layout"/> knows.</summary>
    public void Records<T>(ref List<T> records, int count, Action<T> layout) where T : new()
    {
        if (_reader is not null)
        {
            records = new List<T>(Checked(count));
            for (var i = 0; i < count; i++)
            {
                records.Add(new T());
            }
        }
        foreach (var record in records)
        {
            layout(record);
        }
    }

    private int ByteCount(int current)
    {
        var count = checked((byte)current);
        Byte(ref count);
        return count;
    }

    private static int Checked(int count)
    {
        if (count is < 0 or > MaxCount)
        {
            throw new InvalidDataException($"A list in the save has {count} entries, which isn't plausible; its layout isn't the one expected");
        }
        return count;
    }
}

/// <summary>Something in a save whose layout is stated once, for reading and for writing.</summary>
internal interface ISaveRecord
{
    void Layout(SaveFields f);
}

internal struct Vector3f
{
    public float X;
    public float Y;
    public float Z;
}

internal struct Rotation
{
    public float X;
    public float Y;
    public float Z;
    public float W;
}
