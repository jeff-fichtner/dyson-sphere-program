using Dsp.Live.Protocol;
using Newtonsoft.Json.Linq;

namespace Dsp.Core.Tests.Live;

public class McpEndpointTests
{
    private static readonly ToolCatalog Catalog = ToolCatalog.From([typeof(Tools)]);

    private static readonly McpEndpoint Endpoint = new(
        "test",
        "1.0",
        "How to use it",
        Catalog.List,
        (name, arguments) => (Answer)Catalog.Call(name, arguments)!);

    [Theory]
    [InlineData("2025-03-26", "2025-03-26")]
    [InlineData("2099-01-01", "2025-06-18")]
    public void Initialize_KeepsAVersionItKnows_AndOffersItsNewestOtherwise(string asked, string expected)
    {
        var result = Send("initialize", new { protocolVersion = asked })["result"]!;
        Assert.Equal(expected, (string?)result["protocolVersion"]);
    }

    [Fact]
    public void Notification_GetsNoReply()
    {
        Assert.Null(Endpoint.Handle("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));
    }

    [Fact]
    public void ToolsList_GivesEachArgumentItsTypeAndWhetherItIsRequired()
    {
        var tool = Send("tools/list", new { })["result"]!["tools"]!.Single(t => (string?)t["name"] == "add");
        var schema = tool["inputSchema"]!;
        Assert.Equal("integer", (string?)schema["properties"]!["a"]!["type"]);
        Assert.Equal("First", (string?)schema["properties"]!["a"]!["description"]);
        Assert.Equal(["a"], schema["required"]!.Select(r => (string?)r));
    }

    [Fact]
    public void ToolsCall_AnswersAsText_WithDefaultsFilledInAndFractionsCut()
    {
        Assert.Equal("""{"sum":5.3333}""", Text(Call("add", new { a = 3 })));
        Assert.Equal("""{"sum":7}""", Text(Call("add", new { a = 3, b = 4 })));
    }

    [Fact]
    public void ToolsCall_PictureComesAsAnImage()
    {
        var content = Call("picture", new { })["content"]![0]!;
        Assert.Equal("image", (string?)content["type"]);
        Assert.Equal("AQI=", (string?)content["data"]);
    }

    [Theory]
    [InlineData("add", """{"b":1}""", "needs a")]
    [InlineData("add", """{"a":"x"}""", "a must be integer")]
    [InlineData("add", """{"a":1,"c":2}""", "no argument named c")]
    [InlineData("gone", "{}", "There is no tool named gone")]
    [InlineData("fail", "{}", "plain words")]
    public void ToolsCall_Problem_ComesBackAsAnErrorTheCallerCanRead(string tool, string arguments, string expected)
    {
        var result = Call(tool, JObject.Parse(arguments));
        Assert.True((bool?)result["isError"]);
        Assert.Contains(expected, Text(result));
    }

    [Fact]
    public void UnknownMethod_AndBrokenJson_AreProtocolErrors()
    {
        Assert.Equal(-32601, (int?)Send("nope", new { })["error"]!["code"]);
        Assert.Equal(-32700, (int?)JObject.Parse(Endpoint.Handle("{")!)["error"]!["code"]);
    }

    private static JToken Call(string tool, object arguments)
    {
        return Send("tools/call", new { name = tool, arguments })["result"]!;
    }

    private static string Text(JToken result)
    {
        return (string)result["content"]![0]!["text"]!;
    }

    private static JObject Send(string method, object parameters)
    {
        var message = new JObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = method,
            ["params"] = JObject.FromObject(parameters),
        };
        return JObject.Parse(Endpoint.Handle(message.ToString())!);
    }

    private static class Tools
    {
        [LiveTool("add", "Adds")]
        public static Answer Add([Arg("First")] int a, double b = 2.33333)
        {
            return new Answer(new { sum = a + b });
        }

        [LiveTool("picture", "A picture")]
        public static Answer Picture()
        {
            return new Answer(null, [1, 2]);
        }

        [LiveTool("fail", "Fails")]
        public static Answer Fail()
        {
            throw new ToolException("plain words");
        }
    }
}
