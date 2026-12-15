using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;

namespace Dsp.Live.Protocol
{
    /// <summary>
    /// Reads, sets and calls anything in the running program by name, public or private:
    /// <c>GameMain.mainPlayer.package.grids[0].count</c>, <c>LDB.items.Select(1001).name</c>. A path
    /// starts at a type (its static members) and goes on with members, [indexes] and (calls).
    /// Arguments in a path are numbers, "text", true, false, null, or another path.
    /// </summary>
    public sealed class ObjectPath
    {
        private readonly Func<string, Type?> _findType;
        private readonly ValueConverter _converter;

        public ObjectPath(Func<string, Type?> findType)
        {
            _findType = findType;
            _converter = new ValueConverter(Get);
        }

        public object? Get(string path)
        {
            return Resolve(path).Get();
        }

        /// <summary>Sets the value at a path and returns what is there afterwards.</summary>
        public object? Set(string path, JToken value)
        {
            var place = Resolve(path);
            place.Set(_converter.FromJson(value, place.Type));
            return Resolve(path).Get();
        }

        /// <summary>Calls the method a path ends with. An argument given as {"path": "..."} passes the game object there.</summary>
        public object? Call(string path, JArray arguments)
        {
            var text = path.Trim();
            if (text.EndsWith("()", StringComparison.Ordinal))
            {
                text = text.Substring(0, text.Length - 2);
            }
            var dot = text.LastIndexOf('.');
            if (dot <= 0)
            {
                throw new ToolException($"{path}: it names no method (Type.Method or object.Method)");
            }
            var target = Resolve(text.Substring(0, dot));
            return Invoke(target, text.Substring(dot + 1), arguments.Select(a => (object?)a).ToArray());
        }

        private Place Resolve(string path)
        {
            return new PathReader(path, _findType, _converter, Invoke).ReadAll();
        }

        private object? Invoke(Place target, string name, object?[] arguments)
        {
            var methods = Members.Methods(target.Type, name);
            if (methods.Count == 0)
            {
                throw new ToolException($"{target.Type.Name} has no method {name}. {Members.Suggest(target.Type, name)}");
            }
            string? problem = null;
            foreach (var method in methods.OrderBy(m => m.GetParameters().Length))
            {
                try
                {
                    var values = Fill(method.GetParameters(), arguments);
                    if (values != null)
                    {
                        return Run(target, method, values);
                    }
                }
                catch (ConversionException e)
                {
                    problem = e.Message;
                }
            }
            var shapes = methods.Select(m => $"{name}({string.Join(", ", m.GetParameters().Select(p => $"{p.ParameterType.Name} {p.Name}"))})");
            var why = problem == null ? "" : $" ({problem})";
            throw new ToolException($"{target.Type.Name}.{name} doesn't take these {arguments.Length} arguments{why}. It has: {string.Join("; ", shapes)}");
        }

        /// <summary>The values for a method's parameters, or null when the number of arguments doesn't fit.</summary>
        private object?[]? Fill(ParameterInfo[] parameters, object?[] arguments)
        {
            if (arguments.Length > parameters.Length || parameters.Skip(arguments.Length).Any(p => !p.HasDefaultValue && !p.IsOut))
            {
                return null;
            }
            var values = new object?[parameters.Length];
            for (var i = 0; i < parameters.Length; i++)
            {
                var type = parameters[i].ParameterType;
                var wanted = type.IsByRef ? type.GetElementType()! : type;
                if (i < arguments.Length)
                {
                    values[i] = _converter.From(arguments[i], wanted);
                }
                else if (parameters[i].HasDefaultValue)
                {
                    values[i] = parameters[i].DefaultValue;
                }
                else
                {
                    values[i] = wanted.IsValueType ? Activator.CreateInstance(wanted) : null;
                }
            }
            return values;
        }

        private static object? Run(Place target, MethodInfo method, object?[] values)
        {
            var instance = method.IsStatic ? null : target.Get();
            if (!method.IsStatic && instance == null)
            {
                throw new ToolException($"There is nothing to call {method.Name} on (null {target.Type.Name})");
            }
            object? result;
            try
            {
                result = method.Invoke(instance, values);
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                throw new ToolException($"{target.Type.Name}.{method.Name} failed: {e.InnerException}");
            }
            if (instance != null && instance.GetType().IsValueType && target.CanSet)
            {
                target.Set(instance);
            }
            var outputs = new Dictionary<string, object?>();
            var parameters = method.GetParameters();
            for (var i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].ParameterType.IsByRef)
                {
                    outputs[parameters[i].Name!] = values[i];
                }
            }
            if (outputs.Count == 0)
            {
                return result;
            }
            outputs["returned"] = result;
            return outputs;
        }
    }
}
