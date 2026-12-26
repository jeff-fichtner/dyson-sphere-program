using Dsp.GameCode;

namespace Dsp.Live.Saves;

/// <summary>The game's screens as far as its building tools reach for them: there, and empty.</summary>
internal static class Screens
{
    public static void Show(GameData game)
    {
        var screens = UnityObjects.Create<UIGame>();
        screens.gameData = game;
        screens.beltBuildTip = UnityObjects.Create<UIBeltBuildTip>();
        screens.inserterBuildTip = UnityObjects.Create<UIInserterBuildTip>();
        var root = UnityObjects.Create<UIRoot>();
        root.uiGame = screens;
        Hidden.Field(typeof(UIRoot), "_instance").SetValue(null, root);
    }
}
