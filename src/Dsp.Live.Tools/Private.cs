using System;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Dsp.Live.Tools
{
    /// <summary>Reaches what the game's classes keep to themselves, by name; a name the running game doesn't have stops with that name.</summary>
    internal static class Private
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public static T Get<T>(object of, Type type, string field)
        {
            return (T)Field(type, field).GetValue(of);
        }

        public static void Set(object of, Type type, string field, object? value)
        {
            Field(type, field).SetValue(of, value);
        }

        /// <summary>Calls a method; arguments passed by reference come back in the array.</summary>
        public static object? Call(object? of, Type type, string method, params object?[] arguments)
        {
            var found = type.GetMethod(method, Any) ?? throw new MissingMethodException(type.FullName, method);
            try
            {
                return found.Invoke(of, arguments);
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                throw;
            }
        }

        private static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, Any) ?? throw new MissingFieldException(type.FullName, name);
        }
    }
}
