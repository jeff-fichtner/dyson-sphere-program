using System;

namespace Dsp.Chores;

/// <summary>Where the text at the cursor goes: beside it, and whole on the screen.</summary>
public static class Beside
{
    /// <summary>How far the text stays from the cursor, as the game's own does.</summary>
    private const double Gap = 20;

    /// <summary>How far the text stays from the screen's edges.</summary>
    private const double Edge = 12;

    /// <summary>
    /// The words' upper left corner, measured from the screen's lower left. They stand to the right of the cursor and above it, as the
    /// game's own do; to the left when there is no room, and lower near the top.
    /// </summary>
    public static (double Left, double Top) Cursor(double x, double y, double width, double height, double screenWidth, double screenHeight)
    {
        // The cursor can be outside the window.
        x = Math.Max(0, Math.Min(x, screenWidth));
        y = Math.Max(0, Math.Min(y, screenHeight));
        var left = x + Gap;
        if (left + width > screenWidth - Edge)
        {
            left = Math.Max(Edge, x - Gap - width);
        }
        var top = Math.Min(y + Gap + height, screenHeight - Edge);
        return (Math.Round(left), Math.Round(top));
    }
}
