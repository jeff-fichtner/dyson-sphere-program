using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace Dsp.Chores.Mod;

/// <summary>
/// Chores on keys: miners on an ore patch, turrets round an outpost, and launchers and receivers where they work the longest. It
/// shows them first, and plans them for the drones on a second press.
/// </summary>
[BepInPlugin("dsp.chores", "Chores", "1.0.0")]
[BepInProcess("DSPGAME.exe")]
public sealed class ChoresPlugin : BaseUnityPlugin
{
    /// <summary>Keys the game uses only to pick from an open category of its build menu; F8 is the guide's.</summary>
    private static readonly Dictionary<Chore, KeyCode> Keys = new()
    {
        [Chore.Miners] = KeyCode.F9,
        [Chore.Turrets] = KeyCode.F10,
        [Chore.Launchers] = KeyCode.F3,
        [Chore.Receivers] = KeyCode.F4,
    };

    private readonly CursorText _text = new();
    private ChoreTool? _tool;
    private bool _broken;

    public static string KeyOf(Chore chore)
    {
        return Keys[chore].ToString();
    }

    private void Update()
    {
        Guarded(Work);
    }

    private void LateUpdate()
    {
        Guarded(PlaceText);
    }

    private void PlaceText()
    {
        var shows = _tool is { active: true };
        // A paused game leaves its text where it is.
        if (!shows || !GameMain.isPaused)
        {
            _text.Place(shows);
        }
    }

    private void Guarded(Action part)
    {
        if (_broken)
        {
            return;
        }
        try
        {
            part();
        }
        catch (Exception e)
        {
            // Without its tool there is nothing left to do: the mod steps aside, and the game goes on.
            _broken = true;
            _text.Hide();
            Logger.LogError($"The chores stop for this session: {e}");
        }
    }

    private void Work()
    {
        // The title screen runs a game of its own behind the menu.
        var data = GameMain.isRunning && !DSPGame.IsMenuDemo ? GameMain.data : null;
        // At tick 0 the mecha of a new game is still landing.
        if (data?.mainPlayer?.controller?.actionBuild is not { } build || GameMain.gameTick <= 0)
        {
            return;
        }
        var pressed = Keys.Where(k => Input.GetKeyDown(k.Value)).Select(k => (Chore?)k.Key).FirstOrDefault();
        if (pressed is not { } chore || VFInput.inputing || !VFInput.readyToBuild || build.planet == null || build.planet.type == EPlanetType.Gas)
        {
            return;
        }
        if (UIRoot.instance.uiGame.buildMenu.childGroup.activeInHierarchy)
        {
            // A category of the build menu is open, and there the same keys pick its buildings.
            return;
        }
        if (_tool == null || !build.tools.Contains(_tool))
        {
            // Each game has build tools of its own; the game opens, ticks and closes whatever is among them.
            _tool = new ChoreTool();
            _tool._Init(data);
            _tool.SetFactoryReferences();
            build.tools = [.. build.tools, _tool];
        }
        _tool.Press(chore);
    }
}
