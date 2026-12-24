namespace Dsp.Extract;

/// <summary>What the game's own code does outside the game. <c>Dsp.GameCode</c> holds it, beside the game's assemblies.</summary>
public interface IGameCode
{
    /// <summary>Loads a save as the game does and writes it as the game does, with nothing changed.</summary>
    string Probe(string save, string target);
}
