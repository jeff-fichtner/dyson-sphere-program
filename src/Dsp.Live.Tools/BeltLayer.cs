using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>
    /// The game's own tool for laying belts, steered by places instead of the mouse. It is never opened as the
    /// player's tool: it lives for one belt and touches nothing the player sees.
    /// </summary>
    internal sealed class BeltLayer : BuildTool_Path, IDisposable
    {
        /// <summary>The most pieces the game lays between two places.</summary>
        public const int Most = 256;

        private const float Step = 1.3333333f;

        /// <summary>How near to a belt a place has to be to mean the belt.</summary>
        private const float Joins = 0.6f;

        private readonly int _tilt;
        private readonly List<Vector3> _planned = new List<Vector3>();

        public BeltLayer(ItemProto belt, int lean)
        {
            _Init(GameMain.data);
            SetFactoryReferences();
            handItem = belt;
            handPrefabDesc = Hands.Model(belt);
            _tilt = lean;
        }

        /// <summary>Every stretch checked, before anything is ordered.</summary>
        public sealed class Checked
        {
            public Checked(bool accepted, List<int> ways, int pieces, int needed, object objections, object ends)
            {
                Accepted = accepted;
                Ways = ways;
                Pieces = pieces;
                Needed = needed;
                Objections = objections;
                Ends = ends;
            }

            public bool Accepted { get; }

            public List<int> Ways { get; }

            public int Pieces { get; }

            public int Needed { get; }

            public object Objections { get; }

            public object Ends { get; }
        }

        /// <summary>Finds a way for every stretch that the game accepts, with as many belts to hand as it takes.</summary>
        public Checked Plan(IReadOnlyList<BeltPlace> places, int way)
        {
            var ways = new List<int>();
            var wrong = new List<BuildPreview>();
            var pieces = 0;
            var needed = 0;
            var ends = new List<object>();
            _planned.Clear();
            Start(places[0]);
            for (var i = 1; i < places.Count; i++)
            {
                var options = way == 0 ? new[] { 1, 2, 3 } : new[] { way };
                var isLast = i == places.Count - 1;
                var best = options
                    .Select(o => (Way: o, Wrong: TryFreely(places[i], o, isLast)))
                    .OrderBy(o => o.Wrong)
                    .First()
                    .Way;
                if (TryFreely(places[i], best, isLast) > 0)
                {
                    wrong.AddRange(buildPreviews.Select(Kept));
                }
                ways.Add(best);
                var isOpen = i > 1;
                pieces += buildPreviews.Count - (isOpen ? 1 : 0);
                needed += buildPreviews.Count(p => p.coverObjId == 0 || p.willRemoveCover) - (isOpen ? 1 : 0);
                if (i == 1 && buildPreviews.Count > 0)
                {
                    ends.Add(End(buildPreviews[0], startObjectId));
                }
                if (isLast && buildPreviews.Count > 0)
                {
                    ends.Add(End(buildPreviews[buildPreviews.Count - 1], castObjectId));
                }
                _planned.AddRange(buildPreviews.Select(p => p.lpos));
                GoOnFromHere();
            }
            return new Checked(wrong.Count == 0, ways, pieces, needed, Previews.Objections(wrong), ends);
        }

        /// <summary>Orders the stretches one after another, each going on from the last piece of the one before; says where the game stopped it.</summary>
        public string? Lay(IReadOnlyList<BeltPlace> places, IReadOnlyList<int> ways)
        {
            Start(places[0]);
            FirstSlot = -1;
            for (var i = 1; i < places.Count; i++)
            {
                tmpPackage = Hands.Copy(player.package);
                tmpInhandId = player.inhandItemId;
                tmpInhandCount = player.inhandItemCount;
                if (!Try(places[i], ways[i - 1], i == places.Count - 1))
                {
                    var first = buildPreviews.FirstOrDefault(p => p.condition != EBuildCondition.Ok);
                    return $"The game stopped it on the way to place {i + 1} of {places.Count}: {(first == null ? "no way there" : $"{first.condition} ({first.conditionText})")}. What lies before that is ordered";
                }
                if (i == 1)
                {
                    FirstSlot = buildPreviews[0].inputFromSlot;
                }
                // It goes on from the open end by itself.
                CreatePrebuilds();
            }
            return null;
        }

        /// <summary>The opening of the building the belt starts at; -1 when it starts elsewhere.</summary>
        private int FirstSlot { get; set; }

        /// <summary>Sets what comes out of a station where the belt starts, as the panel beside the cursor does.</summary>
        public void TakeOut(StationComponent station, int storage)
        {
            if (FirstSlot >= 0 && FirstSlot < station.slots.Length)
            {
                station.slots[FirstSlot].storageIdx = storage;
            }
        }

        public void Dispose()
        {
            UIRoot.instance.uiGame.beltBuildTip.SetOutputEntity(0, -1);
            UIRoot.instance.uiGame.CloseBeltBuildTip();
            _Free();
        }

        private void Start(BeltPlace place)
        {
            Aim(place, true);
            startObjectId = castObjectId;
            startTarget = cursorTarget;
            startTilt = castObjectId == 0 ? 0 : GetObjectTilt(castObjectId);
            startNearestAddonAreaIdx = CalculateNearestAddonAreaIdx(castObjectId, castGroundPosSnapped);
        }

        /// <summary>Takes the end of the stretch that was only checked for the start of the next.</summary>
        private void GoOnFromHere()
        {
            startObjectId = 0;
            startTarget = cursorTarget;
            startTilt = tilt;
            startNearestAddonAreaIdx = 0;
        }

        /// <summary>Checks a stretch with as many belts to hand as it takes; returns how many pieces the game objects to.</summary>
        private int TryFreely(BeltPlace place, int way, bool isLast)
        {
            tmpPackage = Hands.Copy(player.package);
            tmpInhandId = handItem.ID;
            tmpInhandCount = Most;
            var isGood = Try(place, way, isLast) & !MeetsItself(isLast);
            var wrong = buildPreviews.Count(p => p.condition != EBuildCondition.Ok);
            return isGood ? 0 : Math.Max(wrong, 1);
        }

        /// <summary>
        /// Marks the pieces that would lie on an earlier stretch of the same belt, which the game can't see before it is
        /// ordered. The first piece is the end of the stretch before, and the belt's own end may join it.
        /// </summary>
        private bool MeetsItself(bool isLast)
        {
            var on = buildPreviews
                .Skip(1)
                .Take(buildPreviews.Count - (isLast ? 2 : 1))
                .Where(p => _planned.Any(laid => (laid - p.lpos).magnitude < Joins))
                .ToList();
            foreach (var piece in on)
            {
                piece.condition = EBuildCondition.Collide;
            }
            return on.Count > 0;
        }

        private bool Try(BeltPlace place, int way, bool isLast)
        {
            const int Straight = 3;
            Aim(place, isLast);
            geodesic = way == Straight;
            pathAlternative = geodesic ? 1 : way;
            pathSuggest = 0;
            tilt = _tilt;
            controller.cmd.stage = 1;
            DeterminePreviews();
            // The shapes around it, which the game wakes in every frame that shows a preview.
            planet.physics.nearColliderLogic.ActiveBuildPreviewsNear(buildPreviews.ToArray(), buildPreviews.Count);
            return CheckBuildConditions();
        }

        /// <summary>Points at a place as the mouse does (<c>UpdateRaycast</c>): at the building named, at the grid, or at the belt that lies there.</summary>
        private void Aim(BeltPlace place, bool joins)
        {
            cursorValid = true;
            altitude = place.Height;
            castObjectId = place.Id;
            if (place.Id == 0)
            {
                var ground = place.Near!.Value;
                castGroundPosSnapped = place.Height == 0
                    ? planet.aux.Snap(ground, true)
                    : planet.aux.Snap(ground.normalized * (planet.realRadius + 0.2f + (place.Height * Step)), false);
                if (joins)
                {
                    castObjectId = BeltAt(castGroundPosSnapped);
                }
            }
            castObject = castObjectId != 0;
            castObjectPos = castObject ? GetObjectPose(castObjectId).position : Vector3.zero;
            cursorTarget = castObject ? castObjectPos : castGroundPosSnapped;
            if (place.Id != 0)
            {
                castGroundPosSnapped = planet.aux.Snap(place.Near ?? castObjectPos, true);
            }
        }

        private int BeltAt(Vector3 at)
        {
            GetOverlappedObjectsNonAlloc(at, Joins, 3f);
            var nearest = 0;
            var distance = Joins;
            for (var i = 0; i < _overlappedCount; i++)
            {
                var away = (GetObjectPose(_overlappedIds[i]).position - at).magnitude;
                if (away < distance && ObjectIsBelt(_overlappedIds[i]))
                {
                    distance = away;
                    nearest = _overlappedIds[i];
                }
            }
            return nearest;
        }

        private object End(BuildPreview piece, int joined)
        {
            return new
            {
                latitude = Here.Latitude(piece.lpos),
                longitude = Here.Longitude(piece.lpos),
                joins = joined == 0 ? null : GetItemProto(joined)?.name,
                id = joined == 0 ? (int?)null : joined,
            };
        }

        /// <summary>The checked pieces are used again for the next stretch, so what the game said of this one is kept apart.</summary>
        private static BuildPreview Kept(BuildPreview piece)
        {
            return new BuildPreview
            {
                item = piece.item,
                lpos = piece.lpos,
                condition = piece.condition,
            };
        }
    }
}
