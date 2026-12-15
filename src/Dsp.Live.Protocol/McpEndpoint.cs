using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dsp.Live.Protocol
{
    /// <summary>
    /// Answers MCP messages (JSON-RPC over HTTP POST, one message each way). The tools themselves run
    /// wherever <c>call</c> runs them.
    /// </summary>
    public sealed class McpEndpoint
    {
        private static readonly string[] Versions = { "2025-06-18", "2025-03-26", "2024-11-05" };

        private readonly string _name;
        private readonly string _version;
        private readonly string _instructions;
        private readonly Func<JArray> _list;
        private readonly Func<string, JObject, Answer> _call;

        public McpEndpoint(string name, string version, string instructions, Func<JArray> list, Func<string, JObject, Answer> call)
        {
            _name = name;
            _version = version;
            _instructions = instructions;
            _list = list;
            _call = call;
        }

        /// <summary>The reply to one message, or null when it needs none (a notification).</summary>
        public string? Handle(string body)
        {
            JObject message;
            try
            {
                message = JObject.Parse(body);
            }
            catch (JsonException e)
            {
                return Error(null, -32700, $"Not a JSON object: {e.Message}");
            }
            var id = message["id"];
            if (id == null)
            {
                return null;
            }
            var method = (string?)message["method"];
            var parameters = message["params"] as JObject ?? new JObject();
            switch (method)
            {
                case "initialize":
                    return Result(id, Initialize(parameters));
                case "ping":
                    return Result(id, new JObject());
                case "tools/list":
                    return Result(id, new JObject { ["tools"] = _list() });
                case "tools/call":
                    return Result(id, CallTool(parameters));
                default:
                    return Error(id, -32601, $"Unknown method {method}");
            }
        }

        private JObject Initialize(JObject parameters)
        {
            var asked = (string?)parameters["protocolVersion"];
            return new JObject
            {
                ["protocolVersion"] = Array.IndexOf(Versions, asked) >= 0 ? asked : Versions[0],
                ["capabilities"] = new JObject { ["tools"] = new JObject { ["listChanged"] = false } },
                ["serverInfo"] = new JObject { ["name"] = _name, ["version"] = _version },
                ["instructions"] = _instructions,
            };
        }

        private JObject CallTool(JObject parameters)
        {
            try
            {
                var name = (string?)parameters["name"] ?? throw new ToolException("The call names no tool");
                var answer = _call(name, parameters["arguments"] as JObject ?? new JObject());
                var content = new JArray();
                if (answer.Data != null)
                {
                    content.Add(Text(Write(answer.Data)));
                }
                if (answer.Picture != null)
                {
                    content.Add(new JObject
                    {
                        ["type"] = "image",
                        ["data"] = Convert.ToBase64String(answer.Picture),
                        ["mimeType"] = answer.PictureType,
                    });
                }
                return new JObject { ["content"] = content };
            }
            catch (ToolException e)
            {
                return Failed(e.Message);
            }
            catch (Exception e)
            {
                return Failed(e.ToString());
            }
        }

        /// <summary>Data as the text a tool answers with. It reads the data, so it runs where reading it is safe.</summary>
        public static string Write(object data)
        {
            if (data is string text)
            {
                return text;
            }
            var settings = new JsonSerializerSettings
            {
                NullValueHandling = NullValueHandling.Ignore,
                Converters = new List<JsonConverter> { new ShortNumbers(), new Newtonsoft.Json.Converters.StringEnumConverter() },
            };
            return JsonConvert.SerializeObject(data, Formatting.None, settings);
        }

        private static JObject Failed(string message)
        {
            return new JObject { ["content"] = new JArray(Text(message)), ["isError"] = true };
        }

        private static JObject Text(string text)
        {
            return new JObject { ["type"] = "text", ["text"] = text };
        }

        private static string Result(JToken id, JObject result)
        {
            return new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result }.ToString(Formatting.None);
        }

        private static string Error(JToken? id, int code, string message)
        {
            return new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id ?? JValue.CreateNull(),
                ["error"] = new JObject { ["code"] = code, ["message"] = message },
            }.ToString(Formatting.None);
        }

        /// <summary>Writes fractions with four decimals at most, and the values JSON has no number for as text.</summary>
        private sealed class ShortNumbers : JsonConverter
        {
            public override bool CanRead => false;

            public override bool CanConvert(Type objectType)
            {
                return objectType == typeof(float) || objectType == typeof(double);
            }

            public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
            {
                var number = Convert.ToDouble(value);
                if (double.IsNaN(number) || double.IsInfinity(number))
                {
                    writer.WriteValue(number.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    return;
                }
                var rounded = Math.Round(number, 4);
                if (rounded == Math.Floor(rounded) && Math.Abs(rounded) < 1e15)
                {
                    writer.WriteValue((long)rounded);
                    return;
                }
                writer.WriteValue(rounded);
            }

            public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
            {
                throw new NotSupportedException();
            }
        }
    }
}
