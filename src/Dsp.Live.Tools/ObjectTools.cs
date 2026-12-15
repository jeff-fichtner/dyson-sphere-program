using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Dsp.Live.Protocol;
using Newtonsoft.Json.Linq;

namespace Dsp.Live.Tools
{
    /// <summary>Reaches anything in the running game by name, for what no other tool covers.</summary>
    public static class ObjectTools
    {
        private static readonly Dictionary<string, Type?> Types = new Dictionary<string, Type?>();
        private static readonly ObjectPath Paths = new ObjectPath(FindType);

        [LiveTool("get_value", "Reads anything in the running game by its path, public or private. A path starts at a type: GameMain.mainPlayer.mecha.coreEnergy, GameMain.galaxy.PlanetById(102).factory.entityPool[5], LDB.items.Select(1001).name. Arguments in it are numbers, \"text\", true, false, null, Enum.Value or another path.")]
        public static object GetValue(
            [Arg("The path")] string path,
            [Arg("How many levels of fields to show")] int depth = 1,
            [Arg("At most this many entries of each list")] int limit = 50)
        {
            return new { path, value = ObjectView.Of(Paths.Get(path), depth, limit) };
        }

        [LiveTool("set_value", "Sets anything in the running game by its path, and reads it back. Structs inside lists are written back where they sit. Enums take a name, vectors [x, y, z], and {\"path\": \"...\"} stands for the game object there.")]
        public static object SetValue(
            [Arg("The path, as for get_value")] string path,
            [Arg("The new value")] JToken value)
        {
            var before = ObjectView.Of(Paths.Get(path), 1, 20);
            var after = ObjectView.Of(Paths.Set(path, value), 1, 20);
            return new { path, before, after };
        }

        [LiveTool("call_function", "Calls any method in the running game: GameMain.history.UnlockTech with [1001]. Gives what it returned and its out values.")]
        public static object CallFunction(
            [Arg("The method's path, without its arguments")] string path,
            [Arg("The arguments, in order; {\"path\": \"...\"} passes the game object there")] JArray? arguments = null,
            [Arg("How many levels of the answer's fields to show")] int depth = 1)
        {
            return new { path, returned = ObjectView.Of(Paths.Call(path, arguments ?? new JArray()), depth, 50) };
        }

        [LiveTool("find_members", "Finds the game's types by name, or the members of one type: its fields with their types, and its methods with their arguments.")]
        public static object FindMembers(
            [Arg("A type's name, or part of one")] string type,
            [Arg("Only members whose name contains this")] string? member = null)
        {
            var found = FindType(type);
            if (found == null)
            {
                var names = typeof(GameMain).Assembly
                    .GetTypes()
                    .Where(t => t.Name.IndexOf(type, StringComparison.OrdinalIgnoreCase) >= 0 && t.Name[0] != '<')
                    .Select(t => t.FullName)
                    .OrderBy(n => n.Length)
                    .Take(60);
                return new { types = names };
            }
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            var members = found
                .GetMembers(all)
                .Where(m => m.DeclaringType != typeof(object) && m.DeclaringType?.Namespace != "UnityEngine")
                .Where(m => m.Name[0] != '<' && m.Name[0] != '.' && !(m is MethodInfo method && method.IsSpecialName))
                .Where(m => member == null || m.Name.IndexOf(member, StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(Describe)
                .Where(d => d != null)
                .ToList();
            return new { type = found.FullName, inherits = found.BaseType?.Name, values = found.IsEnum ? Enum.GetNames(found) : null, members };
        }

        private static string? Describe(MemberInfo member)
        {
            switch (member)
            {
                case FieldInfo field:
                    return $"{(field.IsStatic ? "static " : "")}{Name(field.FieldType)} {field.Name}";
                case PropertyInfo property:
                    return $"{Name(property.PropertyType)} {property.Name} {{{(property.CanRead ? "get;" : "")}{(property.CanWrite ? "set;" : "")}}}";
                case MethodInfo method:
                    return $"{(method.IsStatic ? "static " : "")}{Name(method.ReturnType)} {method.Name}({string.Join(", ", method.GetParameters().Select(p => $"{Name(p.ParameterType)} {p.Name}"))})";
                default:
                    return null;
            }
        }

        private static string Name(Type type)
        {
            return type.IsGenericType
                ? $"{type.Name.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>"
                : type.Name;
        }

        /// <summary>The game's own types first, then the engine's and everything else loaded.</summary>
        private static Type? FindType(string name)
        {
            if (Types.TryGetValue(name, out var known))
            {
                return known;
            }
            var type = typeof(GameMain).Assembly.GetType(name)
                ?? AppDomain.CurrentDomain
                    .GetAssemblies()
                    .Where(a => !a.IsDynamic)
                    .Select(a => a.GetType(name) ?? a.GetType($"UnityEngine.{name}"))
                    .FirstOrDefault(t => t != null);
            Types[name] = type;
            return type;
        }
    }
}
