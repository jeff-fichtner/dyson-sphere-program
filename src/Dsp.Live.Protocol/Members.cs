using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Dsp.Live.Protocol
{
    /// <summary>A type's members by name, public or private, its own or inherited.</summary>
    internal static class Members
    {
        private const BindingFlags Everything = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        public static MemberInfo? Find(Type type, string name, bool onlyStatic)
        {
            return Lineage(type)
                .SelectMany(t => t.GetMember(name, MemberTypes.Field | MemberTypes.Property, Everything))
                .FirstOrDefault(m => !onlyStatic || IsStatic(m));
        }

        public static List<MethodInfo> Methods(Type type, string name)
        {
            return Lineage(type)
                .SelectMany(t => t.GetMethods(Everything))
                .Where(m => m.Name == name && !m.IsGenericMethodDefinition)
                .ToList();
        }

        public static bool IsStatic(MemberInfo member)
        {
            return member is FieldInfo field
                ? field.IsStatic
                : ((PropertyInfo)member).GetAccessors(true).Any(a => a.IsStatic);
        }

        public static Type TypeOf(MemberInfo member)
        {
            return member is FieldInfo field ? field.FieldType : ((PropertyInfo)member).PropertyType;
        }

        /// <summary>The member names closest to one that isn't there, or the first of them all.</summary>
        public static string Suggest(Type type, string name)
        {
            var names = Lineage(type)
                .Where(t => t != typeof(object))
                .SelectMany(t => t.GetMembers(Everything))
                .Where(m => !(m is MethodInfo method && method.IsSpecialName) && m.Name[0] != '<' && m.Name[0] != '.')
                .Select(m => m.Name)
                .Distinct()
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var close = names
                .Where(n => Contains(n, name) || Contains(name, n))
                .ToList();
            return close.Count > 0
                ? $"Close names: {string.Join(", ", close.Take(40))}"
                : $"It has: {string.Join(", ", names.Take(40))}";
        }

        private static bool Contains(string text, string part)
        {
            return text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static IEnumerable<Type> Lineage(Type type)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                yield return t;
            }
        }
    }
}
