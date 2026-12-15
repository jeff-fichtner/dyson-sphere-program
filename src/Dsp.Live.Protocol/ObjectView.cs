using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Dsp.Live.Protocol
{
    /// <summary>Any object as plain data to write as JSON: values as they are, objects by their fields down to a depth.</summary>
    public static class ObjectView
    {
        public static object? Of(object? value, int depth, int maxItems)
        {
            if (value == null)
            {
                return null;
            }
            var type = value.GetType();
            if (type.IsPrimitive || value is string || value is decimal || type.IsEnum)
            {
                return value;
            }
            if (value is Type named)
            {
                return $"type {named.FullName}";
            }
            if (value is DateTime || value is TimeSpan || value is Version || value is Guid)
            {
                return value.ToString();
            }
            if (value is IDictionary map)
            {
                return depth <= 0 ? (object)Named(type, map.Count) : Entries(map, depth, maxItems);
            }
            if (value is ICollection collection)
            {
                return depth <= 0 ? (object)Named(type, collection.Count) : Items(collection, collection.Count, depth, maxItems);
            }
            var fields = Fields(type).ToList();
            var isPlainStruct = type.IsValueType && fields.Count <= 4 && fields.All(f => f.FieldType.IsPrimitive);
            if (depth <= 0 && !isPlainStruct)
            {
                return Named(type, null);
            }
            var view = new Dictionary<string, object?>();
            if (!isPlainStruct)
            {
                view["$type"] = type.Name;
            }
            if (IsEngineObject(type))
            {
                // Its fields are native, so its own text says which one it is.
                view["$text"] = value.ToString();
            }
            foreach (var field in fields)
            {
                view[Clean(field.Name)] = Of(field.GetValue(value), depth - 1, maxItems);
            }
            return view;
        }

        private static Dictionary<string, object?> Entries(IDictionary map, int depth, int maxItems)
        {
            var view = new Dictionary<string, object?>();
            foreach (DictionaryEntry entry in map)
            {
                if (view.Count >= maxItems)
                {
                    view["$more"] = map.Count - maxItems;
                    break;
                }
                view[entry.Key.ToString()!] = Of(entry.Value, depth - 1, maxItems);
            }
            return view;
        }

        private static object Items(IEnumerable items, int count, int depth, int maxItems)
        {
            var shown = items
                .Cast<object?>()
                .Take(maxItems)
                .Select(i => Of(i, depth - 1, maxItems))
                .ToList();
            return count <= maxItems
                ? (object)shown
                : new Dictionary<string, object?> { ["$count"] = count, ["$first"] = shown };
        }

        private static string Named(Type type, int? count)
        {
            return count == null ? $"<{type.Name}>" : $"<{type.Name}, {count} items>";
        }

        private static bool IsEngineObject(Type type)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                if (IsEngineClass(t))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsEngineClass(Type type)
        {
            return type.Namespace == "UnityEngine" && !type.IsValueType;
        }

        private static IEnumerable<FieldInfo> Fields(Type type)
        {
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            {
                // Unity's own base classes hold only native handles.
                if (IsEngineClass(t))
                {
                    yield break;
                }
                foreach (var field in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (!typeof(Delegate).IsAssignableFrom(field.FieldType))
                    {
                        yield return field;
                    }
                }
            }
        }

        /// <summary>A property's hidden field shows under the property's name.</summary>
        private static string Clean(string name)
        {
            return name.StartsWith("<", StringComparison.Ordinal) ? name.Substring(1, name.IndexOf('>') - 1) : name;
        }
    }
}
