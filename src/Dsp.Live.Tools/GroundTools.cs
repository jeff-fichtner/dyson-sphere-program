using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>The ground: foundations laid and taken up, veins buried and raised, pits of destroyed Dark Fog bases filled.</summary>
    public static class GroundTools
    {
        internal const int Foundation = 1131;

        [LiveTool("foundation", "Levels the ground of the planet the player is on and lays foundation, or gives the ground its own shape back, with the game's own brush: at one place, or dragged from one place to another. Costs foundations and soil, or yields soil where ground is taken away; what is taken up comes back to the player. Within the mecha's reach. Over the empty pit of a destroyed Dark Fog base it fills the pit, which takes 100000 soil more. Paints foundation that is there already when the style or colour differs.")]
        public static object LayFoundation(
            [Arg("Latitude in degrees, north positive")] double latitude,
            [Arg("Longitude in degrees, east positive")] double longitude,
            [Arg("Drag the brush on to here: latitude")] double? toLatitude = null,
            [Arg("Drag the brush on to here: longitude")] double? toLongitude = null,
            [Arg("The brush's width in grid cells, 1 to 10")] int size = 4,
            [Arg("True takes foundation up and gives the ground its own shape back")] bool restore = false,
            [Arg("The foundation's pattern: 1 to 6, or 7 for none")] int style = 1,
            [Arg("Its colour: 0 to 15 for the game's own, 16 to 31 for the ones mixed in this game")] int colour = 0,
            [Arg("True sinks the ore veins under the brush into the ground; false raises buried ones")] bool buryVeins = false,
            [Arg("True leaves trees and rocks standing")] bool keepPlants = false,
            [Arg("Only say what it costs, change nothing")] bool checkOnly = false,
            [Arg("From any distance, without the foundations and soil it costs")] bool instant = false)
        {
            const int Widest = 10;
            var factory = Here.LocalFactory();
            if (factory.planet.type == EPlanetType.Gas)
            {
                throw new ToolException($"{factory.planet.displayName} is a gas giant; it has no ground");
            }
            if (size < 1 || size > Widest)
            {
                throw new ToolException($"size goes from 1 to {Widest}");
            }
            CheckLook(style, colour);
            if (toLatitude.HasValue != toLongitude.HasValue)
            {
                throw new ToolException("A place to drag to needs its latitude and its longitude");
            }
            var from = Here.Ground(factory.planet, latitude, longitude);
            var to = toLatitude.HasValue ? Here.Ground(factory.planet, toLatitude.Value, toLongitude!.Value) : from;
            const int Lent = 100000;
            using var hands = new Hands(factory, Here.Item(Foundation.ToString()), instant ? Lent : 0);
            using var brush = new GroundBrush(size, restore, style, colour, buryVeins, keepPlants);
            return brush.Drag(from, to, checkOnly, instant);
        }

        [LiveTool("whole_planet_foundation", "Covers the whole planet the player is on with foundation, or takes all of it up. The game offers this only with its sandbox tools; here it works in every game, without costs. Covering levels all ground, and the sea too.")]
        public static object WholePlanet(
            [Arg("True takes all foundation up and gives the planet its own shape, plants and veins back")] bool restore = false,
            [Arg("The foundation's pattern: 1 to 6, or 7 for none")] int style = 1,
            [Arg("Its colour, 0 to 31")] int colour = 0,
            [Arg("True sinks all ore veins into the ground")] bool buryVeins = false,
            [Arg("True leaves trees and rocks standing")] bool keepPlants = false)
        {
            var factory = Here.LocalFactory();
            if (factory.planet.type == EPlanetType.Gas)
            {
                throw new ToolException($"{factory.planet.displayName} is a gas giant; it has no ground");
            }
            CheckLook(style, colour);
            if (restore)
            {
                factory.PlanetReformRevert();
            }
            else
            {
                factory.PlanetReformAll(style, colour, buryVeins, keepPlants);
            }
            return new { planet = factory.planet.displayName, foundation = restore ? "taken up" : "laid everywhere" };
        }

        private static void CheckLook(int style, int colour)
        {
            const int Styles = 7;
            const int Colours = 32;
            if (style < 1 || style > Styles)
            {
                throw new ToolException($"style goes from 1 to {Styles}");
            }
            if (colour < 0 || colour >= Colours)
            {
                throw new ToolException($"colour goes from 0 to {Colours - 1}");
            }
        }
    }

    /// <summary>The game's own foundation brush, moved by places instead of the mouse.</summary>
    internal sealed class GroundBrush : BuildTool_Reform, IDisposable
    {
        private const float CellMetres = 1.25f;

        private readonly bool _restore;

        public GroundBrush(int size, bool restore, int style, int colour, bool buries, bool keepsPlants)
        {
            _Init(GameMain.data);
            SetFactoryReferences();
            handItem = LDB.items.Select(GroundTools.Foundation);
            _restore = restore;
            reformMode = restore ? 1 : 0;
            brushSize = size;
            brushType = style;
            brushColor = colour;
            buryVeins = buries;
            keepVeges = keepsPlants;
        }

        public object Drag(Vector3 from, Vector3 to, bool checkOnly, bool free)
        {
            var soil = player.sandCount;
            var carried = Hands.Carried(player, handItem.ID);
            var cells = new HashSet<int>();
            var bare = new HashSet<int>();
            var fillsPit = false;
            var costs = 0L;
            var strokes = 0;
            string? stopped = null;
            using (new Returned(player, _restore))
            {
                foreach (var place in Places(from, to))
                {
                    if (!Aim(place))
                    {
                        continue;
                    }
                    if ((reformCenterPoint - player.position).sqrMagnitude > player.mecha.buildArea * player.mecha.buildArea)
                    {
                        stopped = $"{Here.Latitude(reformCenterPoint)}, {Here.Longitude(reformCenterPoint)} is out of the mecha's reach of {player.mecha.buildArea} metres";
                        break;
                    }
                    var isPit = Pit > 0;
                    var need = Need(isPit);
                    var foundations = _restore ? 0 : cursorPointCount + (isPit ? circlePointCount : 0);
                    costs += need;
                    for (var i = 0; i < brushSize * brushSize; i++)
                    {
                        if (cursorIndices[i] >= 0)
                        {
                            cells.Add(cursorIndices[i]);
                            if (factory.platformSystem.GetReformType(cursorIndices[i]) == 0)
                            {
                                bare.Add(cursorIndices[i]);
                            }
                        }
                    }
                    fillsPit |= isPit;
                    strokes++;
                    if (checkOnly)
                    {
                        continue;
                    }
                    if (!free && Hands.Carried(player, handItem.ID) < foundations)
                    {
                        stopped = $"Not enough foundation: the next stretch takes {foundations}, the player carries {Hands.Carried(player, handItem.ID)}";
                        break;
                    }
                    if (!free && player.sandCount < need)
                    {
                        stopped = $"Not enough soil: the next stretch takes {need}, the player has {player.sandCount}";
                        break;
                    }
                    Private.Call(this, typeof(BuildTool_Reform), _restore ? "DoRestoreExecute" : "DoFlattenExecute", Radius, free ? 0 : need, false);
                }
            }
            if (strokes > 0 && !checkOnly && GameMain.gameScenario != null)
            {
                GameMain.gameScenario.NotifyOnDoReformOpt(BEGIN_REFORM);
                GameMain.gameScenario.NotifyOnDoReformOpt(END_REFORM);
            }
            var isFree = free || checkOnly;
            return new
            {
                done = !checkOnly && stopped == null,
                stopped,
                cells = cells.Count,
                fillsPit,
                // A drag's strokes overlap, and only the first one pays for the ground both cover.
                soilNeededAtMost = checkOnly ? costs : (long?)null,
                soilUsed = isFree ? (long?)null : soil - player.sandCount,
                soil = player.sandCount,
                foundationsNeeded = checkOnly && !_restore ? bare.Count + (fillsPit ? circlePointCount : 0) : (int?)null,
                foundationsUsed = isFree ? (int?)null : carried - Hands.Carried(player, handItem.ID),
                foundations = free ? (int?)null : Hands.Carried(player, handItem.ID),
            };
        }

        public void Dispose()
        {
            _Free();
        }

        /// <summary>The pit under the brush, which goes with it; 0 when there is none.</summary>
        private int Pit => Private.Get<int>(this, typeof(BuildTool_Reform), "removeBasePitRuinId");

        /// <summary>How far the brush reaches, as the game reckons it (<c>ExecuteBrushAction</c>).</summary>
        private float Radius => 0.990946f * brushSize;

        /// <summary>The places the brush goes over, close enough together to leave no gap.</summary>
        private IEnumerable<Vector3> Places(Vector3 from, Vector3 to)
        {
            var step = Math.Max(1, brushSize - 1) * CellMetres;
            var steps = (int)Math.Ceiling(Here.Distance(from, to) / step);
            return Enumerable
                .Range(0, steps + 1)
                .Select(i => Vector3.Slerp(from, to, steps == 0 ? 0 : (float)i / steps));
        }

        /// <summary>Puts the brush on the grid; false when it hasn't left the cells of before.</summary>
        private bool Aim(Vector3 place)
        {
            var before = reformCenterPoint;
            Array.Clear(cursorPoints, 0, cursorPoints.Length);
            Array.Clear(cursorIndices, 0, cursorIndices.Length);
            cursorValid = true;
            castGround = true;
            castGroundPos = place;
            Private.Call(this, typeof(BuildTool_Reform), "PrepareBrushPoints", place);
            cursorTarget = reformCenterPoint;
            return reformCenterPoint != before;
        }

        /// <summary>The soil this stroke takes; below zero when it yields some.</summary>
        private int Need(bool isPit)
        {
            var arguments = new object[] { Radius, 0, 0 };
            Private.Call(this, typeof(BuildTool_Reform), _restore ? "CalculateRestoreCost" : "CalculateFlattenCost", arguments);
            var points = _restore ? 0 : cursorPointCount + (isPit ? circlePointCount : 0);
            return GetNeedSandCountByInc(handItem.ID, points, (int)arguments[1], (int)arguments[2]);
        }

        /// <summary>Foundation that is taken up lands in the hand, whatever it holds; here it goes on to the inventory.</summary>
        private sealed class Returned : IDisposable
        {
            private readonly Player _player;
            private readonly bool _isUsed;
            private readonly (int Item, int Count, int Inc) _held;

            public Returned(Player player, bool isUsed)
            {
                _player = player;
                _isUsed = isUsed;
                _held = (player.inhandItemId, player.inhandItemCount, player.inhandItemInc);
                if (isUsed)
                {
                    Hold(GroundTools.Foundation, 0, 0);
                }
            }

            public void Dispose()
            {
                if (_isUsed)
                {
                    var taken = _player.inhandItemCount;
                    Hold(_held.Item, _held.Count, _held.Inc);
                    if (taken > 0)
                    {
                        _player.TryAddItemToPackage(GroundTools.Foundation, taken, 0, true);
                    }
                }
            }

            private void Hold(int item, int count, int inc)
            {
                _player.SetHandItemId_Unsafe(item);
                _player.SetHandItemCount_Unsafe(count);
                _player.SetHandItemInc_Unsafe(inc);
            }
        }
    }
}
