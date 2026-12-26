using System;
using System.IO;
using BepInEx;
using Dsp.Live.Protocol;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Dsp.Live.Host
{
    /// <summary>The part of the mod that stays loaded: it answers Claude and runs the tools on the game's own thread.</summary>
    [BepInPlugin("dsp.live", "Live control", "1.0.0")]
    [BepInProcess("DSPGAME.exe")]
    public sealed class LivePlugin : BaseUnityPlugin
    {
        private const string Instructions =
            "The running Dyson Sphere Program game. Tools act on it at once and as asked: they have no opinions and refuse nothing the game itself allows. "
            + "When no tool fits, get_value, set_value and call_function reach anything in the game by name.";

        private static LiveSettings? _settings;

        private MainThread? _game;
        private ToolHost? _tools;
        private HttpServer? _server;

        private void Awake()
        {
            var folder = Path.GetDirectoryName(Info.Location)!;
            _settings = LiveSettings.Load(folder);
            if (_settings.DocumentsFolder != null)
            {
                var own = new Harmony("dsp.live.documents");
                own.PatchAll(typeof(DocumentsFolder));
                own.PatchAll(typeof(NoSteamAchievements));
                GameConfig.InitOverrideDocumentFolder();
            }
            // The tools answer while another window is in front.
            Application.runInBackground = true;
            _game = new MainThread(this);
            _tools = new ToolHost(_settings.ToolsFolder);
            try
            {
                Logger.LogInfo($"Tools: {_tools.Reload()}");
            }
            catch (Exception e)
            {
                // The server still starts, so that reload_tools can load a repaired build.
                Logger.LogError($"The tools didn't load: {e}");
            }
            var endpoint = new McpEndpoint("dsp-live", Info.Metadata.Version.ToString(), Instructions, _tools.List, Call);
            _server = new HttpServer(_settings.Port, _settings.Token, endpoint, Health, Logger);
            _server.Start();
            Logger.LogInfo($"Listening on http://127.0.0.1:{_settings.Port}/mcp");
        }

        private void Update()
        {
            _game?.Drain();
        }

        private void OnDestroy()
        {
            _server?.Dispose();
            _tools?.Unload();
        }

        private Answer Call(string name, JObject arguments)
        {
            return _game!.Run(() => _tools!.Call(name, arguments));
        }

        private string Health()
        {
            return new JObject
            {
                ["game"] = "Dyson Sphere Program",
                ["tools"] = _tools!.Count,
                ["loaded"] = _tools.Loaded,
            }.ToString(Newtonsoft.Json.Formatting.None);
        }

        /// <summary>
        /// A game with a documents folder of its own is a test game: what is tried in it is no achievement of
        /// the player whose Steam account it runs on. The game still counts them in its own folder.
        /// </summary>
        private static class NoSteamAchievements
        {
            [HarmonyPrefix]
            [HarmonyPatch(typeof(SteamAchievementManager), nameof(SteamAchievementManager.UnlockAchievement))]
            [HarmonyPatch(typeof(SteamAchievementManager), nameof(SteamAchievementManager.SetAchievementProgress))]
            private static bool Skip(ref bool __result)
            {
                __result = false;
                return false;
            }
        }

        /// <summary>Sends the game to the settings' documents folder whenever it works out its own.</summary>
        private static class DocumentsFolder
        {
            [HarmonyPostfix]
            [HarmonyPatch(typeof(GameConfig), nameof(GameConfig.InitOverrideDocumentFolder))]
            private static void Override()
            {
                GameConfig.overrideDocumentFolder = _settings!.DocumentsFolder!.Replace('\\', '/').TrimEnd('/') + "/";
            }
        }
    }
}
