using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>The game's own tool for placing sorters, steered by two buildings instead of the mouse. It lives for one sorter.</summary>
    internal sealed class SorterHand : BuildTool_Inserter, IDisposable
    {
        /// <summary>How far beside the place aimed at to try, in metres along both directions of the ground.</summary>
        private static readonly float[] Beside = { 0, 1.2f, -1.2f, 2.4f, -2.4f, 3.6f, -3.6f };

        private readonly int _filter;

        public SorterHand(ItemProto sorter, int from, int to, int filter)
        {
            _Init(GameMain.data);
            SetFactoryReferences();
            handItem = sorter;
            handPrefabDesc = Hands.Model(sorter);
            startObjectId = from;
            castObjectId = to;
            castObject = true;
            castObjectPos = GetObjectPose(to).position;
            cursorValid = true;
            _filter = filter;
        }

        public object Place(PlanetFactory of, Vector3? aim, bool checkOnly, bool instant)
        {
            var between = (GetObjectPose(startObjectId).position + castObjectPos) * 0.5f;
            var aims = Aims(aim ?? between, aim == null).ToList();
            // When no place will do, what the game says of the first one is the answer.
            var accepted = aims.Any(Try) || Try(aims[0]);
            var objections = Previews.Objections(buildPreviews);
            var sorter = buildPreviews.FirstOrDefault();
            var place = sorter == null
                ? null
                : new
                {
                    latitude = Here.Latitude((sorter.lpos + sorter.lpos2) * 0.5f),
                    longitude = Here.Longitude((sorter.lpos + sorter.lpos2) * 0.5f),
                    fromSlot = sorter.inputFromSlot,
                    toSlot = sorter.outputToSlot,
                };
            var ordered = new List<int>();
            if (accepted && !checkOnly)
            {
                var before = BlueprintTools.Waiting(of);
                CreatePrebuilds();
                ordered = BlueprintTools.Waiting(of)
                    .Except(before)
                    .ToList();
            }
            var built = instant && ordered.Count > 0 ? BlueprintTools.Finish(of, ordered) : null;
            return new
            {
                accepted,
                objections,
                item = handItem.name,
                carried = instant ? (int?)null : Hands.Carried(player, handItem.ID),
                filter = _filter == 0 ? null : Here.ItemName(_filter),
                place,
                order = built == null && ordered.Count > 0 ? -ordered[0] : (int?)null,
                built = built?.FirstOrDefault(),
            };
        }

        public void Dispose()
        {
            UIRoot.instance.uiGame.CloseInserterBuildTip();
            _Free();
        }

        private static IEnumerable<Vector3> Aims(Vector3 at, bool around)
        {
            if (!around)
            {
                return new[] { at };
            }
            var turn = Maths.SphericalRotation(at, 0f);
            return Beside
                .SelectMany(x => Beside.Select(z => new Vector2(x, z)))
                .OrderBy(o => o.sqrMagnitude)
                .Select(o => at + (turn * new Vector3(o.x, 0, o.y)));
        }

        private bool Try(Vector3 at)
        {
            const float Above = 50;
            startObjectPos = at;
            cursorTarget = at;
            mouseRay = new Ray(at + (at.normalized * Above), -at.normalized);
            tmpPackage = Hands.Copy(player.package);
            tmpInhandId = player.inhandItemId;
            tmpInhandCount = player.inhandItemCount;
            controller.cmd.stage = 1;
            DeterminePreviews();
            foreach (var preview in buildPreviews)
            {
                preview.filterId = _filter;
                planet.physics.nearColliderLogic.ActiveEntityBuildCollidersInArea(preview.lpos, 8f);
            }
            return CheckBuildConditions();
        }
    }
}
