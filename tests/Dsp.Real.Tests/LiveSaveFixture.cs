using System.Text.Json.Nodes;
using Dsp.Extract;

namespace Dsp.Real.Tests;

/// <summary>
/// One of this machine's saves, open for the live tools, with the player on its most built planet and all its
/// ground levelled. The tests share it: each builds on a place of its own.
/// </summary>
public sealed class LiveSaveFixture : IDisposable
{
    private const double FreeMetres = 24;

    private readonly Lazy<LiveGame> _game = new(Open);
    private string _lastRefusal = "none";
    private readonly Lazy<IEnumerator<(double Latitude, double Longitude)>> _places;

    public LiveSaveFixture()
    {
        _places = new Lazy<IEnumerator<(double Latitude, double Longitude)>>(() => Places().GetEnumerator());
    }

    internal LiveGame Game => _game.Value;

    public void Dispose()
    {
        if (_game.IsValueCreated)
        {
            _game.Value.Dispose();
        }
    }

    /// <summary>The next place with nothing around it.</summary>
    internal (double Latitude, double Longitude) Place()
    {
        Assert.True(_places.Value.MoveNext(), $"The planet has no free place left; the last one: {_lastRefusal}");
        return _places.Value.Current;
    }

    /// <summary>Builds one building at once and returns its id.</summary>
    internal int Build(string item, double latitude, double longitude)
    {
        var answer = Game.Call("build", new { item, latitude, longitude, instant = true });
        Assert.True(answer["accepted"]!.GetValue<bool>(), answer.ToJsonString());
        return answer["built"]![0]!.GetValue<int>();
    }

    private static LiveGame Open()
    {
        var save = Machine.SaveWithEveryKind;
        var planet = new SaveInspector(SaveProgressReader.For(Machine.Settings.Install, Machine.Fresh), Machine.Fresh)
            .Save(save).Planets
            .MaxBy(p => p.Buildings)!.Planet;
        var game = new LiveGame(save, planet);
        game.Call("whole_planet_foundation");
        return game;
    }

    private IEnumerable<(double Latitude, double Longitude)> Places()
    {
        for (var latitude = -36.0; latitude <= 36; latitude += 9)
        {
            for (var longitude = -170.0; longitude < 170; longitude += 12)
            {
                var near = Game.Call("buildings", new { latitude, longitude, within = FreeMetres, limit = 1 });
                if (near["shown"] is JsonArray { Count: 0 }
                    && Fits("Interstellar Logistics Station", latitude, longitude)
                    && Fits("Depot Mk.I", latitude, longitude)
                    && Fits("Depot Mk.I", latitude, longitude + 4)
                    && Fits("Depot Mk.I", latitude + 3, longitude))
                {
                    yield return (latitude, longitude);
                }
            }
        }
    }

    private bool Fits(string item, double latitude, double longitude)
    {
        var answer = Game.Call("build", new { item, latitude, longitude, checkOnly = true });
        var fits = answer["accepted"]!.GetValue<bool>();
        _lastRefusal = fits ? _lastRefusal : answer.ToJsonString();
        return fits;
    }
}
