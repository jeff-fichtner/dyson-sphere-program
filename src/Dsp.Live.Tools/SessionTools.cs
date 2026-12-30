using System;
using System.Collections;
using System.IO;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>Saves, starts, pauses, and tells the player something.</summary>
    public static class SessionTools
    {
        [LiveTool("save_game", "Saves the game under a name. A save that already has the name is copied to the \"Save backups\" folder first.")]
        public static object SaveGame([Arg("The save's name")] string name)
        {
            _ = Here.Data;
            var file = GameSave.SavePath(name);
            string? previousCopiedTo = null;
            if (File.Exists(file))
            {
                var folder = Path.Combine(GameConfig.gameDocumentFolder, "Save backups");
                Directory.CreateDirectory(folder);
                previousCopiedTo = Path.Combine(folder, $"{name} {DateTime.Now:yyyy-MM-dd HHmmss}{GameSave.saveExt}");
                File.Copy(file, previousCopiedTo);
            }
            if (!GameSave.SaveCurrentGame(name))
            {
                throw new ToolException($"The game couldn't save as {name}");
            }
            return new { saved = file, megabytes = new FileInfo(file).Length / 1e6, previousCopiedTo };
        }

        [LiveTool("load_game", "Loads a save and waits until it runs. What wasn't saved in the open game is lost.")]
        public static IEnumerator LoadGame([Arg("The save's name")] string name)
        {
            if (!GameSave.SaveExist(name))
            {
                throw new ToolException($"There is no save {name} in {GameConfig.gameSaveFolder}");
            }
            yield return UntilStarted();
            DSPGame.StartGame(name);
            yield return UntilRunning();
        }

        [LiveTool("new_game", "Starts a new game, landed and ready, and waits until it runs. What wasn't saved in the open game is lost.")]
        public static IEnumerator NewGame(
            [Arg("The galaxy's seed")] int seed,
            [Arg("How many stars, 32 to 64")] int stars = 64,
            [Arg("The resource multiplier; 100 is infinite")] float resources = 1,
            [Arg("With the Dark Fog")] bool darkFog = true,
            [Arg("With the game's sandbox tools")] bool sandbox = false,
            [Arg("True lets hot and hostile surroundings damage the mecha")] bool environmentDamage = false,
            [Arg("How the Dark Fog behaves: Dummy, Passive, Torpid, Normal, Sharp or Rampage; the game's default when left out, as for all that follow")] string? aggressiveness = null,
            [Arg("Its level at the start, 0 to 10")] int? startLevel = null,
            [Arg("How far its first base has grown, 0 to 2")] double? startGrowth = null,
            [Arg("How much of the cluster it holds at the start, 0.01 to 2")] double? startSpread = null,
            [Arg("How densely its hives may settle, 1 to 3")] double? density = null,
            [Arg("How fast it grows, 0.25 to 3")] double? growthSpeed = null,
            [Arg("How much power use provokes it, 0.01 to 10")] double? powerThreat = null,
            [Arg("How much fights provoke it, 0.01 to 10")] double? fightThreat = null,
            [Arg("How much it learns from fights, 0.01 to 10")] double? fightExperience = null)
        {
            var settings = new CombatSettings();
            settings.SetDefault();
            if (aggressiveness != null)
            {
                settings.aggressiveness = Exchange.Named<EAggressiveLevel>("aggressiveness", aggressiveness) switch
                {
                    EAggressiveLevel.Dummy => CombatSettings.AGG_VALUE_0_DUMMY,
                    EAggressiveLevel.Passive => CombatSettings.AGG_VALUE_1_PASSIVE,
                    EAggressiveLevel.Torpid => CombatSettings.AGG_VALUE_2_TORPID,
                    EAggressiveLevel.Normal => CombatSettings.AGG_VALUE_3_NORMAL,
                    EAggressiveLevel.Sharp => CombatSettings.AGG_VALUE_4_SHARP,
                    _ => CombatSettings.AGG_VALUE_5_RAMPAGE,
                };
            }
            settings.initialLevel = Setting("startLevel", startLevel, 0, 10, settings.initialLevel);
            settings.initialGrowth = Setting("startGrowth", startGrowth, 0, 2, settings.initialGrowth);
            settings.initialColonize = Setting("startSpread", startSpread, 0.01, 2, settings.initialColonize);
            settings.maxDensity = Setting("density", density, 1, 3, settings.maxDensity);
            settings.growthSpeedFactor = Setting("growthSpeed", growthSpeed, 0.25, 3, settings.growthSpeedFactor);
            settings.powerThreatFactor = Setting("powerThreat", powerThreat, 0.01, 10, settings.powerThreatFactor);
            settings.battleThreatFactor = Setting("fightThreat", fightThreat, 0.01, 10, settings.battleThreatFactor);
            settings.battleExpFactor = Setting("fightExperience", fightExperience, 0.01, 10, settings.battleExpFactor);
            yield return UntilStarted();
            var game = new GameDesc();
            game.SetForNewGame(UniverseGen.algoVersion, seed, stars, 1, resources);
            game.isPeaceMode = !darkFog;
            game.isSandboxMode = sandbox;
            game.isEnvDamageMode = environmentDamage;
            game.goalLevel = EGoalLevel.Off;
            game.combatSettings = settings;
            DSPGame.StartGameSkipPrologue(game);
            yield return UntilRunning();
        }

        [LiveTool("main_menu", "Leaves the open game for the main menu. What wasn't saved is lost: save first.")]
        public static object MainMenu([Arg("Must be true: the game isn't saved by this")] bool leaveUnsaved = false)
        {
            _ = Here.Data;
            if (!leaveUnsaved)
            {
                throw new ToolException("This doesn't save. Call save_game first, then this with leaveUnsaved true");
            }
            UIRoot.instance.backToMainMenu = true;
            DSPGame.EndGame();
            return new { leaving = true };
        }

        [LiveTool("sandbox", "The switches of a sandbox game: endless energy for the mecha, endless soil, Dyson spheres that build themselves, dismantling at once, and how many buildings drones finish at a time. What is left out stays.")]
        public static object Sandbox(
            [Arg("True gives the mecha endless energy")] bool? energy = null,
            [Arg("True gives endless soil")] bool? soil = null,
            [Arg("True builds Dyson spheres without rockets and sails")] bool? spheres = null,
            [Arg("True dismantles at once")] bool? dismantleAtOnce = null,
            [Arg("How many buildings are finished in one go: 0, 1, 5, 10, 50, 100 or 1000")] int? buildAtOnce = null,
            [Arg("Sets the player's soil to this")] long? soilNow = null)
        {
            const int EnergyKey = 1100000;
            const int SoilKey = 1100001;
            const int SphereKey = 1100002;
            int[] batches = { 0, 1, 5, 10, 50, 100, 1000 };
            var data = Here.Data;
            if (!GameMain.sandboxToolsEnabled)
            {
                throw new ToolException("This isn't a sandbox game with its tools on");
            }
            if (buildAtOnce is int batch && Array.IndexOf(batches, batch) < 0)
            {
                throw new ToolException($"buildAtOnce is one of {string.Join(", ", batches)}");
            }
            Switch(EnergyKey, energy);
            Switch(SoilKey, soil);
            Switch(SphereKey, spheres);
            var preferences = GameMain.preferences;
            preferences.instantDismantle = dismantleAtOnce ?? preferences.instantDismantle;
            preferences.fastBuildBatchSize = buildAtOnce ?? preferences.fastBuildBatchSize;
            if (soilNow is long amount)
            {
                Exchange.Within("soilNow", amount, 0, long.MaxValue);
                data.mainPlayer.SetSandCount(amount, ESandSource.Other);
            }
            return new
            {
                energy = data.history.HasFeatureKey(EnergyKey),
                soil = data.history.HasFeatureKey(SoilKey),
                spheres = data.history.HasFeatureKey(SphereKey),
                dismantleAtOnce = preferences.instantDismantle,
                buildAtOnce = preferences.fastBuildBatchSize,
                soilNow = data.mainPlayer.sandCount,
            };

            void Switch(int key, bool? on)
            {
                if (on == true)
                {
                    data.history.RegFeatureKey(key);
                }
                else if (on == false)
                {
                    data.history.UnregFeatureKey(key);
                }
            }
        }

        [LiveTool("goals", "Which of the game's goals are shown: None, Off, Key for the main ones, or Full. Without a level it only says which.")]
        public static object Goals([Arg("None, Off, Key or Full")] string? level = null)
        {
            var game = Here.Data.gameDesc;
            if (level != null)
            {
                game.goalLevel = Exchange.Named<EGoalLevel>("level", level);
                GameMain.gameScenario?.goalLogic?.NotifyOnGoalLevelChanged();
            }
            return new { level = game.goalLevel.ToString() };
        }

        private static float Setting(string what, double? value, double least, double most, float standard)
        {
            if (value is double given)
            {
                Exchange.Within(what, given, least, most);
                return (float)given;
            }
            return standard;
        }

        [LiveTool("pause_game", "Pauses the game, or lets it go on.")]
        public static object PauseGame([Arg("True to pause, false to go on")] bool pause)
        {
            _ = Here.Data;
            if (pause)
            {
                GameMain.Pause();
            }
            else
            {
                GameMain.Resume();
            }
            return new { paused = GameMain.isPaused };
        }

        [LiveTool("notify", "Shows the player a message on the screen for a few seconds.")]
        public static object Notify([Arg("The message")] string text)
        {
            UIRealtimeTip.Popup(text, true, 0);
            return new { shown = text };
        }

        /// <summary>
        /// Waits until the game has started up and its main menu is there, or a game is open. A world
        /// asked for before that never finishes loading.
        /// </summary>
        private static IEnumerator UntilStarted()
        {
            var end = Time.realtimeSinceStartup + 120;
            while (!VFPreload.done || (DSPGame.IsMenuDemo && !DSPGame.MenuDemoLoaded))
            {
                if (Time.realtimeSinceStartup > end)
                {
                    throw new ToolException("The game's main menu isn't there after 2 minutes");
                }
                yield return null;
            }
        }

        private static IEnumerator UntilRunning()
        {
            // The old game is still there for a moment after a new one is asked for.
            yield return new WaitForSecondsRealtime(1);
            var end = Time.realtimeSinceStartup + 300;
            while (!IsRunning())
            {
                if (GameMain.loadErrored)
                {
                    throw new ToolException("The game says loading failed");
                }
                if (Time.realtimeSinceStartup > end)
                {
                    throw new ToolException("The game isn't running after 5 minutes");
                }
                yield return null;
            }
            yield return new Answer(StateTools.GameState());
        }

        private static bool IsRunning()
        {
            return !DSPGame.IsMenuDemo
                && GameMain.isRunning
                && GameMain.mainPlayer != null
                && GameMain.localPlanet != null
                && GameMain.localPlanet.factoryLoaded;
        }
    }
}
