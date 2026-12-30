using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dsp.Live.Protocol;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>The Dyson sphere editor: layers, nodes, frames, shells, their colours, sail orbits, and spheres as blueprints.</summary>
    public static class SphereTools
    {
        // The editor offers this many (UIDEToolbox._OnCreate); the game keeps no count of them.
        private const int ShellStyles = 7;

        [LiveTool("dyson_layer", "Adds a layer to a star's Dyson sphere, tilts one that is there, or removes one. The game allows 10 layers, 1000 metres apart and clear of the planets' orbits. Needs the Dyson sphere editor researched, as in the game.")]
        public static object Layer(
            [Arg("The star's id; the one the player is at when left out")] int star = 0,
            [Arg("The layer to tilt or remove, from dyson; a new one when left out")] int layer = 0,
            [Arg("A new layer's radius in metres; the nearest free one to the standard when left out")] double? radius = null,
            [Arg("How far its orbit tilts, in degrees; what a layer has stays when left out")] double? inclination = null,
            [Arg("The longitude of its ascending node, in degrees; what a layer has stays when left out")] double? longitude = null,
            [Arg("Removes the layer")] bool remove = false,
            [Arg("With remove: also when nodes, frames and shells stand on it. What was built of them becomes sails")] bool withStructure = false)
        {
            var sphere = Editable(star);
            if (layer == 0)
            {
                if (remove)
                {
                    throw new ToolException("Name the layer to remove; dyson lists them");
                }
                return Seen(AddLayer(sphere, radius, Turned(inclination ?? 0, longitude ?? 0)));
            }
            var of = LayerOf(sphere, layer);
            if (remove)
            {
                if (of.nodeCount > 0 && !withStructure)
                {
                    throw new ToolException($"Layer {layer} has {of.nodeCount} nodes, {of.frameCount} frames and {of.shellCount} shells; remove them with it by withStructure");
                }
                sphere.needRecalculatePower = true;
                of.RemoveAllStructure();
                sphere.RemoveLayer(of);
                return new { layer, removed = true };
            }
            if (radius != null)
            {
                throw new ToolException("The game can't change the radius of a layer that is there; add another one instead");
            }
            if (inclination != null || longitude != null)
            {
                var rotation = Turned(of.targetOrbitRotation, inclination, longitude);
                of.targetOrbitRotation = rotation;
                of.InitOrbitRotation(of.orbitRotation, rotation);
            }
            return Seen(of);
        }

        [LiveTool("dyson_structure", "Plans nodes, frames between them and shells inside closed rings of frames on a Dyson sphere layer, with the editor's own checks: nodes far enough apart, within the latitude that is researched, no frame too long or across another, no shell too large. Rockets and sails then build it. What the checks refuse is told and left out, the rest is planned.")]
        public static object Structure(
            [Arg("The layer, from dyson or dyson_layer")] int layer,
            [Arg("New nodes, each {latitude, longitude} in degrees on the layer")] JArray? nodes = null,
            [Arg("New frames, each [node, node]: a node's id, or below zero for one of this call's new nodes, -1 for the first")] JArray? frames = null,
            [Arg("New shells, each the ring of its nodes in order, named as for frames")] JArray? shells = null,
            [Arg("True also puts a shell in every ring of frames on the layer that has none and is small enough")] bool fillShells = false,
            [Arg("The frames' style, 0 to 2")] int frameStyle = 0,
            [Arg("The shells' style, 0 to 6")] int shellStyle = 0,
            [Arg("False draws frames as the shortest line; true along latitude and longitude")] bool alongGrid = false,
            [Arg("The star's id; the one the player is at when left out")] int star = 0)
        {
            var sphere = Editable(star);
            var of = LayerOf(sphere, layer);
            CheckStyle("frameStyle", frameStyle, DysonSphereSegmentRenderer.frameProtoCount);
            CheckStyle("shellStyle", shellStyle, ShellStyles);
            var places = Items(nodes)
                .Select(Place)
                .ToList();
            var ends = Items(frames)
                .Select(f => Refs(f, 2, 2, "frame"))
                .ToList();
            var rings = Items(shells)
                .Select(s => Refs(s, 3, int.MaxValue, "shell"))
                .ToList();

            var refused = new List<string>();
            var made = new List<int>();
            foreach (var place in places)
            {
                var problem = StructureChecks.Node(of, place);
                if (problem == null)
                {
                    made.Add(of.NewDysonNode(0, place * of.orbitRadius));
                }
                else
                {
                    refused.Add($"node {made.Count + 1} at {Here.Latitude(place)}, {Here.Longitude(place)}: {problem}");
                    made.Add(0);
                }
            }

            var newFrames = new List<int>();
            foreach (var pair in ends)
            {
                var problem = Resolve(of, made, pair, out var ids) ?? StructureChecks.Frame(of, ids[0], ids[1], alongGrid);
                if (problem == null)
                {
                    newFrames.Add(of.NewDysonFrame(frameStyle, ids[0], ids[1], alongGrid));
                }
                else
                {
                    refused.Add($"frame {string.Join("-", pair)}: {problem}");
                }
            }

            var newShells = new List<int>();
            foreach (var ring in rings)
            {
                var id = 0;
                var problem = Resolve(of, made, ring, out var ids) ?? StructureChecks.Shell(of, ids, shellStyle, out id);
                if (problem == null)
                {
                    newShells.Add(id);
                }
                else
                {
                    refused.Add($"shell {string.Join("-", ring)}: {problem}");
                }
            }
            if (fillShells)
            {
                foreach (var ring in StructureChecks.Rings(of))
                {
                    if (StructureChecks.Shell(of, ring, shellStyle, out var id) == null)
                    {
                        newShells.Add(id);
                    }
                }
            }
            if (newShells.Count > 0 && GameMain.gameScenario != null)
            {
                GameMain.gameScenario.NotifyOnPlanDysonShell();
            }
            return new { layer, nodes = made, frames = newFrames, shells = newShells, refused };
        }

        [LiveTool("dyson_remove", "Removes nodes, frames and shells from a Dyson sphere layer. With a node go its frames and shells, with a frame the shells it holds. What was built of them becomes sails.")]
        public static object Remove(
            [Arg("The layer, from dyson")] int layer,
            [Arg("Ids of nodes")] int[]? nodes = null,
            [Arg("Ids of frames")] int[]? frames = null,
            [Arg("Ids of shells")] int[]? shells = null,
            [Arg("The star's id; the one the player is at when left out")] int star = 0)
        {
            var of = LayerOf(Editable(star), layer);
            var removedShells = Named(shells, of.shellPool, s => s?.id, "shell", layer);
            var removedFrames = Named(frames, of.framePool, f => f?.id, "frame", layer);
            var removedNodes = Named(nodes, of.nodePool, n => n?.id, "node", layer);
            var before = (of.nodeCount, of.frameCount, of.shellCount);
            foreach (var shell in removedShells)
            {
                RemoveShell(of, shell);
            }
            foreach (var frame in removedFrames)
            {
                RemoveFrame(of, frame);
            }
            foreach (var node in removedNodes)
            {
                RemoveNode(of, node);
            }
            return new
            {
                layer,
                removed = new { nodes = before.nodeCount - of.nodeCount, frames = before.frameCount - of.frameCount, shells = before.shellCount - of.shellCount },
                left = new { nodes = of.nodeCount, frames = of.frameCount, shells = of.shellCount },
            };
        }

        [LiveTool("dyson_look", "Paints nodes, frames and shells of a Dyson sphere layer, or gives shells another style. Without ids, everything on the layer.")]
        public static object Look(
            [Arg("The layer, from dyson")] int layer,
            [Arg("The colour as #rrggbb, or none for the star's own; left as it is when left out")] string? colour = null,
            [Arg("The shells' style, 0 to 6; left as it is when left out")] int? shellStyle = null,
            [Arg("Ids of nodes")] int[]? nodes = null,
            [Arg("Ids of frames")] int[]? frames = null,
            [Arg("Ids of shells")] int[]? shells = null,
            [Arg("The star's id; the one the player is at when left out")] int star = 0)
        {
            var sphere = Editable(star);
            var of = LayerOf(sphere, layer);
            var isAll = nodes == null && frames == null && shells == null;
            var onNodes = isAll ? All(of.nodePool, of.nodeCursor, n => n?.id) : Named(nodes, of.nodePool, n => n?.id, "node", layer);
            var onFrames = isAll ? All(of.framePool, of.frameCursor, f => f?.id) : Named(frames, of.framePool, f => f?.id, "frame", layer);
            var onShells = isAll ? All(of.shellPool, of.shellCursor, s => s?.id) : Named(shells, of.shellPool, s => s?.id, "shell", layer);
            var paint = colour == null ? (Color32?)null : Colour(colour);
            if (paint == null && shellStyle == null)
            {
                throw new ToolException("Say a colour, a shellStyle or both");
            }
            if (shellStyle != null)
            {
                CheckStyle("shellStyle", shellStyle.Value, ShellStyles);
                foreach (var shell in onShells)
                {
                    shell.SetProtoId(shellStyle.Value);
                    shell.SetMaterialStaticVars();
                }
            }
            if (paint != null)
            {
                foreach (var node in onNodes)
                {
                    node.color = paint.Value;
                    sphere.UpdateColor(node);
                }
                foreach (var frame in onFrames)
                {
                    frame.color = paint.Value;
                    sphere.UpdateColor(frame);
                }
                foreach (var shell in onShells)
                {
                    shell.color = paint.Value;
                }
            }
            return new { layer, nodes = onNodes.Count, frames = onFrames.Count, shells = onShells.Count };
        }

        [LiveTool("dyson_blueprint", "Copies a Dyson sphere, its layers, one layer or its sail orbits as a blueprint code, or applies such a code. As in the game, layers are applied only where no nodes stand yet, and a sphere that reaches higher latitudes than researched is refused.")]
        public static object Blueprint(
            [Arg("What it holds: sphere, layers, layer or orbits")] string kind,
            [Arg("The code to apply; copies when left out")] string? code = null,
            [Arg("For one layer: which, from dyson or dyson_layer")] int layer = 0,
            [Arg("The star's id; the one the player is at when left out")] int star = 0)
        {
            var type = kind switch
            {
                "sphere" => EDysonBlueprintType.DysonSphere,
                "layers" => EDysonBlueprintType.Layers,
                "layer" => EDysonBlueprintType.SingleLayer,
                "orbits" => EDysonBlueprintType.SwarmOrbits,
                _ => throw new ToolException($"kind is sphere, layers, layer or orbits, not {kind}"),
            };
            var sphere = Editable(star);
            var of = type == EDysonBlueprintType.SingleLayer ? LayerOf(sphere, layer) : null;
            var blueprint = new DysonBlueprintData();
            if (string.IsNullOrWhiteSpace(code))
            {
                blueprint.GenerateBlueprintCode(type, sphere, of);
                if (!blueprint.isValid(type))
                {
                    throw new ToolException("The game made no blueprint of it");
                }
                return new { kind, code = blueprint.dataString };
            }
            var nodes = type switch
            {
                EDysonBlueprintType.SwarmOrbits => 0,
                EDysonBlueprintType.SingleLayer => of!.nodeCount,
                _ => sphere.totalNodeCount,
            };
            if (nodes > 0)
            {
                throw new ToolException($"{nodes} nodes stand there already; the game applies a blueprint only where there are none");
            }
            var answer = blueprint.FromBase64String(code!.Trim(), type, sphere, of);
            if (answer != DysonBlueprintDataIOError.OK)
            {
                throw new ToolException(answer switch
                {
                    DysonBlueprintDataIOError.StressExceed => $"It reaches latitude {Header(code).latLimit}; nodes are researched up to {Here.Data.history.dysonNodeLatitude}",
                    DysonBlueprintDataIOError.TypeMismatchSphere => "It holds a whole sphere: apply it as sphere",
                    DysonBlueprintDataIOError.TypeMismatchSwarm => "It holds sail orbits: apply it as orbits",
                    DysonBlueprintDataIOError.TypeMismatchLayers => "It holds several layers: apply it as layers",
                    DysonBlueprintDataIOError.TypeMismatchSingleLayer => "It holds one layer: apply it as layer",
                    _ => $"It isn't a whole Dyson sphere blueprint ({answer})",
                });
            }
            return new
            {
                kind,
                applied = true,
                layers = sphere.layersSorted
                    .Where(l => l != null && l.id > 0)
                    .Select(Seen),
            };
        }

        [LiveTool("swarm_orbit", "Changes a solar sail orbit of a star, adds one, or takes one away. The game allows 20. An orbit that has sails can't be removed: it is closed to new sails instead, or its sails are removed first by removeSails.")]
        public static object SwarmOrbit(
            [Arg("The orbit, from dyson; a new one when left out")] int orbit = 0,
            [Arg("Its radius in metres; as it was, or the standard one, when left out. Moved clear of the planets' orbits, as the editor does")] double? radius = null,
            [Arg("How far it tilts, in degrees; as it was, or 0, when left out")] double? inclination = null,
            [Arg("The longitude of its ascending node, in degrees; as it was, or 0, when left out")] double? longitude = null,
            [Arg("False closes it to new sails, true opens it; the first orbit stays open, and one without sails can only be removed")] bool? open = null,
            [Arg("Removes its sails, which are lost")] bool removeSails = false,
            [Arg("Removes the orbit")] bool remove = false,
            [Arg("The star's id; the one the player is at when left out")] int star = 0)
        {
            var sphere = Editable(star);
            var swarm = sphere.swarm;
            if (orbit == 0)
            {
                if (remove || removeSails || open != null)
                {
                    throw new ToolException("Name the orbit; dyson lists them");
                }
                return SeenOrbit(swarm, AddOrbit(sphere, radius, Turned(inclination ?? 0, longitude ?? 0)));
            }
            if (orbit < 0 || orbit >= swarm.orbitCursor || !swarm.OrbitExist(orbit))
            {
                throw new ToolException($"There is no sail orbit {orbit}");
            }
            if (orbit == 1 && (open == false || remove))
            {
                throw new ToolException("The game keeps the first orbit open");
            }
            var closed = !(open ?? swarm.OrbitEnabled(orbit));
            var empty = removeSails || swarm.SailCountOnOrbit(orbit) == 0;
            if (closed && empty && !remove)
            {
                throw new ToolException($"The game takes a closed orbit without sails away by itself: remove orbit {orbit}, or have it open");
            }
            if (removeSails)
            {
                swarm.RemoveSailsByOrbit(orbit);
            }
            if (remove)
            {
                var sails = swarm.SailCountOnOrbit(orbit);
                if (sails > 0)
                {
                    throw new ToolException($"Orbit {orbit} has {sails} sails; close it by open false, or remove them too by removeSails");
                }
                swarm.RemoveOrbit(orbit);
                return new { orbit, removed = true };
            }
            if (radius != null || inclination != null || longitude != null)
            {
                var was = swarm.orbits[orbit];
                swarm.EditOrbit(orbit, (float)(radius ?? was.radius), Turned(was.rotation, inclination, longitude));
            }
            if (open != null)
            {
                swarm.SetOrbitEnable(orbit, open.Value);
            }
            return SeenOrbit(swarm, orbit);
        }

        /// <summary>A new sail orbit, clear of the planets' orbits.</summary>
        internal static int AddOrbit(DysonSphere sphere, double? radius, Quaternion rotation)
        {
            var at = (float)(radius ?? sphere.defOrbitRadius);
            CheckRadius(sphere, at);
            sphere.QuerySwarmRadius(ref at);
            var orbit = sphere.swarm.NewOrbit(at, rotation);
            return orbit > 0 ? orbit : throw new ToolException("The star has 20 sail orbits already, as many as the game allows");
        }

        /// <summary>One layer, down to its nodes, frames and shells.</summary>
        internal static object Whole(DysonSphere sphere, int layer)
        {
            var of = LayerOf(sphere, layer);
            return new
            {
                layer = Seen(of),
                nodes = All(of.nodePool, of.nodeCursor, n => n?.id)
                    .Select(n => new
                    {
                        node = n.id,
                        latitude = Here.Latitude(n.pos),
                        longitude = Here.Longitude(n.pos),
                        structure = n.sp,
                        ofStructure = n.spMax,
                    }),
                frames = All(of.framePool, of.frameCursor, f => f?.id)
                    .Select(f => new { frame = f.id, from = f.nodeA.id, to = f.nodeB.id, structure = f.spA + f.spB, ofStructure = f.spMax }),
                shells = All(of.shellPool, of.shellCursor, s => s?.id)
                    .Select(s => new { shell = s.id, nodes = s.nodes.Select(n => n.id), style = s.protoId, sails = s.cellPoint, ofSails = s.cellPointMax }),
            };
        }

        internal static object Seen(DysonSphereLayer layer)
        {
            var (inclination, longitude) = Angles(layer.targetOrbitRotation);
            return new
            {
                layer = layer.id,
                radius = layer.orbitRadius,
                inclination = Around(inclination),
                longitude = Around(longitude),
                nodes = layer.nodeCount,
                frames = layer.frameCount,
                shells = layer.shellCount,
                generatesMW = layer.energyGenCurrentTick * 60 / 1e6,
            };
        }

        internal static object SeenOrbit(DysonSwarm swarm, int orbit)
        {
            var (inclination, longitude) = Angles(swarm.orbits[orbit].rotation);
            return new
            {
                orbit,
                swarm.orbits[orbit].radius,
                inclination = Around(inclination),
                longitude = Around(longitude),
                sails = swarm.SailCountOnOrbit(orbit),
                enabled = swarm.OrbitEnabled(orbit),
            };
        }

        private static DysonSphere Editable(int star)
        {
            if (!Here.Data.history.dysonSphereSystemUnlocked)
            {
                throw new ToolException("The Dyson sphere editor isn't researched yet");
            }
            return DysonTools.Sphere(star);
        }

        private static DysonSphereLayer LayerOf(DysonSphere sphere, int layer)
        {
            return sphere.GetLayer(layer) ?? throw new ToolException($"The Dyson sphere of {sphere.starData.displayName} has no layer {layer}");
        }

        private static DysonSphereLayer AddLayer(DysonSphere sphere, double? radius, Quaternion rotation)
        {
            var at = (float)(radius ?? sphere.defOrbitRadius);
            if (radius != null)
            {
                CheckRadius(sphere, at);
                switch (sphere.CheckLayerRadius(at))
                {
                    case 0:
                        break;
                    case -1:
                        throw new ToolException($"{at} metres is less than 1000 from another layer");
                    case -2:
                        throw new ToolException($"{at} metres is too near a planet's orbit at {sphere.avoidOrbitRadius} metres; the game keeps 2200 free");
                }
            }
            // The nearest free radius; for a radius that is free, that one.
            if (!sphere.QueryLayerRadius(ref at, out var speed))
            {
                throw new ToolException("There is no room for another layer round this star");
            }
            return sphere.AddLayer(at, rotation, speed) ?? throw new ToolException("The sphere has 10 layers already, as many as the game allows");
        }

        private static void CheckRadius(DysonSphere sphere, float radius)
        {
            if (radius < sphere.minOrbitRadius || radius > sphere.maxOrbitRadius)
            {
                throw new ToolException($"The radius goes from {sphere.minOrbitRadius} to {sphere.maxOrbitRadius} metres round this star");
            }
        }

        /// <summary>An orbit's turn as the editor's two sliders make it (<c>UIDEAddLayerDialogue</c>).</summary>
        private static Quaternion Turned(double inclination, double longitude)
        {
            return Quaternion.Euler(0f, -(float)longitude, -(float)inclination);
        }

        /// <summary>An orbit's rotation with one of its angles changed, or both.</summary>
        private static Quaternion Turned(Quaternion was, double? inclination, double? longitude)
        {
            if (inclination == null && longitude == null)
            {
                return was;
            }
            var (tilt, node) = Angles(was);
            return Turned(inclination ?? tilt, longitude ?? node);
        }

        /// <summary>The inclination and the ascending node of an orbit, whichever way its rotation was put together.</summary>
        private static (double Inclination, double Longitude) Angles(Quaternion rotation)
        {
            const double Slight = 0.01;
            var angles = rotation.eulerAngles;
            if (Around(angles.x) is < Slight or > 360 - Slight)
            {
                return (-angles.z, -angles.y);
            }
            var pole = rotation * Vector3.up;
            const double Degrees = 180 / Math.PI;
            return (Math.Acos(Math.Max(-1, Math.Min(1, pole.y))) * Degrees, Math.Atan2(pole.z, pole.x) * Degrees);
        }

        private static double Around(double degrees)
        {
            const double Circle = 360;
            return Math.Round(((degrees % Circle) + Circle) % Circle, 2) % Circle;
        }

        private static void RemoveNode(DysonSphereLayer layer, DysonNode node)
        {
            while (node.frames.Count > 0)
            {
                RemoveFrame(layer, node.frames[0]);
            }
            while (node.shells.Count > 0)
            {
                RemoveShell(layer, node.shells[0]);
            }
            var isBuilt = node.sp == node.spMax;
            layer.RemoveDysonNode(node.id);
            if (isBuilt && GameMain.gameScenario != null)
            {
                GameMain.gameScenario.NotifyOnDeleteDysonNode();
            }
        }

        private static void RemoveFrame(DysonSphereLayer layer, DysonFrame frame)
        {
            // From this many structure points on, the game counts it as something built (UIDysonBrush_Remove).
            const int Built = 20;
            if (layer.framePool[frame.id] != frame || frame.id == 0)
            {
                return;
            }
            foreach (var shell in frame.nodeA.shells.Where(s => s.frames.Contains(frame)).ToList())
            {
                RemoveShell(layer, shell);
            }
            var isBuilt = frame.spA + frame.spB > Built;
            layer.RemoveDysonFrame(frame.id);
            if (isBuilt && GameMain.gameScenario != null)
            {
                GameMain.gameScenario.NotifyOnDeleteDysonFrame();
            }
        }

        private static void RemoveShell(DysonSphereLayer layer, DysonShell shell)
        {
            const int Built = 20;
            if (layer.shellPool[shell.id] != shell || shell.id == 0)
            {
                return;
            }
            var isBuilt = shell.cellPoint > Built;
            layer.RemoveDysonShell(shell.id);
            if (isBuilt && GameMain.gameScenario != null)
            {
                GameMain.gameScenario.NotifyOnDeleteDysonShell();
            }
        }

        private static List<T> All<T>(T[] pool, int cursor, Func<T, int?> id)
        {
            return Enumerable
                .Range(1, Math.Max(0, cursor - 1))
                .Where(i => id(pool[i]) == i)
                .Select(i => pool[i])
                .ToList();
        }

        private static List<T> Named<T>(int[]? ids, T[] pool, Func<T, int?> id, string what, int layer)
        {
            return (ids ?? Array.Empty<int>())
                .Distinct()
                .Select(i => i > 0 && i < pool.Length && id(pool[i]) == i ? pool[i] : throw new ToolException($"Layer {layer} has no {what} {i}"))
                .ToList();
        }

        private static IEnumerable<JToken> Items(JArray? array)
        {
            return array ?? Enumerable.Empty<JToken>();
        }

        private static Vector3 Place(JToken node)
        {
            if (node is JObject place && Number(place["latitude"]) is double latitude && Number(place["longitude"]) is double longitude)
            {
                return Here.Direction(latitude, longitude);
            }
            throw new ToolException($"A node is {{latitude, longitude}} in degrees, not {node.ToString(Newtonsoft.Json.Formatting.None)}");
        }

        private static double? Number(JToken? value)
        {
            return value?.Type is JTokenType.Integer or JTokenType.Float ? (double)value : null;
        }

        private static List<int> Refs(JToken of, int least, int most, string what)
        {
            if (of is JArray ids && ids.Count >= least && ids.Count <= most && ids.All(i => i.Type == JTokenType.Integer))
            {
                return ids
                    .Select(i => (int)i)
                    .ToList();
            }
            throw new ToolException($"A {what} is a list of {(least == most ? $"{least}" : $"{least} or more")} node ids, not {of.ToString(Newtonsoft.Json.Formatting.None)}");
        }

        /// <summary>Turns ids and places in this call's list of new nodes into ids; says what is wrong when one isn't there.</summary>
        private static string? Resolve(DysonSphereLayer layer, List<int> made, List<int> refs, out List<int> ids)
        {
            ids = new List<int>();
            foreach (var one in refs)
            {
                var id = one >= 0 ? one : -one <= made.Count ? made[-one - 1] : 0;
                if (id <= 0 || id >= layer.nodeCursor || layer.nodePool[id]?.id != id)
                {
                    return one < 0 ? $"new node {-one} wasn't planned" : $"there is no node {one}";
                }
                ids.Add(id);
            }
            return null;
        }

        private static void CheckStyle(string what, int style, int count)
        {
            if (style < 0 || style >= count)
            {
                throw new ToolException($"{what} goes from 0 to {count - 1}");
            }
        }

        private static Color32 Colour(string text)
        {
            // Without any alpha the game draws the star's own colour (UIDysonBrush_Paint).
            const byte Painted = 255;
            const int Digits = 6;
            if (text == "none")
            {
                return new Color32(0, 0, 0, 0);
            }
            var hex = text.TrimStart('#');
            if (hex.Length != Digits || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
            {
                throw new ToolException($"A colour is #rrggbb or none, not {text}");
            }
            return new Color32((byte)(value >> 16), (byte)(value >> 8), (byte)value, Painted);
        }

        private static DysonBlueprintData Header(string code)
        {
            var header = new DysonBlueprintData();
            header.HeaderFromBase64String(code.Trim());
            return header;
        }
    }
}
