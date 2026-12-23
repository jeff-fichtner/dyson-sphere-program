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

    [Theory]
    [InlineData("", false)]
    [InlineData("Copies", false)]
    [InlineData("../Edited", true)]
    [InlineData("../..Edited", true)]
    public void TheEditedSavesFolder_IsOutsideTheSaveFolder(string fromSaves, bool allowed)
    {
        var root = Directory.CreateTempSubdirectory("dsp-settings-");
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "DSPGAME.exe"), "");
            var saves = root.CreateSubdirectory("Save").FullName;
            var edited = Directory.CreateDirectory(Path.Combine(saves, fromSaves)).FullName;
            string Folder(string name) => name switch
            {
                "DSP_SAVE_DIR" => saves,
                "DSP_EDITED_SAVE_DIR" => edited,
                _ => root.FullName,
            };

            if (allowed)
            {
                Assert.Equal(edited, Settings.FromVariables(Folder).EditedSaves);
                return;
            }
            var ex = Assert.Throws<SettingsException>(() => Settings.FromVariables(Folder));
            Assert.Contains("DSP_EDITED_SAVE_DIR", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            root.Delete(recursive: true);
        }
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
