using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>
    /// What the Dyson sphere editor refuses. Its brushes hold these checks, so they are asked, without the screen they draw on;
    /// where a check is part of following the mouse, it is made here the same way.
    /// </summary>
    internal static class StructureChecks
    {
        // Squares of distances on a sphere of radius 1 (UIDysonBrush_Node.RecalcCollides and UIDysonBrush_Shell._OnUpdate).
        private const float LeastBetweenNodes = 0.0051122503f;
        private const float MostToRingCentre = 0.26832402f * 0.6f;

        /// <summary>Why a node can't be there; null when it can.</summary>
        public static string? Node(DysonSphereLayer layer, Vector3 place)
        {
            if (Mathf.RoundToInt(Mathf.Asin(Mathf.Clamp01(Mathf.Abs(place.y))) * Mathf.Rad2Deg) > Researched)
            {
                return TooHigh;
            }
            if (Nodes(layer).Any(n => (n.pos.normalized - place).sqrMagnitude < LeastBetweenNodes))
            {
                return "too close to another node";
            }
            var brush = Bare<UIDysonBrush_Node>();
            brush.layer = layer;
            var condition = (UIDysonBrush_Node.BuildCondition)Private.Call(brush, typeof(UIDysonBrush_Node), "CheckCondition", place)!;
            return condition switch
            {
                UIDysonBrush_Node.BuildCondition.Ok => null,
                UIDysonBrush_Node.BuildCondition.InShell => "a shell is there",
                UIDysonBrush_Node.BuildCondition.StressExceed => TooHigh,
                _ => "too close to a frame",
            };
        }

        /// <summary>Why a frame can't join two nodes; null when it can.</summary>
        public static string? Frame(DysonSphereLayer layer, int from, int to, bool alongGrid)
        {
            if (from == to)
            {
                return "it needs two nodes";
            }
            var brush = Bare<UIDysonBrush_Frame>();
            brush.layer = layer;
            brush.isEuler = alongGrid;
            var condition = (UIDysonBrush_Frame.BuildCondition)Private.Call(
                brush,
                typeof(UIDysonBrush_Frame),
                "CheckCondition",
                layer.nodePool[from].pos.normalized,
                layer.nodePool[to].pos.normalized,
                from,
                to)!;
            return condition switch
            {
                UIDysonBrush_Frame.BuildCondition.Ok => null,
                UIDysonBrush_Frame.BuildCondition.TooLong => "its nodes are too far apart",
                UIDysonBrush_Frame.BuildCondition.Cross => "it crosses another frame",
                UIDysonBrush_Frame.BuildCondition.TooClose => "it is too close to another node or frame",
                UIDysonBrush_Frame.BuildCondition.InShell => "a shell is there",
                UIDysonBrush_Frame.BuildCondition.Exist => "it is there already",
                UIDysonBrush_Frame.BuildCondition.StressExceed => TooHigh,
                _ => condition.ToString(),
            };
        }

        /// <summary>Plans a shell; says why when it can't be, and then there is none.</summary>
        public static string? Shell(DysonSphereLayer layer, List<int> ring, int style, out int shell)
        {
            shell = 0;
            var nodes = ring
                .Select(id => layer.nodePool[id])
                .ToList();
            if (nodes.Distinct().Count() != nodes.Count)
            {
                return "a node is in it twice";
            }
            for (var i = 0; i < nodes.Count; i++)
            {
                for (var j = i + 1; j < nodes.Count; j++)
                {
                    var isNext = j == i + 1 || (i == 0 && j == nodes.Count - 1);
                    var isJoined = DysonNode.FrameBetween(nodes[i], nodes[j]) != null;
                    if (isNext && !isJoined)
                    {
                        return $"no frame joins nodes {ring[i]} and {ring[j]}";
                    }
                    if (!isNext && isJoined)
                    {
                        return $"the frame between nodes {ring[i]} and {ring[j]} divides it";
                    }
                }
            }
            var centre = nodes
                .Aggregate(Vector3.zero, (sum, n) => sum + n.pos)
                .normalized;
            if (nodes.Any(n => (centre - n.pos.normalized).sqrMagnitude > MostToRingCentre))
            {
                return "it is too large";
            }
            if (Shells(layer).Any(s => s.nodes.All(nodes.Contains)))
            {
                return "it is there already";
            }
            shell = layer.NewDysonShell(style, ring);
            var made = layer.shellPool[shell];
            var inside = Nodes(layer).FirstOrDefault(n => !nodes.Contains(n) && made.IsPointInShell(n.pos));
            if (inside == null)
            {
                return null;
            }
            layer.RemoveDysonShell(shell);
            shell = 0;
            return $"node {inside.id} is inside it";
        }

        /// <summary>The rings of frames that nothing divides: from each frame on, always the next frame round the node.</summary>
        public static List<List<int>> Rings(DysonSphereLayer layer)
        {
            var rings = new List<List<int>>();
            var walked = new HashSet<(int, int)>();
            var steps = Nodes(layer).Sum(n => n.frames.Count);
            foreach (var start in Nodes(layer))
            {
                foreach (var first in Neighbours(start))
                {
                    var ring = new List<int>();
                    var (from, to) = (start, first);
                    while (walked.Add((from.id, to.id)) && ring.Count <= steps)
                    {
                        ring.Add(from.id);
                        var next = Next(from, to);
                        (from, to) = (to, next);
                    }
                    if (ring.Count >= 3 && Turns(layer, ring) > 0)
                    {
                        rings.Add(ring);
                    }
                }
            }
            return rings;
        }

        /// <summary>From the node that was come from, the next one round the node.</summary>
        private static DysonNode Next(DysonNode from, DysonNode at)
        {
            var up = at.pos.normalized;
            var back = Vector3.ProjectOnPlane(from.pos.normalized - up, up).normalized;
            var side = Vector3.Cross(up, back);
            return Neighbours(at)
                .OrderBy(n => n == from ? 1 : 0)
                .ThenBy(n =>
                {
                    var way = Vector3.ProjectOnPlane(n.pos.normalized - up, up).normalized;
                    var turn = Math.Atan2(Vector3.Dot(way, side), Vector3.Dot(way, back));
                    return turn <= 0 ? turn + (2 * Math.PI) : turn;
                })
                .First();
        }

        /// <summary>Above zero for a ring that goes round what it holds, below for one that goes round everything else.</summary>
        private static float Turns(DysonSphereLayer layer, List<int> ring)
        {
            var places = ring
                .Select(id => layer.nodePool[id].pos.normalized)
                .ToList();
            var centre = places.Aggregate(Vector3.zero, (sum, p) => sum + p);
            var area = Vector3.zero;
            for (var i = 0; i < places.Count; i++)
            {
                area += Vector3.Cross(places[i], places[(i + 1) % places.Count]);
            }
            return -Vector3.Dot(area, centre);
        }

        private static IEnumerable<DysonNode> Neighbours(DysonNode node)
        {
            return node.frames.Select(f => f.nodeA == node ? f.nodeB : f.nodeA);
        }

        private static IEnumerable<DysonNode> Nodes(DysonSphereLayer layer)
        {
            return layer.nodePool.Where((n, i) => n != null && i > 0 && n.id == i);
        }

        private static IEnumerable<DysonShell> Shells(DysonSphereLayer layer)
        {
            return layer.shellPool.Where((s, i) => s != null && i > 0 && s.id == i);
        }

        private static int Researched => Mathf.RoundToInt(GameMain.history.dysonNodeLatitude);

        private static string TooHigh => $"nodes are researched up to latitude {Researched}";

        /// <summary>A brush without its constructor and pictures, which its checks don't use.</summary>
        private static T Bare<T>()
        {
            return (T)FormatterServices.GetUninitializedObject(typeof(T));
        }
    }
}
