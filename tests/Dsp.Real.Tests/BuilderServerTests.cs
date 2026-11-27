using System.Text.Json;
using Dsp.Core.Blueprints;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Dsp.Real.Tests;

/// <summary>
/// The server with its game blueprint folder and repo blueprint folder pointed at temporary
/// copies holding a few of the user's blueprints, so writing never touches the real folders.
/// </summary>
public sealed class BuilderServerFixture : IAsyncLifetime
{
    public McpClient Client { get; private set; } = null!;
    public DirectoryInfo BlueprintFolder { get; } = Directory.CreateTempSubdirectory("dsp-game-blueprints-");
    public DirectoryInfo RepoBlueprints { get; } = Directory.CreateTempSubdirectory("dsp-repo-blueprints-");

    public async ValueTask InitializeAsync()
    {
        foreach (var name in new[] { "Circuits 360.txt", "Assembler 12 mk3.txt", "Assembler 2.txt" })
        {
            File.Copy(Path.Combine(Machine.Settings.GameBlueprints, name), Path.Combine(BlueprintFolder.FullName, name));
        }
        var library = Directory.CreateDirectory(Path.Combine(RepoBlueprints.FullName, "library"));
        File.Copy(Path.Combine(Machine.Settings.GameBlueprints, "Circuits 360.txt"), Path.Combine(library.FullName, "Circuits 360.txt"));
        var environment = ServerFixture.Environment();
        environment["DSP_BLUEPRINT_DIR"] = BlueprintFolder.FullName;
        environment["DSP_REPO_BLUEPRINTS"] = RepoBlueprints.FullName;
        Client = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "dsp-builder",
            Command = "dotnet",
            Arguments = [ServerFixture.ServerDll],
            EnvironmentVariables = environment,
        }));
    }

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
        BlueprintFolder.Delete(recursive: true);
        RepoBlueprints.Delete(recursive: true);
    }
}

public sealed class BuilderServerTests(BuilderServerFixture server) : IClassFixture<BuilderServerFixture>
{
    private async Task<(bool IsError, JsonElement Json, string Text)> Call(string tool, Dictionary<string, object?> arguments)
    {
        var result = await server.Client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken);
        var text = string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text));
        var json = result.IsError == true ? default : JsonDocument.Parse(text).RootElement.Clone();
        return (result.IsError == true, json, text);
    }

    [Fact]
    public async Task RetargetThenWrite_PutsANewBlueprintInTheAIFolder_AndLeavesTheRealFolderAlone()
    {
        var real = Snapshot(Machine.Settings.GameBlueprints);

        var (previewError, preview, previewText) = await Call("retarget_blueprint", new()
        {
            ["path"] = "Assembler 12 mk3.txt",
            ["recipe"] = "Electric Motor",
            ["machine"] = "Assembling Machine Mk.III",
            ["name"] = "Motors 12",
        });
        Assert.False(previewError, previewText);
        var id = preview.GetProperty("previewId").GetString()!;
        Assert.Equal(0, preview.GetProperty("refusals").GetArrayLength());
        Assert.False(File.Exists(Path.Combine(server.BlueprintFolder.FullName, "AI", "Motors 12.txt")));

        var (writeError, written, writeText) = await Call("write_blueprint", new() { ["previewId"] = id });
        Assert.False(writeError, writeText);
        var path = written.GetProperty("written").GetString()!;
        Assert.Equal(Path.Combine(server.BlueprintFolder.FullName, "AI", "Motors 12.txt"), path);
        var bp = BlueprintCodec.Parse(File.ReadAllText(path));
        Assert.Equal(12, bp.Buildings.Count(b => b.RecipeId > 0));

        var (againError, again, againText) = await Call("write_blueprint", new() { ["previewId"] = id });
        Assert.False(againError, againText);
        Assert.EndsWith("Motors 12 2.txt", again.GetProperty("written").GetString(), StringComparison.Ordinal);

        Assert.Equal(real, Snapshot(Machine.Settings.GameBlueprints));
    }

    [Fact]
    public async Task StretchThenRetargetThenWrite_MakesTwelveMk3GearMachines()
    {
        var (stretchError, stretched, stretchText) = await Call("stretch_blueprint", new() { ["path"] = "Assembler 2.txt", ["machines"] = 12 });
        Assert.False(stretchError, stretchText);
        var stretchId = stretched.GetProperty("previewId").GetString()!;

        var (retargetError, retargeted, retargetText) = await Call("retarget_blueprint", new()
        {
            ["preview"] = stretchId,
            ["recipe"] = "Gear",
            ["machine"] = "Assembling Machine Mk.III",
            ["name"] = "Gears 12 mk3",
        });
        Assert.False(retargetError, retargetText);
        var gears = retargeted.GetProperty("report").GetProperty("outputs").EnumerateArray().Single(o => o.GetProperty("item").GetString() == "Gear");
        Assert.Equal(12 * 90, gears.GetProperty("perMinute").GetDouble());

        var (writeError, written, writeText) = await Call("write_blueprint", new() { ["previewId"] = retargeted.GetProperty("previewId").GetString()! });
        Assert.False(writeError, writeText);
        var bp = BlueprintCodec.Parse(File.ReadAllText(written.GetProperty("written").GetString()!));
        Assert.Equal(12, bp.Buildings.Count(b => b.ItemId == 2305));
    }

    [Fact]
    public async Task StartingFromBothAFileAndAPreview_IsRefused()
    {
        var (isError, _, text) = await Call("stretch_blueprint", new() { ["path"] = "Assembler 2.txt", ["preview"] = "p1", ["machines"] = 3 });

        Assert.True(isError);
        Assert.Contains("either a blueprint path or a preview id", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefusedRetarget_HasReasonsAndNoPreview()
    {
        var (isError, json, text) = await Call("retarget_blueprint", new() { ["path"] = "Circuits 360.txt", ["recipe"] = "Plastic" });

        Assert.False(isError, text);
        Assert.False(json.TryGetProperty("previewId", out _));
        Assert.Contains("no chemical plant", json.GetProperty("refusals")[0].GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SyncBlueprints_ReportsFirst_ThenCopiesOnlyWhenAsked()
    {
        var target = Path.Combine(server.RepoBlueprints.FullName, "library", "Assembler 12 mk3.txt");

        var (reportError, report, reportText) = await Call("sync_blueprints", new());
        Assert.False(reportError, reportText);
        Assert.Contains(report.GetProperty("toCopy").EnumerateArray(), c => c.GetProperty("path").GetString() == "Assembler 12 mk3.txt");
        Assert.False(File.Exists(target));

        var (applyError, applied, applyText) = await Call("sync_blueprints", new() { ["apply"] = true });
        Assert.False(applyError, applyText);
        Assert.True(applied.GetProperty("applied").GetBoolean());
        Assert.True(File.Exists(target));
        Assert.Equal(File.ReadAllText(Path.Combine(server.BlueprintFolder.FullName, "Assembler 12 mk3.txt")), File.ReadAllText(target));
    }

    [Fact]
    public async Task AnUnknownPreview_IsNamed()
    {
        var (isError, _, text) = await Call("write_blueprint", new() { ["previewId"] = "p999" });

        Assert.True(isError);
        Assert.Contains("No preview \"p999\"", text, StringComparison.Ordinal);
    }

    private static Dictionary<string, (long, DateTime)> Snapshot(string folder)
    {
        return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)));
    }
}
