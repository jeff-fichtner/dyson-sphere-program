using System;
using System.Collections.Generic;

namespace Dsp.Live.Tools
{
    /// <summary>The first step of a paste: the foundation that comes with a blueprint.</summary>
    internal sealed partial class BlueprintPaster
    {
        /// <summary>
        /// Levels the ground and lays the foundation that the blueprint brings, as the first click of a paste does,
        /// for the foundations and soil it costs. False, with nothing changed, when the player has too little of them.
        /// </summary>
        /// <param name="isFree">Takes neither.</param>
        public bool LayFoundation(bool isFree)
        {
            const int Plenty = 100000;
            const long PlentyOfSoil = 1000000000;
            if (!CheckBuildConditionsPrestage())
            {
                return false;
            }
            var package = player.package;
            var history = GameMain.data.history;
            var (carried, soil, soilGot) = ((StorageComponent.GRID[])package.grids.Clone(), player.sandCount, history.GetFeatureValue(FeatureID.SAND_GOT));
            if (isFree)
            {
                for (var i = 0; i < package.size; i++)
                {
                    package.grids[i] = new StorageComponent.GRID { itemId = PlatformSystem.REFORM_ID, count = Plenty, stackSize = Plenty };
                }
                player.SetSandCount(PlentyOfSoil, ESandSource.Other);
            }
            try
            {
                Refresh(true);
                result |= EBlueprintPasteResult.HasReform;
                tmpPackage = Hands.Copy(package);
                Private.Set(this, typeof(BuildTool_BlueprintPaste), "latitudeCount", PlanetGrid.DetermineLongitudeSegmentCount(0, segment) * 5 / 2);
                Private.Set(this, typeof(BuildTool_BlueprintPaste), "tmpModLevel", new Dictionary<int, int>());
                return (bool)Private.Call(this, typeof(BuildTool_BlueprintPaste), "DetermineReforms")!;
            }
            finally
            {
                result &= ~EBlueprintPasteResult.HasReform;
                Refresh(false);
                if (isFree)
                {
                    Array.Copy(carried, package.grids, package.size);
                    player.SetSandCount(soil, ESandSource.Other);
                    // The game counts every change of the soil as soil the player got.
                    history.SetFeatureValue(FeatureID.SAND_GOT, soilGot);
                }
                package.NotifyStorageChange();
            }
        }
    }
}
