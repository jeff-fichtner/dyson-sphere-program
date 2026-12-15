using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Dsp.Live.Protocol;
using Newtonsoft.Json.Linq;

namespace Dsp.Live.Host
{
    /// <summary>
    /// Holds the tools in use and swaps them while the game runs. The library is read into memory, so a
    /// new build can be written beside it, and each build has its own assembly name, because the game's
    /// runtime gives back the library it already has when a name comes a second time.
    /// </summary>
    internal sealed class ToolHost
    {
        private readonly string _folder;
        private ToolCatalog? _tools;

        public ToolHost(string folder)
        {
            _folder = folder;
        }

        public string? Loaded { get; private set; }

        public int Count => _tools?.Count ?? 0;

        /// <summary>Loads the newest build of the tools. When that fails, the ones in use stay.</summary>
        public JObject Reload()
        {
            var file = new DirectoryInfo(_folder)
                .GetFiles("Dsp.Live.Tools*.dll")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault() ?? throw new FileNotFoundException($"There are no tools in {_folder}. publish-mod.ps1 puts them there.");
            var symbols = Path.ChangeExtension(file.FullName, ".pdb");
            var assembly = File.Exists(symbols)
                ? Assembly.Load(File.ReadAllBytes(file.FullName), File.ReadAllBytes(symbols))
                : Assembly.Load(File.ReadAllBytes(file.FullName));
            var tools = ToolCatalog.From(assembly);
            _tools?.Unload();
            _tools = tools;
            Loaded = assembly.GetName().Name;
            return new JObject { ["loaded"] = Loaded, ["tools"] = tools.Count };
        }

        public JArray List()
        {
            var list = Current().List();
            list.Add(new JObject
            {
                ["name"] = "reload_tools",
                ["description"] = "Loads the newest build of these tools into the running game, without a restart. The old ones go when the new ones are in.",
                ["inputSchema"] = new JObject { ["type"] = "object", ["properties"] = new JObject() },
            });
            return list;
        }

        public object? Call(string name, JObject arguments)
        {
            return name == "reload_tools" ? new Answer(Reload()) : Current().Call(name, arguments);
        }

        public void Unload()
        {
            _tools?.Unload();
            _tools = null;
        }

        private ToolCatalog Current()
        {
            return _tools ?? throw new ToolException("No tools are loaded; the game's BepInEx log says why. reload_tools tries again.");
        }
    }
}
