namespace Dsp.Core.Tests;

public class SettingsTests
{
    [Fact]
    public void AMissingSetting_StopsWithItsName()
    {
        var ex = Assert.Throws<SettingsException>(() => Settings.FromVariables(_ => null));

        Assert.Contains("DSP_INSTALL", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFolderThatIsNotThere_StopsWithItsName()
    {
        var missing = Path.Combine(Path.GetTempPath(), "dsp-no-such-folder-" + Guid.NewGuid());

        var ex = Assert.Throws<SettingsException>(() => Settings.FromVariables(_ => missing));

        Assert.Contains("DSP_INSTALL", ex.Message, StringComparison.Ordinal);
        Assert.Contains("is not a folder", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnInstallWithoutTheGame_StopsWithItsName()
    {
        var empty = Directory.CreateTempSubdirectory("dsp-install-");
        try
        {
            var ex = Assert.Throws<SettingsException>(() => Settings.FromVariables(_ => empty.FullName));

            Assert.Contains("DSPGAME.exe", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            empty.Delete();
        }
    }
}
