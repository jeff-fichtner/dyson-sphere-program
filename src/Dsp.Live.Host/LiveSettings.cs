using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Dsp.Live.Host
{
    /// <summary>
    /// What the mod needs to know, from <c>live.json</c> beside it, or the file DSP_LIVE_CONFIG names (a
    /// second copy of the game running tests uses its own).
    /// </summary>
    internal sealed class LiveSettings
    {
        private LiveSettings(string file, JObject values)
        {
            Port = int.Parse(Required(file, values, "port"));
            Token = Required(file, values, "token");
            ToolsFolder = Required(file, values, "toolsFolder");
            DocumentsFolder = (string?)values["documentsFolder"];
        }

        public int Port { get; }

        public string Token { get; }

        /// <summary>Where the tools' library is; the newest one there is the one in use.</summary>
        public string ToolsFolder { get; }

        /// <summary>The folder the game keeps its saves, blueprints and options under, instead of the player's own. Null leaves the game's choice.</summary>
        public string? DocumentsFolder { get; }

        public static LiveSettings Load(string pluginFolder)
        {
            var file = Environment.GetEnvironmentVariable("DSP_LIVE_CONFIG") ?? Path.Combine(pluginFolder, "live.json");
            if (!File.Exists(file))
            {
                throw new FileNotFoundException($"The live mod's settings file is missing: {file}. publish-mod.ps1 writes it.");
            }
            return new LiveSettings(file, JObject.Parse(File.ReadAllText(file)));
        }

        private static string Required(string file, JObject values, string name)
        {
            var value = (string?)values[name];
            return string.IsNullOrWhiteSpace(value)
                ? throw new InvalidDataException($"{file} has no {name}")
                : value!;
        }
    }
}
