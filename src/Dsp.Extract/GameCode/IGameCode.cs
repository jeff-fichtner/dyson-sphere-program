namespace Dsp.Extract;

/// <summary>What the game's own code does outside the game. <c>Dsp.GameCode</c> holds it, beside the game's assemblies.</summary>
public interface IGameCode
{
    /// <summary>
    /// Loads a save as the game does, makes the edits in order and writes it as the game does, to a
    /// file that must not exist. With no edits, what is written is the save as the game itself would
    /// have it. An edit the game would not allow is refused by name, and nothing is written.
    /// </summary>
    IReadOnlyList<SaveChange> Rewrite(string source, string target, IReadOnlyList<GameEdit> edits);
}
