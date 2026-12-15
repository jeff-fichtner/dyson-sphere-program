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
            [Arg("With the Dark Fog, at its default settings")] bool darkFog = true,
            [Arg("With the game's sandbox tools")] bool sandbox = false)
        {
            yield return UntilStarted();
            var game = new GameDesc();
            game.SetForNewGame(UniverseGen.algoVersion, seed, stars, 1, resources);
            game.isPeaceMode = !darkFog;
            game.isSandboxMode = sandbox;
            game.goalLevel = EGoalLevel.Off;
            game.combatSettings.SetDefault();
            DSPGame.StartGameSkipPrologue(game);
            yield return UntilRunning();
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
