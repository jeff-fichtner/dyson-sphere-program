namespace Dsp.Real.Tests;

/// <summary>
/// The tests that hold a save open for the live tools. The game has room for one open game in a process, so they
/// run one after the other, and nothing else runs beside them. Other tests that need to be alone run with them.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LiveSaves
{
    public const string Name = "live saves";
}
