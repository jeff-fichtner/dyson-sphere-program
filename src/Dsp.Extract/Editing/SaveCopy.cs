using Dsp.Core.Saves;

namespace Dsp.Extract;

/// <summary>
/// A save opened for a changed copy. Its parts are read when they are asked for, and what is written
/// is the save's own bytes with only the parts that changed put in their place. The save itself is
/// only ever read.
/// </summary>
internal sealed class SaveCopy
{
    private const int BlockBytes = 1 << 20;

    private readonly string _path;
    private readonly (long Length, DateTime Written) _seen;
    private readonly Dictionary<SavePartLocation, ISaveRecord> _open = [];

    private SaveCopy(string path, (long Length, DateTime Written) seen, SaveProgress progress, SaveMap map)
    {
        _path = path;
        _seen = seen;
        Progress = progress;
        Map = map;
    }

    public SaveProgress Progress { get; }

    public SaveMap Map { get; }

    public long Length => _seen.Length;

    /// <summary>Reads the save in full, so a save the reader can't follow to its end is refused here.</summary>
    public static SaveCopy Open(SaveProgressReader reader, string path)
    {
        var seen = Look(path);
        var (progress, map) = reader.ReadWithMap(path);
        return new SaveCopy(path, seen, progress, map);
    }

    /// <summary>A part's values, to read or to change. It is proven to write back unchanged when it is first opened.</summary>
    public T Part<T>(SavePartKind kind, int planet = 0) where T : ISaveRecord
    {
        var location = Map.Find(kind, planet);
        if (!_open.TryGetValue(location, out var part))
        {
            part = SavePartTypes.ReadProven(ReadBytes(location), location);
            _open[location] = part;
        }
        return (T)part;
    }

    /// <summary>
    /// Writes the save to a new file with every opened part written from its values, and returns the
    /// parts that differ from the save's, each with where it lies in the save and how long it is in
    /// the new file.
    /// </summary>
    public IReadOnlyList<(SavePartLocation Location, long NewLength)> Write(string target)
    {
        using var source = OpenRead(_path);
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.ReadWrite);
        var changed = new List<(SavePartLocation, long)>();
        foreach (var (location, part) in _open.OrderBy(o => o.Key.Start))
        {
            var bytes = SaveFields.Write(part, location);
            CopyUpTo(source, output, location.Start);
            output.Write(bytes);
            source.Position = location.End;
            if (!bytes.AsSpan().SequenceEqual(ReadBytes(location)))
            {
                changed.Add((location, bytes.LongLength));
            }
        }
        CopyUpTo(source, output, source.Length);
        output.Position = SaveHeaderReader.SizeOffset;
        output.Write(BitConverter.GetBytes(output.Length));
        if (Look(_path) != _seen)
        {
            throw new IOException($"{Path.GetFileName(_path)} was written to while it was being copied (the game may have saved over it); nothing was made of it");
        }
        return changed;
    }

    /// <summary>
    /// Compares the new file with the save byte for byte everywhere but in the changed parts and the
    /// size the header records, and returns how many bytes that is.
    /// </summary>
    public long CompareRest(string target, IReadOnlyList<(SavePartLocation Location, long NewLength)> changed)
    {
        using var source = OpenRead(_path);
        using var written = OpenRead(target);
        var compared = 0L;
        void Compare(long upTo)
        {
            var left = new byte[BlockBytes];
            var right = new byte[BlockBytes];
            while (source.Position < upTo)
            {
                var at = source.Position;
                var length = (int)Math.Min(BlockBytes, upTo - at);
                source.ReadExactly(left, 0, length);
                written.ReadExactly(right, 0, length);
                if (!left.AsSpan(0, length).SequenceEqual(right.AsSpan(0, length)))
                {
                    throw new InvalidDataException($"The new save differs from the old one near byte {at}, where nothing was changed");
                }
                compared += length;
            }
        }

        Compare(SaveHeaderReader.SizeOffset);
        source.Position += sizeof(long);
        written.Position += sizeof(long);
        foreach (var (location, newLength) in changed)
        {
            Compare(location.Start);
            source.Position = location.End;
            written.Position += newLength;
        }
        Compare(source.Length);
        if (written.Position != written.Length)
        {
            throw new InvalidDataException("The new save goes on after the old one's end");
        }
        return compared;
    }

    /// <summary>Whether a stretch of this save holds the same bytes as one of another.</summary>
    public bool SameBytes(long start, long end, SaveCopy other, long otherStart, long otherEnd)
    {
        if (end - start != otherEnd - otherStart)
        {
            return false;
        }
        using var own = OpenRead(_path);
        using var theirs = OpenRead(other._path);
        own.Position = start;
        theirs.Position = otherStart;
        var left = new byte[BlockBytes];
        var right = new byte[BlockBytes];
        while (own.Position < end)
        {
            var length = (int)Math.Min(BlockBytes, end - own.Position);
            own.ReadExactly(left, 0, length);
            theirs.ReadExactly(right, 0, length);
            if (!left.AsSpan(0, length).SequenceEqual(right.AsSpan(0, length)))
            {
                return false;
            }
        }
        return true;
    }

    private static void CopyUpTo(FileStream source, FileStream output, long end)
    {
        var buffer = new byte[BlockBytes];
        while (source.Position < end)
        {
            var length = (int)Math.Min(buffer.Length, end - source.Position);
            source.ReadExactly(buffer, 0, length);
            output.Write(buffer, 0, length);
        }
    }

    private byte[] ReadBytes(SavePartLocation location)
    {
        using var stream = OpenRead(_path);
        stream.Position = location.Start;
        var bytes = new byte[location.End - location.Start];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static FileStream OpenRead(string path)
    {
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    }

    private static (long Length, DateTime Written) Look(string path)
    {
        var file = new FileInfo(path);
        return (file.Length, file.LastWriteTimeUtc);
    }
}
