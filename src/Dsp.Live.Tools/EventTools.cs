using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using HarmonyLib;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>What happens in the game, from the game's own notices, and power and attacks from a look every second.</summary>
    public static class EventTools
    {
        private const int Most = 2000;
        private const double LongestWait = 300;

        private static readonly string[] Kinds = { "attack", "built", "destroyed", "enemy", "landed", "left", "mecha", "power", "removed", "research", "saved", "started", "vein" };
        private static readonly EventLog Log = new EventLog(Most);
        private static readonly Harmony Patches = new Harmony("dsp.live.events");
        private static Watch? _watch;

        [LiveTool("events", "What happened in the game since you last asked: things built, removed or destroyed, research done, power short or back, Dark Fog attacks, enemies killed, veins run out, planets landed on or left, the mecha destroyed, the game saved or started. The first call starts the record. Pass the answer's next as after the next time; with kinds, that passes over the others, and otherKindsPassedOver says how many.")]
        public static IEnumerator Events(
            [Arg("The next of the answer before; 0 for everything recorded")] int after = 0,
            [Arg("Only these kinds: attack, built, destroyed, enemy, landed, left, mecha, power, removed, research, saved, started, vein")] string[]? kinds = null,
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

        private static string On(int planetId)
        {
            var planet = GameMain.galaxy?.PlanetById(planetId);
            return planet == null ? $"planet {planetId}" : $"{planet.displayName} ({planet.id})";
        }

        /// <summary>The notices the game gives its own scenario, tutorial and achievements.</summary>
        private static class Notices
        {
            [HarmonyPostfix]
            [HarmonyPatch(typeof(GameScenarioLogic), nameof(GameScenarioLogic.NotifyOnBuild))]
            private static void Built(int planetId, int itemId)
            {
                Add("built", $"{Here.ItemName(itemId)} on {On(planetId)}");
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(GameScenarioLogic), nameof(GameScenarioLogic.NotifyOnDismantleEntity))]
            private static void Removed(int planetId, int protoId)
            {
                Add("removed", $"{Here.ItemName(protoId)} on {On(planetId)}");
            }

            /// <summary>A building that is destroyed leaves a plan to build it again, which says what it was.</summary>
            [HarmonyPostfix]
            [HarmonyPatch(typeof(PlanetFactory), nameof(PlanetFactory.OnKillObject))]
            private static void Destroyed(PlanetFactory __instance, int newPrebuildId)
            {
                var what = newPrebuildId > 0 ? Here.ItemName(__instance.prebuildPool[newPrebuildId].protoId) : "A building";
                Add("destroyed", $"{what} on {On(__instance.planetId)}");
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

            [HarmonyPostfix]
            [HarmonyPatch(typeof(CustomCharts), nameof(CustomCharts.NotifyOnVeinExhausted))]
            private static void VeinRanOut(int planetAstroId, int veinGroupIndex)
            {
                var groups = GameMain.galaxy.PlanetById(planetAstroId)?.factory?.veinGroups;
                var ore = groups != null && veinGroupIndex > 0 && veinGroupIndex < groups.Length ? LDB.veins.Select((int)groups[veinGroupIndex].type)?.name : null;
                Add("vein", $"{ore ?? "A vein"} ran out on {On(planetAstroId)}, group {veinGroupIndex}");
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
                Add("started", GameMain.gameName);
            }
        }

        /// <summary>Looks at what the game gives no notice of: a grid that can't feed its machines, a base that sends units, and which planet the player is on.</summary>
        private sealed class Watch : MonoBehaviour
        {
            private const float Seconds = 1;

            private readonly HashSet<(int Planet, int Network)> _short = new HashSet<(int Planet, int Network)>();
            private readonly HashSet<(int Planet, int Base)> _attacking = new HashSet<(int Planet, int Base)>();
            private GameData? _data;

            /// <summary>The planet the player walks or flies on; 0 out in space.</summary>
            private int? _on;
            private float _next;

            private void Update()
            {
                if (Time.realtimeSinceStartup < _next)
                {
                    return;
                }
                _next = Time.realtimeSinceStartup + Seconds;
                if (GameMain.data != _data)
                {
                    _data = GameMain.data;
                    _short.Clear();
                    _attacking.Clear();
                    _on = null;
                }
                if (_data == null || DSPGame.IsMenuDemo || !GameMain.isRunning)
                {
                    return;
                }
                LookAtThePlayer(_data);
                for (var i = 0; i < _data.factoryCount; i++)
                {
                    LookAtPower(_data.factories[i]);
                    LookAtBases(_data.factories[i]);
                }
            }

            private void LookAtThePlayer(GameData data)
            {
                var on = data.mainPlayer.movementState < EMovementState.Sail ? data.localPlanet?.id ?? 0 : 0;
                if (_on is int before && before != on)
                {
                    if (before > 0)
                    {
                        Add("left", On(before));
                    }
                    if (on > 0)
                    {
                        Add("landed", On(on));
                    }
                }
                _on = on;
            }

            private void LookAtPower(PlanetFactory factory)
            {
                const double Enough = 0.999;
                var power = factory.powerSystem;
                for (var id = 1; id < power.netCursor; id++)
                {
                    var net = power.netPool[id];
                    var key = (factory.planetId, id);
                    var isShort = net != null && net.id == id && net.energyRequired > 0 && net.consumerRatio < Enough;
                    if (isShort && _short.Add(key))
                    {
                        Add("power", $"Short on {On(factory.planetId)}, network {id}: {net!.consumerRatio * 100:0}% of what is needed");
                    }
                    else if (!isShort && _short.Remove(key))
                    {
                        Add("power", $"Enough again on {On(factory.planetId)}, network {id}");
                    }
                }
            }

            private void LookAtBases(PlanetFactory factory)
            {
                var bases = factory.enemySystem.bases;
                for (var id = 1; id < bases.cursor; id++)
                {
                    var one = bases.buffer[id];
                    var key = (factory.planetId, id);
                    var isAttacking = one != null && one.id == id && one.hasAssaultingUnit;
                    if (isAttacking && _attacking.Add(key))
                    {
                        Add("attack", $"Dark Fog base {id} on {On(factory.planetId)} sends units");
                    }
                    else if (!isAttacking && _attacking.Remove(key))
                    {
                        Add("attack", $"The attack from Dark Fog base {id} on {On(factory.planetId)} is over");
                    }
                }
            }
        }
    }
}
