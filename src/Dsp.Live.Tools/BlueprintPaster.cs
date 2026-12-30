using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>
    /// The game's own blueprint paste tool, worked by code instead of the mouse: the same placement, the
    /// same checks and the same construction orders. It is never opened as the player's tool, so it shows
    /// nothing and needs none of the pictures the game's own one sets up.
    /// Setting it up this way comes from Spherewright (MIT, see mods/CREDITS.md).
    /// </summary>
    internal sealed partial class BlueprintPaster : BuildTool_BlueprintPaste, IDisposable
    {
        private static readonly FieldInfo ReformGridIds = typeof(BuildTool_BlueprintPaste)
            .GetField("reformGridIds", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException("BuildTool_BlueprintPaste has no reformGridIds: the game's paste tool has changed");

        public BlueprintPaster()
        {
            _Init(GameMain.data);
            SetFactoryReferences();
        }

        public IReadOnlyList<BuildPreview> Placed => bpPool.Take(bpCursor).ToArray();

        /// <summary>Works out where every building goes with the blueprint's anchor at a place on the ground.</summary>
        public void PutAt(BlueprintData data, Vector3 place, int quarterTurns)
        {
            blueprint = data;
            yaw = quarterTurns * 90f;
            castGroundPosSnapped = planet.aux.Snap(place, true);
            // Orbital collectors stand only on the equator, which the game looks for here.
            cursorTarget = castGroundPosSnapped;
            dotsSnapped[0] = BlueprintUtils.RecalculateCursorPos(castGroundPosSnapped, yaw, data, 0, segment);
            BlueprintUtils.SnapTropic(actionBuild, data, dotsSnapped, dotsCursor, yaw, segment);
            gratBoxCursor = BlueprintUtils.GenerateAreaGratBoxByBPData(data, bpGratBoxArr, bpGratBoxConditionArr, dotsSnapped, dotsCursor, yaw, segment);
            bpCursor = BlueprintUtils.InitBuildPreviewByBPData(data, ref bpPool, dotsCursor);
            Refresh(false);
        }

        /// <summary>
        /// Asks the game whether it would build this here; each preview then holds its own answer. How big a
        /// blueprint may be depends on research, but one building is what a player places by hand, so the
        /// limit doesn't count for it.
        /// </summary>
        public bool Check()
        {
            var history = GameMain.history;
            var limit = history.blueprintLimit;
            if (blueprint.buildings.Length == 1)
            {
                history.blueprintLimit = Math.Max(limit, 1);
            }
            try
            {
                // Over a gas giant the game refuses every blueprint here, also one building, which a player may place by hand.
                if (planet.type != EPlanetType.Gas && !CheckBuildConditionsPrestage())
                {
                    return false;
                }
                // The blueprint's own buildings are in each other's way too, once their shapes are there.
                ActiveColliders(actionBuild.model);
                try
                {
                    return CheckBuildConditions();
                }
                finally
                {
                    DeactiveColliders(actionBuild.model);
                }
            }
            finally
            {
                history.blueprintLimit = limit;
            }
        }

        public void Dispose()
        {
            _Free();
        }

        private void Refresh(bool withFoundation)
        {
            BlueprintUtils.RefreshBuildPreview(planet, blueprint, bpPool, ref previewReform, withFoundation, dotsSnapped, dotsCursor, bpGratBoxConditionArr, yaw, false, segment);
            if (planet.type == EPlanetType.Gas)
            {
                // Above the clouds, where the game's tool for single buildings puts what it builds.
                const float Lift = 0.025f;
                foreach (var preview in Placed)
                {
                    preview.lpos += preview.lpos.normalized * planet.realRadius * Lift;
                    preview.lpos2 = preview.lpos;
                }
            }
        }

        protected override void _OnInit()
        {
            dotsSnapped = new Vector3[1];
            dotsCursor = 1;
            bpGratBoxArr = new BPGratBox[64];
            bpGratBoxConditionArr = new IntVector4[64];
            ReformGridIds.SetValue(this, new HashSet<int>());
            useReforms = false;
            autoBuryBase = false;
        }

        protected override void _OnFree()
        {
            foreach (var preview in bpPool ?? Array.Empty<BuildPreview>())
            {
                preview?.Free();
            }
            bpPool = null;
            bpCursor = 0;
            blueprint = null;
        }
    }
}
