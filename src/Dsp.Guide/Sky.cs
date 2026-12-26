namespace Dsp.Guide;

/// <summary>How the game numbers what is in the sky.</summary>
public static class Sky
{
    /// <summary>
    /// The star a number belongs to: a star has its own number times 100, its planets come right after that, and above a
    /// million are the Dark Fog's hives. 0 for a hive, and for nothing.
    /// </summary>
    public static int StarOf(int body)
    {
        return body is >= 100 and < 1000000 ? body / 100 : 0;
    }
}
