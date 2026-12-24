using Dsp.Extract;

namespace Dsp.GameCode;

/// <summary>The game's own code at work on saves, outside the game.</summary>
public sealed class GameCodeHost : IGameCode
{
    private readonly GameAssets _assets;

    public GameCodeHost(string install)
    {
        _assets = new GameAssets(install);
        GameTables.Load(_assets);
        UnityLog.Take();
    }

    public string Probe(string save, string target)
    {
        var game = LoadedGame.Open(save);
        game.Write(target);
        return string.Join("\n", UnityLog.Take().Distinct().Take(30));
    }
}
