namespace Dsp.Core.Blueprints;

public static class BlueprintFiles
{
    /// <summary>
    /// Writes a blueprint as a new file in a folder: never over an existing file (a name that is
    /// taken gets " 2", " 3" and so on), written to a temporary name first, read back from disk and
    /// checked against what was meant (and by <paramref name="check"/>, when given) before it gets
    /// its real name.
    /// </summary>
    /// <returns>The path written.</returns>
    /// <param name="check">Returns why the written text is wrong, or null when it is right.</param>
    public static string WriteNew(string folder, Blueprint blueprint, Func<string, string?>? check = null)
    {
        Directory.CreateDirectory(folder);
        var text = BlueprintCodec.Write(blueprint);
        var temp = Path.Combine(folder, $".{Guid.NewGuid():N}.writing");
        File.WriteAllText(temp, text, System.Text.Encoding.ASCII);
        try
        {
            var readBack = File.ReadAllText(temp, System.Text.Encoding.ASCII);
            var parsed = BlueprintCodec.Parse(readBack);
            if (!BlueprintCodec.WriteContentBytes(parsed).AsSpan().SequenceEqual(BlueprintCodec.WriteContentBytes(blueprint)))
            {
                throw new IOException($"The blueprint read back from {temp} differs from what was written");
            }
            if (check?.Invoke(readBack) is { } problem)
            {
                throw new IOException(problem);
            }
            var stem = SafeName(blueprint.Header.ShortDescription);
            for (var n = 1; ; n++)
            {
                var path = Path.Combine(folder, n == 1 ? $"{stem}.txt" : $"{stem} {n}.txt");
                if (File.Exists(path))
                {
                    continue;
                }
                try
                {
                    File.Move(temp, path, overwrite: false);
                    return path;
                }
                catch (IOException) when (File.Exists(path))
                {
                    // Another writer took the name between the check and the move; try the next one.
                }
            }
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    /// <summary>A file name from a blueprint name: characters Windows refuses become spaces.</summary>
    public static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var cleaned = new string(name.Select(c => invalid.Contains(c) || char.IsControl(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
        return cleaned.Length == 0 ? "Blueprint" : cleaned;
    }
}
