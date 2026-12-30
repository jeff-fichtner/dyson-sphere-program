using System.Reflection;
using System.Runtime.Loader;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MethodBody = Mono.Cecil.Cil.MethodBody;
using MethodImplAttributes = Mono.Cecil.MethodImplAttributes;

namespace Dsp.Extract;

/// <summary>
/// The installed game's assemblies, loaded apart from this program's own so that the game's code runs here.
/// Only copies in memory are changed, and nothing of them is kept. Unity's engine is not a .NET library: its
/// methods without a body of their own go to the methods of <c>Dsp.GameCode</c> that stand in for them, and
/// one that nothing stands in for stops with its name.
/// </summary>
internal sealed class GameAssemblies : AssemblyLoadContext
{
    /// <summary>The part of this program that uses the game's types; it is loaded with the game's assemblies.</summary>
    private const string OwnPart = "Dsp.GameCode";

    private static readonly string[] Changed = ["Assembly-CSharp", "UnityEngine.CoreModule", "UnityEngine.PhysicsModule"];

    private readonly string _managed;
    private readonly string _ownPart;
    private readonly HashSet<string> _framework;
    private readonly Dictionary<(string Type, string Method, int Arguments), MethodDefinition> _standIns = [];
    private readonly HashSet<(string Type, string Method)> _silent = [];

    public GameAssemblies(string install, string ownPart)
        : base("The game's code")
    {
        _managed = Path.Combine(install, "DSPGAME_Data", "Managed");
        _ownPart = ownPart;
        _framework = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(Path.GetFileNameWithoutExtension)
            .ToHashSet(StringComparer.OrdinalIgnoreCase)!;
        var module = ModuleDefinition.ReadModule(ownPart, new ReaderParameters { InMemory = true });
        foreach (var method in module.GetTypes().SelectMany(t => t.Methods))
        {
            foreach (var mark in method.CustomAttributes.Where(a => a.AttributeType.Name == nameof(StandsInForAttribute)))
            {
                var key = ((string)mark.ConstructorArguments[0].Value, (string)mark.ConstructorArguments[1].Value, method.Parameters.Count);
                _standIns.Add(key, method);
            }
        }
        foreach (var mark in module.Assembly.CustomAttributes.Where(a => a.AttributeType.Name == nameof(DoesNothingAttribute)))
        {
            _silent.Add(((string)mark.ConstructorArguments[0].Value, (string)mark.ConstructorArguments[1].Value));
        }
    }

    public Assembly LoadOwnPart()
    {
        var loaded = LoadFromAssemblyPath(_ownPart);
        foreach (var name in Changed)
        {
            LoadFromAssemblyName(new AssemblyName(name));
        }
        var unused = _standIns.Keys
            .Select(k => $"{k.Type}.{k.Method} with {k.Arguments} arguments")
            .Concat(_silent.Select(s => $"{s.Type}.{s.Method}"))
            .Except(_used)
            .ToList();
        return unused.Count == 0
            ? loaded
            : throw new InvalidOperationException($"The installed game has no {string.Join(", ", unused.Take(5))}{(unused.Count > 5 ? $" and {unused.Count - 5} more" : "")}: its code has changed, so it can't be run here until these are looked at again");
    }

    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    protected override Assembly? Load(AssemblyName name)
    {
        if (name.Name == OwnPart)
        {
            return LoadFromAssemblyPath(_ownPart);
        }
        if (Changed.Contains(name.Name, StringComparer.Ordinal))
        {
            return LoadChanged(name.Name!);
        }
        var path = Path.Combine(_managed, name.Name + ".dll");
        if (_framework.Contains(name.Name!) || !File.Exists(path))
        {
            return null;
        }
        // Read into memory: a library loaded by its path stays open, which would keep Steam from updating the game.
        using var library = new MemoryStream(File.ReadAllBytes(path));
        return LoadFromStream(library);
    }

    private Assembly LoadChanged(string name)
    {
        using var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(_managed);
        using var module = ModuleDefinition.ReadModule(Path.Combine(_managed, name + ".dll"), new ReaderParameters { AssemblyResolver = resolver, InMemory = true });
        AssemblyNameReference? own = null;
        foreach (var type in module.GetTypes())
        {
            if (SharesReferences(type))
            {
                LayOutInOrder(type);
            }
            var saves = type.Methods.Any(m => m.Parameters.Any(p => p.ParameterType.Name is nameof(BinaryReader) or nameof(BinaryWriter)));
            foreach (var method in type.Methods)
            {
                var arguments = method.Parameters.Count + (method.HasThis ? 1 : 0);
                if (_standIns.TryGetValue((type.FullName, method.Name, arguments), out var standIn))
                {
                    if (own is null)
                    {
                        own = new AssemblyNameReference(OwnPart, new Version(1, 0, 0, 0));
                        module.AssemblyReferences.Add(own);
                    }
                    _used.Add($"{type.FullName}.{method.Name} with {arguments} arguments");
                    CallInstead(module, method, standIn, own);
                }
                else if ((method.HasBody || method.IsInternalCall) && IsSilent(type.FullName, method.Name, saves))
                {
                    ReturnNothing(method);
                }
                else if (method.IsInternalCall)
                {
                    var il = NewBody(method);
                    il.Emit(OpCodes.Ldstr, $"The game asked Unity for {type.FullName}.{method.Name}, which has no answer outside the game");
                    il.Emit(OpCodes.Newobj, module.ImportReference(typeof(NotSupportedException).GetConstructor([typeof(string)])));
                    il.Emit(OpCodes.Throw);
                }
            }
        }
        using var stream = new MemoryStream();
        module.Write(stream);
        stream.Position = 0;
        return LoadFromStream(stream);
    }

    /// <summary>
    /// Whether a struct keeps a reference and a number in the same place, which .NET refuses to load and the
    /// game's runtime allows. Steam's network options do, and the game's code holds them without using them here.
    /// </summary>
    private static bool SharesReferences(TypeDefinition type)
    {
        var fields = type.Fields.Where(f => !f.IsStatic).ToList();
        return type.IsValueType
            && type.IsExplicitLayout
            && fields.Any(f => !f.FieldType.IsValueType && !f.FieldType.IsPointer)
            && fields.GroupBy(f => f.Offset).Any(g => g.Count() > 1);
    }

    private static void LayOutInOrder(TypeDefinition type)
    {
        type.IsSequentialLayout = true;
        foreach (var field in type.Fields)
        {
            field.Offset = -1;
        }
    }

    /// <summary>What a type writes to a save is never part of "every method".</summary>
    private bool IsSilent(string type, string method, bool saves)
    {
        foreach (var (types, methods) in _silent)
        {
            if (!(saves && methods == "*") && Matches(types, type) && Matches(methods, method))
            {
                _used.Add($"{types}.{methods}");
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a name is the one marked, or ends as it does after a star.</summary>
    private static bool Matches(string marked, string name)
    {
        return marked.StartsWith('*') ? name.EndsWith(marked[1..], StringComparison.Ordinal) : name == marked;
    }

    private static ILProcessor NewBody(MethodDefinition method)
    {
        method.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
        method.IsPInvokeImpl = false;
        method.Body = new MethodBody(method);
        return method.Body.GetILProcessor();
    }

    private static void CallInstead(ModuleDefinition module, MethodDefinition method, MethodDefinition standIn, AssemblyNameReference own)
    {
        var holder = new TypeReference(standIn.DeclaringType.Namespace, standIn.DeclaringType.Name, module, own);
        var call = new MethodReference(standIn.Name, method.ReturnType, holder);
        if (method.HasThis)
        {
            TypeReference self = method.DeclaringType;
            call.Parameters.Add(new ParameterDefinition(method.DeclaringType.IsValueType ? new ByReferenceType(self) : self));
        }
        foreach (var parameter in method.Parameters)
        {
            call.Parameters.Add(new ParameterDefinition(parameter.ParameterType));
        }
        var il = NewBody(method);
        for (var i = 0; i < call.Parameters.Count; i++)
        {
            il.Emit(OpCodes.Ldarg, i < (method.HasThis ? 1 : 0) ? method.Body.ThisParameter : method.Parameters[i - (method.HasThis ? 1 : 0)]);
        }
        il.Emit(OpCodes.Call, call);
        il.Emit(OpCodes.Ret);
    }

    private static void ReturnNothing(MethodDefinition method)
    {
        var il = NewBody(method);
        if (method.ReturnType.FullName != "System.Void")
        {
            method.Body.InitLocals = true;
            var nothing = new VariableDefinition(method.ReturnType);
            method.Body.Variables.Add(nothing);
            il.Emit(OpCodes.Ldloc, nothing);
        }
        il.Emit(OpCodes.Ret);
    }
}
