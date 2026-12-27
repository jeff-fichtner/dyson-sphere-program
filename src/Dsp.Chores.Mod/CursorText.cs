using UnityEngine;
using UnityEngine.UI;

namespace Dsp.Chores.Mod;

/// <summary>
/// The game's text at the cursor while a chore shows: whole on the screen, and on a dark ground, because it is longer than what the
/// game writes there and often lies over other words.
/// </summary>
internal sealed class CursorText
{
    private const float Margin = 8;

    private static readonly Color Dark = new(0, 0, 0, 0.7f);

    private Image? _ground;

    /// <summary>Called after the game has put its text in place for the frame.</summary>
    public void Place(bool shows)
    {
        var tips = UIRoot.instance.uiGame.generalTips;
        var text = tips.buildCursorTextComp;
        if (!shows || string.IsNullOrEmpty(text.text))
        {
            Hide();
            return;
        }
        if (_ground == null)
        {
            _ground = Ground(text);
        }
        var screen = tips.panelRect;
        var cursor = Input.mousePosition;
        var size = new Vector2(text.preferredWidth, text.preferredHeight);
        var (left, top) = Beside.Cursor(cursor.x / Screen.width * screen.width, cursor.y / Screen.height * screen.height, size.x, size.y, screen.width, screen.height);
        var corner = new Vector2((float)left, (float)top);
        // The words hang from the upper edge of their box, and the game places the box by its lower one.
        var words = text.rectTransform;
        words.anchoredPosition = corner - new Vector2(0, words.rect.yMax);

        var ground = _ground.rectTransform;
        ground.anchoredPosition = corner + new Vector2(-Margin, Margin);
        ground.sizeDelta = size + new Vector2(2 * Margin, 2 * Margin);
        _ground.gameObject.SetActive(true);
    }

    /// <summary>Takes the dark ground away; the words are the game's.</summary>
    public void Hide()
    {
        if (_ground != null)
        {
            _ground.gameObject.SetActive(false);
        }
    }

    private static Image Ground(Text text)
    {
        var words = text.rectTransform;
        var ground = new GameObject("chores-text-ground", typeof(RectTransform)).AddComponent<Image>();
        var place = ground.rectTransform;
        place.SetParent(words.parent, false);
        // Just under the words.
        place.SetSiblingIndex(words.GetSiblingIndex());
        place.anchorMin = words.anchorMin;
        place.anchorMax = words.anchorMin;
        place.pivot = new Vector2(0, 1);
        ground.color = Dark;
        ground.raycastTarget = false;
        return ground;
    }
}
