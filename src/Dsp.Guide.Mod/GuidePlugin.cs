using System;
using System.IO;
using BepInEx;
using Dsp.Guide;
using UnityEngine;

namespace Dsp.Guide.Mod;

/// <summary>
/// The guide in the running game: it looks at the factory every few seconds and shows the three things to do now. It
/// reads and shows, and changes nothing in the game.
/// </summary>
[BepInPlugin("dsp.guide", "Guide", "1.0.0")]
[BepInProcess("DSPGAME.exe")]
public sealed class GuidePlugin : BaseUnityPlugin
{
    /// <summary>Seconds between counting again what the player carries and how far they are.</summary>
    private const float Recount = 0.5f;

    private Playbook _play = null!;
    private Session? _session;
    private bool _broken;

    /// <summary>How much shows; it lasts from one game to the next.</summary>
    private View _view = View.Full;

    private void Awake()
    {
        // A playbook that can't be read stops the guide here, with its reason in the log, and leaves the game alone.
        _play = Playbook.Load(Path.Combine(Path.GetDirectoryName(Info.Location)!, "playbook.json"));
    }

    private void Update()
    {
        if (_broken)
        {
            return;
        }
        try
        {
            Work();
        }
        catch (Exception e)
        {
            // Without a panel there is nothing left to show: the guide steps aside, and the game goes on.
            _broken = true;
            Logger.LogError($"The guide stops for this session: {e}");
            _session?.Panel.Remove();
        }
    }

    private void OnDestroy()
    {
        _session?.Panel.Remove();
    }

    private void Work()
    {
        // The title screen runs a game of its own behind the menu.
        var data = GameMain.isRunning && !DSPGame.IsMenuDemo ? GameMain.data : null;
        if (_session != null && _session.Data != data)
        {
            _session.Panel.Remove();
            _session = null;
        }
        // At tick 0 the mecha of a new game is still landing.
        if (data?.mainPlayer == null || GameMain.gameTick <= 0)
        {
            return;
        }
        _session ??= new Session(data, _play, e => Logger.LogError($"A look at the game failed: {e}"));
        if (Input.GetKeyDown(KeyCode.F8))
        {
            _view = _view == View.Hidden ? View.Full : _view + 1;
            _session.Draw(_view);
        }
        _session.GoOn(_view);
        _session.Panel.GiveWay();
    }

    /// <summary>The guide beside one game.</summary>
    private sealed class Session
    {
        private readonly GameReader _reader;
        private readonly Book _book;
        private readonly Watch _watch;
        private float _recounted;

        public Session(GameData data, Playbook play, Action<Exception> complain)
        {
            Data = data;
            _reader = new GameReader(play);
            _book = GameBook.Read();
            var judge = new Judge(play, _book);
            _watch = new Watch(play.Look, () => _reader.Read(data), () => _reader.Latest!, facts => judge.Choose(facts), complain);
            Panel = new GuidePanel();
        }

        public GameData Data { get; }

        public GuidePanel Panel { get; }

        public void GoOn(View view)
        {
            var now = Time.realtimeSinceStartup;
            if (_watch.GoOn(now))
            {
                Draw(view);
            }
            else if (view == View.Full && now - _recounted > Recount && _watch.Latest is { } latest)
            {
                _recounted = now;
                latest.Facts.Player = _reader.Player(Data);
                Panel.Recount(latest.Advice.Top, latest.Facts, _book);
            }
        }

        public void Draw(View view)
        {
            if (_watch.Latest is { } latest)
            {
                Panel.Draw(view, latest.Advice.Top, latest.Facts, _book);
            }
        }
    }
}
