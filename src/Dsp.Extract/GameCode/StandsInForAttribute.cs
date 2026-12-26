namespace Dsp.Extract;

/// <summary>
/// Marks a static method as the one that answers for a method of the game or of Unity when the game's code
/// runs outside the game. It takes what that method takes; for a method of an object, the object comes first.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class StandsInForAttribute(string type, string method) : Attribute
{
    public string Type { get; } = type;

    public string Method { get; } = method;
}

/// <summary>
/// Names methods of the game that only show or sound something, and so do nothing when the game's code runs
/// outside the game. A name that starts with a star is every name that ends with the rest of it.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class DoesNothingAttribute(string type, string method) : Attribute
{
    public string Type { get; } = type;

    public string Method { get; } = method;
}
