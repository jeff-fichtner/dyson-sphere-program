namespace Dsp.Core.Tests;

/// <summary>Paths inside this repository, found from the test's own location.</summary>
internal static class Repo
{
    public static string Root { get; } = FindRoot();

    public static string Library => Path.Combine(Root, "blueprints", "library");

    public static IEnumerable<string> LibraryBlueprints()
    {
        return Directory.EnumerateFiles(Library, "*.txt", SearchOption.AllDirectories).Order(StringComparer.Ordinal);
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Dsp.slnx")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException($"No Dsp.slnx above {AppContext.BaseDirectory}");
    }
}
