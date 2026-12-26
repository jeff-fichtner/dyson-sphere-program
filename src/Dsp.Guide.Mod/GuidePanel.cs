using System.Collections.Generic;
using System.Linq;
using Dsp.Guide;
using UnityEngine;
using UnityEngine.UI;

namespace Dsp.Guide.Mod;

/// <summary>How much of the guide shows, in the order the key goes through.</summary>
internal enum View
{
    Full,
    Titles,
    Hidden,
}

/// <summary>
/// The panel at the top left: under the research queue, and to the right of where the game lists the Dark Fog and the
/// planet's shield. It lies under the game's windows, hides and fades with the rest of the screen, and the mouse goes through it.
/// </summary>
internal sealed class GuidePanel
{
    private const float Left = 340;

    /// <summary>How far the names in the game's list of the Dark Fog reach from its left edge.</summary>
    private const float ListWidth = 250;

    private const float Top = -110;

    /// <summary>How far the game's attack alarm reaches below its middle: its words, and under them where the attackers are.</summary>
    private const float AlarmDepth = 20;

    /// <summary>What stays free at the bottom, for the game's build bar.</summary>
    private const float BuildBar = 100;

    private const float Width = 330;
    private const int Edge = 10;

    private static readonly Color Ground = new(0.05f, 0.07f, 0.09f, 0.72f);
    private static readonly Color Accent = new(0.98f, 0.66f, 0.22f);
    private static readonly Color Bright = new(0.95f, 0.95f, 0.95f);
    private static readonly Color Plain = new(0.82f, 0.84f, 0.86f);
    private static readonly Color Quiet = new(0.68f, 0.68f, 0.68f);

    private GameObject? _panel;
    private bool _covered;

    /// <summary>What the panel holds now, apart from the lines that change.</summary>
    private string _shown = "";

    /// <summary>The lines that change while the steps stay: what each needs, and the way there.</summary>
    private readonly List<(Text? Needs, Text? Where)> _live = [];

    /// <summary>
    /// Keeps the panel out of the way: gone under the screens that fill the window, in a fight, while a blueprint is laid and
    /// when the mecha is down, as the game has it with its own; beside the game's list of the Dark Fog, and under its alarm.
    /// </summary>
    public void GiveWay()
    {
        var game = UIRoot.instance.uiGame;
        var player = GameMain.mainPlayer;
        _covered = game.techTree.active || game.starmap.active || game.dashboard.active || game.dysonEditor.active || game.escMenu.active || game.zScreen.active
            || !player.isAlive || player.controller.actionBuild.blueprintMode != EBlueprintMode.None;
        if (_panel == null)
        {
            return;
        }
        if (_panel.activeSelf == _covered)
        {
            _panel.SetActive(!_covered);
        }
        // The game moves its list of the Dark Fog and its alarm aside for its own panels, and this one moves with them.
        var place = (RectTransform)_panel.transform;
        var corner = Corner(place.rect.height);
        if ((place.anchoredPosition - corner).sqrMagnitude > 0.25f)
        {
            place.anchoredPosition = corner;
        }
    }

    /// <summary>Where the top left corner goes. A panel too long to fit between the alarm and the build bar stays off the bar.</summary>
    private static Vector2 Corner(float height)
    {
        var game = UIRoot.instance.uiGame;
        var list = game.dfMonitor;
        var alarm = game.dfAssaultTip;
        var left = list.active ? Mathf.Max(Left, ((RectTransform)list.transform).anchoredPosition.x + ListWidth) : Left;
        if (!alarm.active)
        {
            return new Vector2(left, Top);
        }
        var lowest = height + BuildBar - game.lowGroup.rect.height;
        return new Vector2(left, Mathf.Min(Top, Mathf.Max(alarm.rectTrans.anchoredPosition.y - AlarmDepth, lowest)));
    }

    public void Remove()
    {
        if (_panel != null)
        {
            // Unity takes it away at the end of the frame: until then it would show through the next one.
            _panel.SetActive(false);
            Object.Destroy(_panel);
            _panel = null;
        }
        _live.Clear();
        _shown = "";
    }

    /// <summary>Shows these steps. A panel that already does is left standing, and only its changing lines are brought up to date.</summary>
    public void Draw(View view, List<Step> steps, Facts facts, Book book)
    {
        var holds = view + "\n" + string.Join("\n", steps.Select(s => $"{s.Goal}|{s.Title}|{s.Detail}|{s.Why}|{s.Needs.Count > 0}|{Panel.Where(s, facts) != null}"));
        if (_panel != null && holds == _shown)
        {
            Recount(steps, facts, book);
            return;
        }
        Remove();
        if (view == View.Hidden || steps.Count == 0)
        {
            return;
        }
        var panel = Frame();
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (view == View.Titles)
            {
                Line(panel, step.Title, 14, Bright, FontStyle.Bold);
                continue;
            }
            Line(panel, step.Goal, 12, Accent, FontStyle.Bold, i == 0 ? 0 : 10);
            Line(panel, step.Title, i == 0 ? 17 : 15, Bright, FontStyle.Bold);
            if (step.Detail != null)
            {
                Line(panel, step.Detail, 13, Plain);
            }
            var needs = step.Needs.Count > 0 ? Line(panel, "", 13, Plain, FontStyle.Bold) : null;
            var where = Panel.Where(step, facts) != null ? Line(panel, "", 13, Plain) : null;
            if (step.Why != null)
            {
                Line(panel, step.Why, 12, Quiet);
            }
            _live.Add((needs, where));
        }
        _panel = panel;
        _shown = holds;
        Recount(steps, facts, book);
        panel.SetActive(!_covered);
        // Its height decides where it goes, so it is laid out now and not at the end of the frame.
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)panel.transform);
    }

    /// <summary>Brings what the player carries, and how far each place is, up to date.</summary>
    public void Recount(List<Step> steps, Facts facts, Book book)
    {
        for (var i = 0; i < _live.Count; i++)
        {
            var (needs, where) = _live[i];
            if (needs != null)
            {
                var parts = Panel.Needs(steps[i], facts, book).Select(n => $"<color={(n.Enough ? "#66E666" : "#FF8C66")}>{n.Text}</color>");
                needs.text = string.Join("\n", parts);
            }
            if (where != null)
            {
                where.text = Panel.Where(steps[i], facts) ?? "";
            }
        }
    }

    private static GameObject Frame()
    {
        var panel = new GameObject("guide-panel", typeof(RectTransform));
        // Built out of sight, so that nothing shows half done.
        panel.SetActive(false);
        var place = (RectTransform)panel.transform;
        place.SetParent(UIRoot.instance.uiGame.lowGroup, false);
        place.anchorMin = new Vector2(0, 1);
        place.anchorMax = new Vector2(0, 1);
        place.pivot = new Vector2(0, 1);
        place.anchoredPosition = new Vector2(Left, Top);
        place.sizeDelta = new Vector2(Width, 0);

        var ground = panel.AddComponent<Image>();
        ground.color = Ground;
        ground.raycastTarget = false;

        var column = panel.AddComponent<VerticalLayoutGroup>();
        column.padding = new RectOffset(Edge, Edge, Edge, Edge);
        column.spacing = 2;
        column.childControlWidth = true;
        column.childControlHeight = true;
        column.childForceExpandWidth = true;
        column.childForceExpandHeight = false;

        var fit = panel.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return panel;
    }

    /// <summary>One line, wrapped to the panel, in the game's own typeface.</summary>
    private static Text Line(GameObject panel, string words, int size, Color color, FontStyle style = FontStyle.Normal, int above = 0)
    {
        if (above > 0)
        {
            var gap = new GameObject("gap", typeof(RectTransform));
            gap.transform.SetParent(panel.transform, false);
            gap.AddComponent<LayoutElement>().preferredHeight = above;
        }
        var line = new GameObject("line", typeof(RectTransform));
        line.transform.SetParent(panel.transform, false);
        var text = line.AddComponent<Text>();
        text.font = UIRoot.instance.uiGame.dfMonitor.observeLvTipText.font;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = color;
        text.supportRichText = true;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        text.text = words;
        return text;
    }
}
