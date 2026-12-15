using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;

namespace Dsp.Live.Protocol
{
    /// <summary>The tools found in an assembly: their names, their argument schemas, and how to call them.</summary>
    public sealed class ToolCatalog
    {
        private readonly SortedDictionary<string, Tool> _tools = new SortedDictionary<string, Tool>(StringComparer.Ordinal);
        private readonly List<MethodInfo> _unload = new List<MethodInfo>();

        public int Count => _tools.Count;

        public IEnumerable<string> Names => _tools.Keys;

        public static ToolCatalog From(params Assembly[] assemblies)
        {
            var types = assemblies.SelectMany(a => a.GetTypes());
            return From(types);
        }

        public static ToolCatalog From(IEnumerable<Type> types)
        {
            var catalog = new ToolCatalog();
            foreach (var method in types.SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static)))
            {
                if (method.GetCustomAttribute<LiveUnloadAttribute>() != null)
                {
                    catalog._unload.Add(method);
                }
                var tool = method.GetCustomAttribute<LiveToolAttribute>();
                if (tool == null)
                {
                    continue;
                }
                if (catalog._tools.ContainsKey(tool.Name))
                {
                    throw new InvalidOperationException($"Two tools are named {tool.Name}");
                }
                catalog._tools[tool.Name] = new Tool(tool, method);
            }
            return catalog;
        }

        /// <summary>The tools as MCP's tools/list shows them.</summary>
        public JArray List()
        {
            return new JArray(_tools.Values.Select(t => t.Describe()));
        }

        /// <summary>Calls a tool; what it returns is the method's own return value.</summary>
        public object? Call(string name, JObject arguments)
        {
            if (!_tools.TryGetValue(name, out var tool))
            {
                throw new ToolException($"There is no tool named {name}. The tools are: {string.Join(", ", _tools.Keys)}");
            }
            return tool.Call(arguments);
        }

        /// <summary>Runs every unload method.</summary>
        public void Unload()
        {
            foreach (var method in _unload)
            {
                method.Invoke(null, null);
            }
        }

        private sealed class Tool
        {
            private readonly LiveToolAttribute _about;
            private readonly MethodInfo _method;
            private readonly ParameterInfo[] _parameters;

            public Tool(LiveToolAttribute about, MethodInfo method)
            {
                _about = about;
                _method = method;
                _parameters = method.GetParameters();
            }

            public JObject Describe()
            {
                var properties = new JObject();
                foreach (var parameter in _parameters)
                {
                    var schema = Schema(parameter.ParameterType);
                    var about = parameter.GetCustomAttribute<ArgAttribute>();
                    if (about != null)
                    {
                        schema["description"] = about.Description;
                    }
                    properties[parameter.Name!] = schema;
                }
                var required = _parameters
                    .Where(p => !p.HasDefaultValue)
                    .Select(p => p.Name);
                return new JObject
                {
                    ["name"] = _about.Name,
                    ["description"] = _about.Description,
                    ["inputSchema"] = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = properties,
                        ["required"] = new JArray(required),
                    },
                };
            }

            public object? Call(JObject arguments)
            {
                var unknown = arguments
                    .Properties()
                    .Where(a => _parameters.All(p => p.Name != a.Name))
                    .Select(a => a.Name)
                    .ToList();
                if (unknown.Count > 0)
                {
                    throw new ToolException($"{_about.Name} has no argument named {string.Join(", ", unknown)}; it takes: {string.Join(", ", _parameters.Select(p => p.Name))}");
                }
                var values = new object?[_parameters.Length];
                for (var i = 0; i < _parameters.Length; i++)
                {
                    var parameter = _parameters[i];
                    if (arguments.TryGetValue(parameter.Name!, out var value) && value.Type != JTokenType.Null)
                    {
                        values[i] = Read(parameter, value);
                    }
                    else if (parameter.HasDefaultValue)
                    {
                        values[i] = parameter.DefaultValue;
                    }
                    else
                    {
                        throw new ToolException($"{_about.Name} needs {parameter.Name}");
                    }
                }
                try
                {
                    return _method.Invoke(null, values);
                }
                catch (TargetInvocationException e) when (e.InnerException != null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                    throw;
                }
            }

            private static object? Read(ParameterInfo parameter, JToken value)
            {
                if (typeof(JToken).IsAssignableFrom(parameter.ParameterType))
                {
                    return value;
                }
                try
                {
                    return value.ToObject(parameter.ParameterType);
                }
                catch (Exception e) when (e is Newtonsoft.Json.JsonException || e is FormatException || e is InvalidCastException || e is ArgumentException || e is OverflowException)
                {
                    throw new ToolException($"{parameter.Name} must be {Schema(parameter.ParameterType)["type"] ?? "a JSON value"}, not {value.ToString(Newtonsoft.Json.Formatting.None)}");
                }
            }

            private static JObject Schema(Type type)
            {
                var actual = Nullable.GetUnderlyingType(type) ?? type;
                if (typeof(JObject).IsAssignableFrom(actual))
                {
                    return new JObject { ["type"] = "object" };
                }
                if (typeof(JToken).IsAssignableFrom(actual))
                {
                    return new JObject();
                }
                if (actual == typeof(string))
                {
                    return new JObject { ["type"] = "string" };
                }
                if (actual == typeof(bool))
                {
                    return new JObject { ["type"] = "boolean" };
                }
                if (actual == typeof(int) || actual == typeof(long))
                {
                    return new JObject { ["type"] = "integer" };
                }
                if (actual == typeof(float) || actual == typeof(double))
                {
                    return new JObject { ["type"] = "number" };
                }
                if (actual.IsArray)
                {
                    return new JObject { ["type"] = "array", ["items"] = Schema(actual.GetElementType()!) };
                }
                throw new InvalidOperationException($"A tool argument can't be a {type.Name}");
            }
        }
    }
}
