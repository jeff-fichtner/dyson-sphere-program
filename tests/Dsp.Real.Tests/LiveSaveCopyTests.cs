using Dsp.Extract;

namespace Dsp.Real.Tests;

/// <summary>What the live tools did to a game is in the save that the game writes, for the reader here and for the game's own code.</summary>
[Collection(LiveSaves.Name)]
public class LiveSaveCopyTests
{
    [Fact]
    public void WhatWasBuilt_IsInTheSaveThatIsWritten()
    {
        const string Depot = "Depot Mk.I";
        var path = Path.Combine(Path.GetTempPath(), $"dsp-live-tools-{Guid.NewGuid():N}.dsv");
        try
        {
            int box;
            int planet;
            double latitude;
            using (var save = new LiveSaveFixture())
            {
                (latitude, var longitude) = save.Place();
                box = save.Build(Depot, latitude, longitude);
                planet = save.Game.Call("planet")["id"]!.GetValue<int>();
                save.Game.Write(path);
            }

            var inspector = new SaveInspector(SaveProgressReader.For(Machine.Settings.Install, Machine.Fresh), Machine.Fresh);
            var there = inspector.Buildings(path, planet, null, null).Single(b => b.Id == box);
            Assert.Equal(Depot, there.Building);
            Assert.Equal(latitude, there.Latitude, 0.5);
            using var again = new LiveGame(path, planet);
            Assert.Contains(Depot, again.Call("building", new { id = box }).ToJsonString(), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
