using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using HarmonyLib;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>What happens in the game, from the game's own notices, and what it gives no notice of from a look every second.</summary>
    public static class EventTools
    {
        private const int Most = 2000;
        private const double LongestWait = 300;

        private static readonly string[] Kinds = { "attack", "built", "defence", "destroyed", "enemy", "landed", "left", "mecha", "power", "removed", "research", "saved", "started", "station", "vein" };
        private static readonly EventLog Log = new EventLog(Most);
        private static readonly Harmony Patches = new Harmony("dsp.live.events");
        private static Watch? _watch;

        [LiveTool("events", "What happened in the game since you last asked: things built, removed or destroyed, research done, grids short of power or fed again, buildings off the grid, without power, fuel or ammunition, stations run out of an item, Dark Fog attacks from the ground and from space, relays and seeds on their way in, enemies killed, veins run out, planets landed on or left, the mecha destroyed or whole again, the game saved or started. The first call starts the record. wait answers as soon as the next one happens, so that nothing needs to ask again and again. Pass the answer's next as after the next time; with kinds, that passes over the others, and otherKindsPassedOver says how many.")]
        public static IEnumerator Events(
            [Arg("The next of the answer before; 0 for everything recorded")] int after = 0,
            [Arg("Only these kinds: attack, built, defence, destroyed, enemy, landed, left, mecha, power, removed, research, saved, started, station, vein")] string[]? kinds = null,
            [Arg("The most events to show")] int limit = 100,
            [Arg("Wait up to this many seconds, at most 300, for something to happen")] double wait = 0)
        {
            var wanted = kinds ?? Array.Empty<string>();
            var unknown = wanted.Except(Kinds).ToList();
            if (unknown.Count > 0)
            {
                throw new ToolException($"There are no events of the kind {string.Join(", ", unknown)}. The kinds are: {string.Join(", ", Kinds)}");
            }
            if (limit < 1)
            {
                throw new ToolException("limit must be at least 1");
            }
            if (!(wait >= 0 && wait <= LongestWait))
            {
                throw new ToolException($"wait goes from 0 to {LongestWait} seconds");
            }
            var recordStartsNow = Start();
            var end = Time.realtimeSinceStartup + wait;
            while (!Log.HasAfter(after, wanted) && Time.realtimeSinceStartup < end)
            {
                yield return null;
            }
            var page = Log.After(after, wanted, limit);
            yield return new Answer(new
            {
                events = page.Events.Select(e => new { hour = e.Hour, kind = e.Kind, what = e.What, times = e.Times }),
                next = page.Next,
                more = page.More,
                lost = page.Lost,
                otherKindsPassedOver = page.PassedOver,
                recordStartsNow,
            });
        }

        [LiveUnload]
        public static void Stop()
        {
            if (_watch != null)
            {
                Patches.UnpatchSelf();
                UnityEngine.Object.Destroy(_watch.gameObject);
                _watch = null;
            }
        }

        private static bool Start()
        {
            if (_watch != null)
            {
                return false;
            }
            try
            {
                Patches.PatchAll(typeof(Notices));
            }
            catch (Exception)
            {
                // A record with only some of its notices would leave things out without a word.
                Patches.UnpatchSelf();
                throw;
            }
            var holder = new GameObject("Dsp.Live events");
            UnityEngine.Object.DontDestroyOnLoad(holder);
            _watch = holder.AddComponent<Watch>();
            return true;
        }

        private static void Add(string kind, string what)
        {
            const double TicksPerHour = 60 * 3600;
            Log.Add(GameMain.gameTick / TicksPerHour, kind, what);
        }

        /// <summary>The notices the game gives its own scenario, tutorial and achievements.</summary>
        private static class Notices
        {
            /// <summary>When the game last spoke of one that comes, by its number, which another one gets after it.</summary>
            private static readonly Dictionary<(EBroadcastVocal What, int Enemy), long> Coming = new Dictionary<(EBroadcastVocal What, int Enemy), long>();

            [HarmonyPostfix]
            [HarmonyPatch(typeof(GameScenarioLogic), nameof(GameScenarioLogic.NotifyOnBuild))]
            private static void Built(int planetId, int itemId)
            {
                Add("built", $"{Here.ItemName(itemId)} on {Lookout.On(planetId)}");
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(GameScenarioLogic), nameof(GameScenarioLogic.NotifyOnDismantleEntity))]
            private static void Removed(int planetId, int protoId)
            {
                Add("removed", $"{Here.ItemName(protoId)} on {Lookout.On(planetId)}");
            }

            /// <summary>A building that is destroyed leaves a plan to build it again, which says what it was.</summary>
            [HarmonyPostfix]
            [HarmonyPatch(typeof(PlanetFactory), nameof(PlanetFactory.OnKillObject))]
            private static void Destroyed(PlanetFactory __instance, int newPrebuildId)
            {
                var what = newPrebuildId > 0 ? Here.ItemName(__instance.prebuildPool[newPrebuildId].protoId) : "A building";
                Add("destroyed", $"{what} on {Lookout.On(__instance.planetId)}");
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(GameScenarioLogic), nameof(GameScenarioLogic.NotifyOnUnlockTech))]
            private static void Researched(int techId, int level)
            {
                var tech = LDB.techs.Select(techId);
                Add("research", tech == null ? $"Technology {techId}" : tech.MaxLevel > tech.Level ? $"{tech.name}, level {level}" : tech.name);
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(GameScenarioLogic), nameof(GameScenarioLogic.NotifyOnPlayerKilled))]
            private static void MechaDestroyed()
            {
                Add("mecha", "The mecha was destroyed");
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(GameScenarioLogic), nameof(GameScenarioLogic.NotifyOnEnemyKill))]
            private static void EnemyKilled()
            {
                Add("enemy", "A Dark Fog unit or building was destroyed");
            }

            /// <summary>The game says this again and again while one comes nearer; it is told once for each time it comes.</summary>
            [HarmonyPostfix]
            [HarmonyPatch(typeof(WarningSystem), nameof(WarningSystem.Broadcast), typeof(EBroadcastVocal), typeof(int), typeof(int), typeof(int))]
            private static void DarkFogComes(EBroadcastVocal vocal, int astroId, int context)
            {
                const int QuietTicks = 30 * 60;
                if (vocal is not (EBroadcastVocal.LandingRelay or EBroadcastVocal.ApproachingSeed))
                {
                    return;
                }
                lock (Coming)
                {
                    var isKnown = Coming.TryGetValue((vocal, context), out var last) && GameMain.gameTick - last < QuietTicks;
                    Coming[(vocal, context)] = GameMain.gameTick;
                    if (isKnown)
                    {
                        return;
                    }
                }
                Add("attack", vocal == EBroadcastVocal.LandingRelay
                    ? $"A Dark Fog relay station is about to land on {Lookout.On(astroId)}"
                    : $"A Dark Fog seed is on its way to {GameMain.galaxy.StarById(astroId / 100)?.displayName ?? "a star"}");
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(CustomCharts), nameof(CustomCharts.NotifyOnVeinExhausted))]
            private static void VeinRanOut(int planetAstroId, int veinGroupIndex)
            {
                var factory = GameMain.galaxy.PlanetById(planetAstroId).factory;
                var ore = LDB.veins.Select((int)factory.veinGroups[veinGroupIndex].type).name;
                var left = factory.veinPool
                    .Take(factory.veinCursor)
                    .Count(v => v.id > 0 && v.groupIndex == veinGroupIndex && v.amount > 0);
                var which = left == 0 ? "The last vein" : "A vein";
                Add("vein", $"{which} of patch {veinGroupIndex} on {Lookout.On(planetAstroId)} ran out: {ore}, {left} left in it");
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(GameScenarioLogic), nameof(GameScenarioLogic.NotifyBeforeGameSave))]
            private static void Saved()
            {
                Add("saved", "The game is being saved");
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(GameScenarioLogic), nameof(GameScenarioLogic.NotifyOnGameBegin))]
            private static void Started()
            {
                Log.Begin();
                lock (Coming)
                {
                    Coming.Clear();
                }
                Add("started", GameMain.gameName);
            }
        }

        /// <summary>Looks round the running game every second.</summary>
        private sealed class Watch : MonoBehaviour
        {
            private const float Seconds = 1;

            private readonly Lookout _lookout = new Lookout(Add);
            private float _next;

            private void Update()
            {
                if (Time.realtimeSinceStartup < _next)
                {
                    return;
                }
                _next = Time.realtimeSinceStartup + Seconds;
                if (GameMain.data != null && !DSPGame.IsMenuDemo && GameMain.isRunning)
                {
                    _lookout.Look(GameMain.data);
                }
            }
        }
    }
}
