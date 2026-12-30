using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
                try
                {
                    var own = new Harmony("dsp.live.documents");
                    own.PatchAll(typeof(DocumentsFolder));
                    GameConfig.InitOverrideDocumentFolder();
                    var closed = new Harmony("dsp.live.closed");
                    closed.PatchAll(typeof(NothingGoesOut));
                    var ways = closed.GetPatchedMethods().Select(NameOf).OrderBy(name => name, StringComparer.Ordinal).ToList();
                    Logger.LogInfo($"Nothing goes out of this test game. {ways.Count} ways out are closed: {string.Join(", ", ways)}");
                    var told = new HashSet<MethodBase>();
                    NothingGoesOut.Stopped = method =>
                    {
                        // Some are tried in every frame.
                        if (told.Add(method))
                        {
                            Logger.LogInfo($"Kept in from now on: {NameOf(method)}");
                        }
                    };
                }
                catch (Exception)
                {
                    // Without these a test game would work on the player's own saves and account.
                    Application.Quit();
                    throw;
                }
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

        private static string NameOf(MethodBase method)
        {
            return $"{method.DeclaringType!.Name}.{method.Name}";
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
                ["nothingGoesOut"] = _settings!.DocumentsFolder != null,
                ["tools"] = _tools!.Count,
                ["loaded"] = _tools.Loaded,
            }.ToString(Newtonsoft.Json.Formatting.None);
        }

        /// <summary>
        /// A game with a documents folder of its own is a test game: nothing that is tried in it reaches the
        /// Steam account it runs on (achievements, leaderboards, cloud files) or the game's own server (the Milky Way and
        /// its reports), whatever the options say. The game still counts achievements in its own folder.
        /// </summary>
        [HarmonyPatch]
        private static class NothingGoesOut
        {
            /// <summary>Told of every call that would have sent or fetched something.</summary>
            public static Action<MethodBase>? Stopped { get; set; }

            private static IEnumerable<MethodBase> TargetMethods()
            {
                var toServer = typeof(MilkyWayWebClient)
                    .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(m => m.Name.StartsWith("Send", StringComparison.Ordinal))
                    .ToList();
                return toServer.Count == 0
                    ? throw new MissingMethodException("MilkyWayWebClient sends nothing by name any more: the game has changed, so what a test game sends out has to be looked at again")
                    : toServer
                        .Append(AccessTools.Method(typeof(STEAMX), nameof(STEAMX.UploadScoreToLeaderboard)))
                        .Append(AccessTools.Method(typeof(SteamAchievementManager), nameof(SteamAchievementManager.UnlockAchievement)))
                        .Append(AccessTools.Method(typeof(SteamAchievementManager), nameof(SteamAchievementManager.SetAchievementProgress)))
                        .Append(AccessTools.Method(typeof(SteamAchievementManager), nameof(SteamAchievementManager.ResetAllAchievement)))
                        .Append(AccessTools.Method(typeof(SteamCloudSaveManager), nameof(SteamCloudSaveManager.WriteGameSave)))
                        .Append(AccessTools.Method(typeof(SteamCloudSaveManager), nameof(SteamCloudSaveManager.WritePropertyToCloud)))
                        .Append(AccessTools.Method(typeof(SteamCloudSaveManager), nameof(SteamCloudSaveManager.DeleteAllCloudFiles)))
                        .Append(AccessTools.Method(typeof(SteamCloudSaveManager), nameof(SteamCloudSaveManager.ForceEnableClou)));
            }

            /// <summary>A method that says whether it sent something then says no.</summary>
            private static bool Prefix(MethodBase __originalMethod)
            {
                Stopped?.Invoke(__originalMethod);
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
