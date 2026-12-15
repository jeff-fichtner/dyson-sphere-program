using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Dsp.Live.Protocol
{
    /// <summary>A value that can't become the type asked for.</summary>
    public sealed class ConversionException : ToolException
    {
        public ConversionException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// Turns JSON and loose values into the type a member or parameter takes. Enums go by name or
    /// number, structs and classes by their fields, vectors and colours as [x, y, z], and
    /// {"path": "..."} stands for the object at that path.
    /// </summary>
    internal sealed class ValueConverter
    {
        private readonly Func<string, object?> _get;

        public ValueConverter(Func<string, object?> get)
        {
            _get = get;
        }

        public object? From(object? value, Type type)
        {
            if (value is JToken token && !type.IsInstanceOfType(value))
            {
                return FromJson(token, type);
            }
            if (value is JToken loose && type == typeof(object))
            {
                return FromJson(loose, type);
            }
            var actual = Nullable.GetUnderlyingType(type) ?? type;
            if (value == null)
            {
                return actual.IsValueType && actual == type ? throw new ConversionException($"null can't be a {type.Name}") : (object?)null;
            }
            if (type.IsInstanceOfType(value))
            {
                return value;
            }
            if (actual.IsEnum)
            {
                return ToEnum(value, actual);
            }
            // Text stays text: reading "12" as a number would pick the wrong overload.
            if (value is IConvertible && (value is string) == (actual == typeof(string)))
            {
                try
                {
                    return Convert.ChangeType(value, actual, CultureInfo.InvariantCulture);
                }
                catch (Exception e) when (e is InvalidCastException || e is FormatException || e is OverflowException)
                {
                    throw new ConversionException($"{value} can't be a {type.Name}: {e.Message}");
                }
            }
            throw new ConversionException($"{value} (a {value.GetType().Name}) can't be a {type.Name}");
        }

        public object? FromJson(JToken value, Type type)
        {
            var actual = Nullable.GetUnderlyingType(type) ?? type;
            if (value is JValue plain)
            {
                return From(plain.Value, type);
            }
            if (value is JObject reference && reference.Count == 1 && reference["path"]?.Type == JTokenType.String)
            {
                return From(_get((string)reference["path"]!), type);
            }
            if (value is JArray items)
            {
                return FromItems(items, actual);
            }
            if (value is JObject fields && actual != typeof(object) && !actual.IsPrimitive && actual != typeof(string))
            {
                return FromFields(fields, actual);
            }
            throw new ConversionException($"{value.ToString(Formatting.None)} can't be a {type.Name}");
        }

        public static object ToEnum(object value, Type type)
        {
            if (!(value is string name))
            {
                return Enum.ToObject(type, value);
            }
            try
            {
                return Enum.Parse(type, name, true);
            }
            catch (ArgumentException)
            {
                throw new ConversionException($"{type.Name} has no value {name}; it has: {string.Join(", ", Enum.GetNames(type))}");
            }
        }

        private object FromFields(JObject fields, Type type)
        {
            var place = new ValuePlace(Activator.CreateInstance(type, true), type);
            foreach (var field in fields.Properties())
            {
                var member = Members.Find(type, field.Name, false) ?? throw new ConversionException($"{type.Name} has no member {field.Name}. {Members.Suggest(type, field.Name)}");
                new MemberPlace(place, member).Set(FromJson(field.Value, Members.TypeOf(member)));
            }
            return place.Get()!;
        }

        private object FromItems(JArray items, Type type)
        {
            if (type.IsArray)
            {
                var element = type.GetElementType()!;
                var array = Array.CreateInstance(element, items.Count);
                for (var i = 0; i < items.Count; i++)
                {
                    array.SetValue(FromJson(items[i], element), i);
                }
                return array;
            }
            if (typeof(IList).IsAssignableFrom(type) && type.IsGenericType)
            {
                var list = (IList)Activator.CreateInstance(type)!;
                foreach (var item in items)
                {
                    list.Add(FromJson(item, type.GetGenericArguments()[0]));
                }
                return list;
            }
            var constructor = type
                .GetConstructors()
                .FirstOrDefault(c => c.GetParameters().Length == items.Count && c.GetParameters().All(p => p.ParameterType.IsPrimitive));
            if (constructor == null || items.Count == 0)
            {
                throw new ConversionException($"A list of {items.Count} can't be a {type.Name}");
            }
            var arguments = constructor
                .GetParameters()
                .Select((p, i) => FromJson(items[i], p.ParameterType))
                .ToArray();
            return constructor.Invoke(arguments);
        }
    }
}
