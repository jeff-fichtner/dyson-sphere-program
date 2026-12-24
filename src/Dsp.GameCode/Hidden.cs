using System.Reflection;

namespace Dsp.GameCode;

/// <summary>Reaches what the game's classes keep to themselves, by name; a name the installed game doesn't have stops with that name.</summary>
internal static class Hidden
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static void Set(Type type, object? of, string property, object? value)
    {
        var found = type.GetProperty(property, Any) ?? throw new MissingMemberException(type.FullName, property);
        found.SetValue(of, value);
    }

    public static FieldInfo Field(Type type, string name)
    {
        return type.GetField(name, Any) ?? throw new MissingFieldException(type.FullName, name);
    }
}
