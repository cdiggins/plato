// Supplies the bodies to lower: checked, made concrete, and rewritten by the shared optimizer passes.
using System.Collections.Concurrent;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Optimizer;

namespace Ara3D.Geometry.FlatIr.Lowering;

/// <summary>A function with concrete types. <see cref="Name"/> tells it from every other of the program, and is the same
/// in every run.</summary>
public sealed record ConcreteFunction(string Name, FunctionDef Definition, IReadOnlyList<TypeExpression> ParameterTypes, TypeExpression ReturnType);

/// <summary>The optimized bodies of a compilation. The passes and their order are given by the caller, so that this
/// path and a writer can run the same ones. Several threads may ask.</summary>
public sealed class OptimizedBodies
{
    private readonly Compilation _compilation;
    private readonly TirEmitSource _source;
    private readonly IReadOnlyList<ITirPass> _passes;
    private readonly PassContext _context;
    private readonly ConcurrentDictionary<string, Lazy<TirFunction>> _bodies = new(StringComparer.Ordinal);

    public OptimizedBodies(Compilation compilation, IReadOnlyList<string> passes, SwitchSet switches)
    {
        _compilation = compilation;
        _source = new(compilation, new(switches.On("bind-scrutinee"), switches.On("sink-bindings")));
        _passes = PassRegistry.Shared.Resolve(passes);
        _context = new(compilation, switches, new InlineHost(compilation, _source, new(compilation.FunctionDefinitions.ToList())));
    }

    /// <summary>The function that a call with arguments of these types runs. Where the declaration has a type variable or
    /// an interface, the argument decides.</summary>
    /// <param name="result">The type of the call, for a variable that only the result has. May be null.</param>
    public ConcreteFunction Concrete(FunctionDef f, IReadOnlyList<TypeExpression> arguments, TypeExpression? result)
    {
        var tir = Checked(f);
        var declared = tir.ZonkedParameterTypes ?? f.Parameters.Select(p => p.Type).ToList();
        var parameters = declared.Select((d, i) => IsConcrete(d) ? d : arguments[i]).ToList();
        var returned = Substitution(tir, declared, parameters, result).Apply(tir.ZonkedReturnType ?? tir.ReturnType);
        if (!TypeSubstitution.IsGround(returned))
            throw new UnsupportedConstructException($"a call of {f.Name}, whose result type {returned} is open");
        var name = $"{f.OwnerType?.Name}.{f.Name}({string.Join(",", parameters)})";
        if (!declared.All(IsConcrete))
            name += $" from ({string.Join(",", f.Parameters.Select(p => p.Type))})";
        return new($"{name}: {returned}", f, parameters, returned);
    }

    public TirFunction Body(ConcreteFunction f)
        => _bodies.GetOrAdd(f.Name, _ => new(() => Optimized(f))).Value;

    private TirFunction Checked(FunctionDef f)
        => _source.TryGetStaticTir(f) ?? throw new UnsupportedConstructException($"{f.Name}, which has no body");

    private static bool IsConcrete(TypeExpression t)
        => TypeSubstitution.IsGround(t) && t.Def.Kind == TypeKind.ConcreteType;

    private static TypeSubstitution Substitution(TirFunction tir, IReadOnlyList<TypeExpression> declared, IReadOnlyList<TypeExpression> parameters, TypeExpression? result)
    {
        var substitution = TypeSubstitution.FromSignature(declared, tir.ZonkedReturnType, parameters, result);
        return parameters.Count == 0 ? substitution : substitution.WithSelf(parameters[0]);
    }

    private TirFunction Optimized(ConcreteFunction f)
    {
        var tir = Checked(f.Definition);
        var declared = tir.ZonkedParameterTypes ?? f.Definition.Parameters.Select(p => p.Type).ToList();
        // A monomorphizer keeps state while it works, so each body has its own.
        if (!declared.All(IsConcrete))
            tir = new Monomorphizer(_compilation).Specialize(tir, Substitution(tir, declared, f.ParameterTypes, f.ReturnType));
        using (PassCounters.Scope())
            return PassRegistry.Run(tir, _passes, _context.ForBody(null));
    }

    // Withholds a body when the arguments of a call may decide for another function. Such calls are left to the lowering, which checks them.
    private sealed record InlineHost(Compilation Compilation, TirEmitSource Source, NamedFunctions Functions) : ITirInlineHost
    {
        public bool InlineCalls => true;
        public bool InlineScalarBodies => false;
        public InlineReport? InlineReport => null;
        public TirFunction TryGetGroundTirByTypeName(FunctionDef original, string typeName) => Functions.CanHaveCloser(original) ? null! : Source.TryGetGroundTir(original, typeName);
        public TirFunction TryGetStaticTir(FunctionDef original) => Functions.CanHaveCloser(original) ? null! : Source.TryGetStaticTir(original);
        public bool IsConcreteTypeName(string name) => name is "Number" or "Integer" or "Boolean" or "Character" or "String";
        public bool IsScalarPrimitiveName(string name) => IsConcreteTypeName(name);
        public ISet<string>? TryGetKnownMemberNames(string typeName) => null;
    }
}
