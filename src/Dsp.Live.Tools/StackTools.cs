using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>Buildings that go onto others: storage on storage, laboratories in a tower, spray coaters and monitors on belts.</summary>
    public static class StackTools
    {
        [LiveTool("put_on", "Puts a building onto another one of the planet the player is on, as by hand: a storage box, storage tank or matrix lab on top of its like, a logistics distributor on a storage box, a spray coater or a traffic monitor over a belt. The game checks it; drones build it from what the player carries.")]
        public static object PutOn(
            [Arg("The building's item name or id")] string item,
            [Arg("The id of the building or belt it goes onto; the top of a stack is found by itself. Below zero for one that waits to be built")] int id,
            [Arg("Quarter turns clockwise, 0 to 3. Over a belt the turns that fit are found by themselves")] int turns = 0,
            [Arg("How many to stack")] int count = 1,
            [Arg("Only check it, build nothing")] bool checkOnly = false,
            [Arg("Finish it at once, from any distance, without drones or the items it costs")] bool instant = false)
        {
            const int Highest = 60;
            var factory = Here.LocalFactory();
            var building = Here.Item(item);
            var model = Hands.Model(building);
            if (!model.multiLevel && model.addonType == EAddonType.None)
            {
                throw new ToolException($"{building.name} doesn't go onto another building; build puts it on the ground");
            }
            if (count < 1 || count > Highest)
            {
                throw new ToolException($"count goes from 1 to {Highest}");
            }
            if (model.addonType != EAddonType.None && count > 1)
            {
                throw new ToolException($"Only one {building.name} goes onto a building");
            }
            if (checkOnly && count > 1)
            {
                throw new ToolException("Check one at a time: whether the next one fits shows once the one below it is there");
            }
            var on = Hands.Object(factory, id);
            var ordered = new List<int>();
            object objections = Array.Empty<object>();
            var accepted = true;
            using (new Hands(factory, building, instant ? count : 0))
            {
                for (var i = 0; i < count && accepted; i++)
                {
                    var before = BlueprintTools.Waiting(factory);
                    accepted = model.addonType == EAddonType.None
                        ? StackHand.Put(building, on, turns, !checkOnly, out objections)
                        : AddonHand.Put(building, on, turns, !checkOnly, out objections);
                    var added = BlueprintTools.Waiting(factory).Except(before);
                    ordered.AddRange(added);
                }
            }
            var built = instant && ordered.Count > 0 ? BlueprintTools.Finish(factory, ordered) : null;
            return new
            {
                accepted,
                objections,
                item = building.name,
                orders = built == null ? ordered.Select(o => -o) : null,
                built,
            };
        }
    }

    /// <summary>The game's own tool for single buildings, for one more on top of a stack.</summary>
    internal sealed class StackHand : BuildTool_Click, IDisposable
    {
        private StackHand(ItemProto building)
        {
            _Init(GameMain.data);
            SetFactoryReferences();
            handItem = building;
            handPrefabDesc = Hands.Model(building);
        }

        public static bool Put(ItemProto building, int on, int turns, bool build, out object objections)
        {
            using var hand = new StackHand(building);
            hand.PointAt(hand.Top(on));
            hand.yaw = turns * 90f;
            hand.tmpPackage = Hands.Copy(hand.player.package);
            hand.tmpInhandId = hand.player.inhandItemId;
            hand.tmpInhandCount = hand.player.inhandItemCount;
            hand.controller.cmd.stage = 0;
            hand.DeterminePreviews();
            hand.planet.physics.nearColliderLogic.ActiveBuildPreviewsNear(hand.buildPreviews.ToArray(), hand.buildPreviews.Count);
            var accepted = hand.CheckBuildConditions();
            objections = Previews.Objections(hand.buildPreviews);
            if (accepted && build)
            {
                hand.CreatePrebuilds();
            }
            return accepted;
        }

        public void Dispose()
        {
            _Free();
        }

        /// <summary>The top of the stack a building is in, where the mouse points to as well (<c>UpdateRaycast</c>).</summary>
        private int Top(int id)
        {
            const int Above = 15;
            const int Most = 200;
            for (var i = 0; i < Most; i++)
            {
                factory.ReadObjectConn(id, Above, out _, out var next, out _);
                if (next == 0)
                {
                    break;
                }
                id = next;
            }
            var kind = GetObjectProtoId(id);
            var goesOn = kind == handItem.ID || (handPrefabDesc.multiLevelAlternativeIds ?? Array.Empty<int>()).Contains(kind);
            return goesOn ? id : throw new ToolException($"{handItem.name} doesn't go onto {Here.ItemName(kind)}");
        }

        private void PointAt(int id)
        {
            castObject = true;
            castObjectId = id;
            castObjectPos = GetObjectPose(id).position;
            cursorTarget = castObjectPos;
            castGroundPosSnapped = castObjectPos;
            cursorValid = true;
            multiLevelCovering = true;
        }
    }

    /// <summary>The game's own tool for what is added to a belt or a storage box.</summary>
    internal sealed class AddonHand : BuildTool_Addon, IDisposable
    {
        private AddonHand(ItemProto building)
        {
            _Init(GameMain.data);
            SetFactoryReferences();
            handItem = building;
            handPrefabDesc = Hands.Model(building);
        }

        public static bool Put(ItemProto building, int on, int turns, bool build, out object objections)
        {
            using var hand = new AddonHand(building);
            hand.PointAt(on);
            var quarters = hand.handPrefabDesc.addonType == EAddonType.Belt ? new[] { turns, turns + 1, turns + 2, turns + 3 } : new[] { turns };
            var accepted = quarters.Any(hand.Try);
            objections = Previews.Objections(hand.buildPreviews);
            if (accepted && build)
            {
                hand.CreatePrebuilds();
            }
            return accepted;
        }

        public void Dispose()
        {
            _Free();
        }

        /// <summary>One frame of the game's own tool (<c>_OnTick</c>).</summary>
        private bool Try(int quarter)
        {
            yaw = quarter % 4 * 90f;
            tmpPackage = Hands.Copy(player.package);
            tmpInhandId = player.inhandItemId;
            tmpInhandCount = player.inhandItemCount;
            controller.cmd.stage = 0;
            DeterminePreviews();
            ActiveColliders();
            if (handPrefabDesc.addonType == EAddonType.Belt)
            {
                ForgetBelts();
                for (var i = 0; i < buildPreviews.Count; i++)
                {
                    FindPotentialBelt(i);
                    SnapToBelt(i);
                    SnapToBeltAutoAdjust(i);
                }
                ForgetBelts();
                for (var i = 0; i < buildPreviews.Count; i++)
                {
                    FindPotentialBeltStrict(i);
                }
            }
            return CheckBuildConditions();
        }

        private void ForgetBelts()
        {
            var found = (int[])BeltsFound.GetValue(this);
            Array.Clear(found, 0, found.Length);
        }

        private static readonly System.Reflection.FieldInfo BeltsFound = HarmonyLib.AccessTools.Field(typeof(BuildTool_Addon), "potentialBeltCursorArray")
            ?? throw new MissingFieldException(nameof(BuildTool_Addon), "potentialBeltCursorArray");

        private void PointAt(int id)
        {
            var model = GetPrefabDesc(id);
            var goesOn = handPrefabDesc.addonType == EAddonType.Belt
                ? model.isBelt || (model == handPrefabDesc && model.multiLevel)
                : model.isStorage && !model.isBattleBase;
            if (!goesOn)
            {
                throw new ToolException($"{handItem.name} doesn't go onto {GetItemProto(id).name}");
            }
            const int Above = 15;
            const int Most = 200;
            for (var i = 0; i < Most && handPrefabDesc.addonType == EAddonType.Storage; i++)
            {
                factory.ReadObjectConn(id, Above, out _, out var next, out _);
                if (next == 0)
                {
                    break;
                }
                id = next;
            }
            castObjectId = id;
            castObjectPos = GetObjectPose(id).position;
            castGroundPosSnapped = castObjectPos;
            cursorTarget = castObjectPos;
            cursorValid = true;
            multiLevelCovering = handPrefabDesc.addonType == EAddonType.Storage || model.multiLevel;
        }
    }
}
