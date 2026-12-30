// Finds the layout of each Plato type a program uses.
using System.Collections.Concurrent;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.FlatIr.Lowering;

/// <summary>The layouts of a compilation's types, each made once. Several threads may ask.</summary>
public sealed class PlatoLayouts
{
    private readonly ConcurrentDictionary<string, PlatoLayout> _known = new(StringComparer.Ordinal);
    private readonly TypeDef _array;

    public PlatoLayout Number { get; }
    public PlatoLayout Integer { get; }
    public PlatoLayout Boolean { get; }

    /// <exception cref="ArgumentException">The program does not declare the primitive types.</exception>
    public PlatoLayouts(Compilation compilation)
    {
        TypeDef Primitive(string name) => compilation.AllTypeAndLibraryDefinitions.FirstOrDefault(t => t.Name == name && t.Kind == TypeKind.ConcreteType)
            ?? throw new ArgumentException($"The program does not declare the type {name}.");
        PlatoLayout Scalar(string name) => this[Primitive(name).ToTypeExpression()];
        _array = Primitive("Array");
        (Number, Integer, Boolean) = (Scalar("Number"), Scalar("Integer"), Scalar("Boolean"));
    }

    public PlatoLayout ArrayOf(PlatoLayout element) => this[new TypeExpression(_array, element.Type)];

    public PlatoLayout this[TypeExpression type]
        => _known.TryGetValue(type.ToString(), out var layout) ? layout : _known.GetOrAdd(type.ToString(), Make(type, new()));

    public static bool IsFunction(TypeExpression? type)
        => type?.Def?.Name is { } name && name.StartsWith("Function", StringComparison.Ordinal) && type.Def.IsPrimitiveDeclaration;

    /// <summary>The layout, or null when the type is open, absent, or has no flat form.</summary>
    public PlatoLayout? TryGet(TypeExpression? type)
    {
        if (type?.Def == null || !TypeSubstitution.IsGround(type) || IsFunction(type) || type.Def.Kind != TypeKind.ConcreteType)
            return null;
        try
        {
            return this[type];
        }
        catch (UnsupportedConstructException)
        {
            return null;
        }
    }

    private PlatoLayout Make(TypeExpression type, HashSet<string> open)
    {
        var def = type.Def;
        switch (def.Name)
        {
            case "Number": return new ScalarLayout(type, FlatType.F64);
            case "Integer": return new ScalarLayout(type, FlatType.I32);
            case "Boolean": return new ScalarLayout(type, FlatType.I1);
            case "Array" when type.TypeArgs.Count == 1: return new ArrayLayout(type, () => this[type.TypeArgs[0]]);
        }
        if (def.IsSum)
            throw new UnsupportedConstructException($"the sum type {type}");
        if (def.IsUnique || def.IsPrimitiveDeclaration || def.Kind != TypeKind.ConcreteType || !TypeSubstitution.IsGround(type))
            throw new UnsupportedConstructException($"the type {type}");
        if (!open.Add(type.ToString()))
            throw new UnsupportedConstructException($"the type {type}, which contains itself");
        var arguments = new TypeSubstitution(def.TypeParameters.Select((p, i) => (p.Name, i))
            .ToDictionary(p => p.Name, p => type.TypeArgs[p.i]));
        var layout = new RecordLayout(type, new(def.Fields.Select(f => (f.Name, Make(arguments.Apply(f.Type), open))).ToList()));
        open.Remove(type.ToString());
        return layout;
    }
}
