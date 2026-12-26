using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Dsp.Chores.Mod;

/// <summary>
/// A build tool beside the game's own ones: it shows what a chore would place, as the game shows what is about to be built, and
/// places it as plans for the drones. What may stand where, and what it costs, is the game's own check.
/// </summary>
public sealed class ChoreTool : BuildTool_Click
{
    /// <summary>The build mode this tool answers to. The game's own are -4 to 5.</summary>
    private const int Mode = -20;

    /// <summary>How often it reckons again with the places the game refused.</summary>
    private const int Rounds = 6;

    private Chore _chore;
    private Reckoning? _reckoning;
    private Task<Outcome>? _work;
    private Outcome? _shown;
    private int _kind;
    private int? _limit;
    private int _rounds;
    private int _shownTicks;
    private bool _place;
    private Vector3 _aimed;

    /// <summary>What the preview says, without the game around it.</summary>
    public IReadOnlyList<string> Lines => _shown?.Lines ?? [];

    /// <summary>Whether the places shown are tried, and the key places them.</summary>
    private bool Settled => _shown != null && _work == null && _rounds >= Rounds;

    /// <summary>The key was pressed: it shows the chore, or places what it shows. Before there is something to see it does nothing.</summary>
    public void Press(Chore chore)
    {
        if (active && _chore == chore)
        {
            _place = Settled;
            return;
        }
        // The game puts what is in the hand back into the inventory, as it does when a building is put away.
        player.SetHandItems(0, 0);
        actionBuild.blueprintMode = EBlueprintMode.None;
        buildPreviews.Clear();
        Forget();
        _chore = chore;
        controller.cmd.type = ECommand.Build;
        controller.cmd.mode = Mode;
        controller.cmd.stage = 0;
        controller.cmd.refId = 0;
    }

    public override bool DetermineActive()
    {
        return actionBuild.blueprintMode == EBlueprintMode.None && controller.cmd.type == ECommand.Build && controller.cmd.mode == Mode;
    }

    public override void EscLogic()
    {
        base.EscLogic();
        if (!active)
        {
            Leave();
        }
    }

    /// <summary>Reads what the chore needs at a place on the ground.</summary>
    public void Aim(Vector3 at)
    {
        castGroundPosSnapped = at;
        cursorTarget = at;
        _reckoning = Reckoning.Read(gameData, factory, _chore, at);
    }

    /// <summary>Works the chore out, on any thread.</summary>
    public Outcome Reckon()
    {
        return _reckoning!.Reckon(_kind % _reckoning.Kinds, _limit);
    }

    /// <summary>Puts an outcome into the preview.</summary>
    public void Show(Outcome outcome)
    {
        _shown = outcome;
        _shownTicks = 0;
        buildPreviews.Clear();
        foreach (var spot in outcome.Spots)
        {
            var item = LDB.items.Select(spot.Kind.Item);
            var reach = item.prefabDesc.buildCollider.ext.magnitude + 4;
            var preview = new BuildPreview();
            preview.ResetAll();
            preview.item = item;
            preview.desc = item.prefabDesc;
            preview.needModel = item.prefabDesc.lodCount > 0 && item.prefabDesc.lodMeshes[0] != null;
            preview.genNearColliderArea2 = reach * reach;
            preview.lpos = preview.lpos2 = GameFacts.To(spot.At);
            preview.lrot = preview.lrot2 = GameFacts.To(spot.Turn);
            buildPreviews.Add(preview);
        }
        Refresh();
    }

    /// <summary>The game's own check of everything shown, with what the player carries.</summary>
    public void Check()
    {
        Refresh();
        CheckBuildConditions();
        Uncover();
        if (buildPreviews.Take(_shown!.Count).All(p => p.condition == EBuildCondition.Ok))
        {
            return;
        }
        // A tower that only serves what the player doesn't carry stays out with it.
        foreach (var tower in buildPreviews.Skip(_shown.ForCarried).Where(p => p.condition == EBuildCondition.Ok))
        {
            tower.condition = EBuildCondition.NotEnoughItem;
        }
    }

    /// <summary>
    /// The game's own check of the places alone, as if the player carried enough. What it refuses is noted, so that the next
    /// reckoning keeps away from there.
    /// </summary>
    /// <returns>How many it refused.</returns>
    public int Try()
    {
        Refresh();
        tmpPackage = new StorageComponent(Math.Max(1, buildPreviews.Count));
        foreach (var kind in buildPreviews.GroupBy(p => p.item.ID))
        {
            tmpPackage.AddItemStacked(kind.Key, kind.Count(), 0, out _);
        }
        CheckBuildConditions();
        Uncover();
        var refused = Enumerable.Range(0, buildPreviews.Count)
            .Where(i => buildPreviews[i].condition is not (EBuildCondition.Ok or EBuildCondition.NotEnoughItem or EBuildCondition.OutOfReach))
            .Select(i => _shown!.Spots[i])
            .ToList();
        _reckoning!.Ground.Refused.AddRange(refused);
        return refused.Count;
    }

    protected override void _OnOpen()
    {
        // The game hides its label of the ore under the cursor while something is built, but not one the cursor is on.
        UIRoot.instance.uiGame.veinDetail.cursorNode._Close();
    }

    protected override void _OnClose()
    {
        base._OnClose();
        Forget();
    }

    protected override void _OnTick(long time)
    {
        try
        {
            Tick();
        }
        catch
        {
            // The game writes the error to its log; the preview goes, so that it isn't one at every tick.
            UIRealtimeTip.Popup("The chore failed. The game's log says why");
            Leave();
            throw;
        }
    }

    private void Tick()
    {
        if (_reckoning == null && !Find())
        {
            Say(["Point at the ground"], -1);
            return;
        }
        Follow();
        Choose();
        if (_work is { IsCompleted: true } done)
        {
            _work = null;
            // An error in the reckoning comes out here, on the game's thread.
            Show(done.GetAwaiter().GetResult());
        }
        if (_shown == null)
        {
            Say(["Reckoning…"], 0);
            return;
        }

        UpdateCollidersForCursor();
        UpdatePreviewModels(actionBuild.model);
        _shownTicks++;
        // What stands near a new preview gets its shape with the first tick, so the second one tells.
        if (_work == null && _rounds < Rounds && _shownTicks == 2)
        {
            _rounds = Try() > 0 ? _rounds + 1 : Rounds;
            if (_rounds < Rounds)
            {
                Start();
            }
            // The rest of the tick counts with what the player really carries.
            Array.Copy(player.package.grids, (tmpPackage = new StorageComponent(player.package.size)).grids, player.package.size);
            tmpInhandId = player.inhandItemId;
            tmpInhandCount = player.inhandItemCount;
        }
        Check();
        UpdatePreviewModelConditions(actionBuild.model);
        UpdateGizmos(actionBuild.model);

        var ready = buildPreviews.Count(p => p.condition == EBuildCondition.Ok);
        Say([.. _shown.Lines, .. Refusals(), Keys(ready, Settled)], ready > 0 ? 0 : -1);
        if (_place && Settled)
        {
            _place = false;
            Place(ready);
        }
    }

    private bool Find()
    {
        // The game's search under the cursor wants a building in the hand; which one makes no difference to the ground.
        handPrefabDesc = LDB.items.Select(2201).prefabDesc;
        UpdateRaycast();
        if (!castGround)
        {
            return false;
        }
        Aim(castGroundPos);
        _aimed = castGroundPos;
        _rounds = 0;
        Start();
        return true;
    }

    /// <summary>While there is nothing to do where the player points, it looks again wherever they point next.</summary>
    private void Follow()
    {
        // A few looks a second are enough, and only where the cursor has moved to.
        if (_shown is not { Elsewhere: true } || _work != null || _shownTicks < 10)
        {
            return;
        }
        _shownTicks = 0;
        UpdateRaycast();
        if (castGround && (castGroundPos - _aimed).sqrMagnitude > 1)
        {
            Find();
        }
    }

    /// <summary>Another kind of building, or one more or less.</summary>
    private void Choose()
    {
        if (_work != null || _shown is not { Elsewhere: false })
        {
            return;
        }
        if (VFInput._switchModelStyle.onDown && _reckoning!.Kinds > 1)
        {
            _kind++;
            _limit = null;
        }
        else if (VFInput._cursorPlusKey.onDown)
        {
            _limit = _shown.Count + 1;
        }
        else if (VFInput._cursorMinusKey.onDown && _shown.Count > 1)
        {
            _limit = _shown.Count - 1;
        }
        else
        {
            return;
        }
        _rounds = 0;
        Start();
    }

    private void Start()
    {
        // The work goes on with these even when the preview is put away meanwhile.
        var (reckoning, kind, limit) = (_reckoning!, _kind % _reckoning!.Kinds, _limit);
        _work = Task.Run(() => reckoning.Reckon(kind, limit));
    }

    /// <summary>Readies the preview for the game's check, which only looks at what is not refused yet, and measures from the ground under the cursor.</summary>
    private void Refresh()
    {
        castObjectId = 0;
        multiLevelCovering = false;
        dotCount = buildPreviews.Count;
        if (buildPreviews.Count > 0)
        {
            controller.cmd.test = buildPreviews[0].lpos;
        }
        foreach (var preview in buildPreviews)
        {
            preview.condition = EBuildCondition.Ok;
            preview.coverObjId = 0;
            preview.willRemoveCover = false;
            preview.willReconstructCover = false;
            preview.parameters = null;
            preview.paramCount = 0;
            if (preview.desc.isEjector)
            {
                // The orbit, no boost, and no hopping to other orbits: those are the player's to choose.
                preview.parameters = [_shown!.SwarmOrbit, 0, 0];
                preview.paramCount = 3;
            }
        }
    }

    /// <summary>The game offers to build over a building of the same kind; a chore changes nothing that stands.</summary>
    private void Uncover()
    {
        foreach (var preview in buildPreviews.Where(p => p.coverObjId != 0))
        {
            preview.coverObjId = 0;
            preview.condition = EBuildCondition.Collide;
        }
    }

    private IEnumerable<string> Refusals()
    {
        return buildPreviews
            .Where(p => p.condition is not (EBuildCondition.Ok or EBuildCondition.NotEnoughItem))
            .GroupBy(p => p.conditionText)
            .Select(g => $"{g.Count()} can't be placed: {g.Key}");
    }

    private string Keys(int ready, bool settled)
    {
        var keys = new List<string>();
        if (ready > 0 && settled)
        {
            keys.Add($"{ChoresPlugin.KeyOf(_chore)} places {(ready == buildPreviews.Count ? "all" : $"the {ready} you have")}");
        }
        else if (!settled && !_shown!.Elsewhere)
        {
            keys.Add("Trying the places…");
        }
        if (_reckoning!.Kinds > 1 && !_shown!.Elsewhere)
        {
            keys.Add("Tab for another kind");
        }
        if (_shown!.Count > 0)
        {
            keys.Add("+ and - for more or fewer");
        }
        keys.Add("Esc cancels");
        return string.Join(" · ", keys);
    }

    private void Say(IEnumerable<string> lines, int state)
    {
        actionBuild.model.cursorText = string.Join("\r\n", lines.SelectMany(Words.Wrap));
        actionBuild.model.cursorState = state;
        UICursor.SetCursor(state < 0 ? ECursor.Ban : ECursor.Default);
    }

    private void Place(int ready)
    {
        if (ready == 0)
        {
            return;
        }
        var missing = Words.Missing(_shown!.Spots);
        CreatePrebuilds();
        UIRealtimeTip.Popup($"{ready} planned for the drones" + string.Concat(missing.Select(m => $", {m.Short} {m.Name} short")));
        Leave();
    }

    /// <summary>Out of the build mode, as when the game's own tools are put away.</summary>
    private void Leave()
    {
        controller.cmd.SetNoneCommand();
        _Close();
    }

    private void Forget()
    {
        _reckoning = null;
        _work = null;
        _shown = null;
        _kind = 0;
        _limit = null;
        _rounds = 0;
        _place = false;
    }
}
