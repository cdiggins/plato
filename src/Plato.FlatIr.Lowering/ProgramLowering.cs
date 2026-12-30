// Lowers a Plato program to a flat module: the functions that its entries need, and an entry for each root.
using System.Runtime.ExceptionServices;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.FlatIr.Lowering;

/// <summary>A function a host can call. It takes a pointer to a C struct of the arguments and one to memory for the
/// result, whatever the function is.</summary>
public sealed record FlatEntry(string Name, StructLayout Arguments, PlatoLayout Result);

/// <summary>A function to make an entry for, and the name of the entry.</summary>
public sealed record FlatRoot(string EntryName, FunctionDef Function);

public sealed record FlatProgram(FlatModule Module, IReadOnlyList<FlatEntry> Entries);

public sealed class ProgramLowering
{
    private readonly Compilation _compilation;
    private readonly OptimizedBodies _bodies;
    private readonly PlatoLayouts _layouts;
    private readonly NamedFunctions _named;

    public ProgramLowering(Compilation compilation, OptimizedBodies bodies)
    {
        _compilation = compilation;
        _bodies = bodies;
        _layouts = new(compilation);
        _named = new(_compilation.FunctionDefinitions.ToList());
    }

    private IEnumerable<FunctionDef> Functions
        => _compilation.AllTypeAndLibraryDefinitions.SelectMany(t => t.Methods).Select(m => m.Function).Where(f => f?.Body != null);

    /// <summary>The one function of that name.</summary>
    /// <exception cref="ArgumentException">There is none, or there are several.</exception>
    public FlatRoot Root(string name)
        => Functions.Where(f => f.Name == name).ToList() is [var found] ? new(name, found)
            : throw new ArgumentException($"An entry needs a name that exactly one function has, and {name} is not one.");

    /// <summary>The functions with a body that a host could call: no parameter is a function or open.</summary>
    public IReadOnlyList<FunctionDef> Callable
        => Functions.Where(f => f.OwnerType.Kind == TypeKind.Library && f.ParametersAndReturnType.All(t => _layouts.TryGet(t) != null)).ToList();

    /// <summary>Lowers the roots and everything they call.</summary>
    /// <exception cref="UnsupportedConstructException">A function that is needed has no flat form.</exception>
    public FlatProgram Lower(IReadOnlyList<FlatRoot> roots)
    {
        var entries = roots.Select(r => _bodies.Concrete(r.Function, r.Function.Parameters.Select(p => p.Type).ToList(), null)).ToList();
        var functions = new SortedDictionary<string, FlatFunction>(StringComparer.Ordinal);
        var known = entries.Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
        for (var wave = entries.DistinctBy(e => e.Name).ToList(); wave.Count > 0;)
        {
            var lowered = wave.AttemptAll(f => FunctionLowering.Lower(f, _bodies, _layouts, _named));
            foreach (var (function, _) in lowered)
                functions.Add(function.Name, function);
            wave = lowered.SelectMany(l => l.Callees).Where(c => known.Add(c.Name)).ToList();
        }
        var hosted = entries.Select((e, i) => Entry(roots[i].EntryName, e)).ToList();
        return new(new FlatModule(functions.Values.Concat(hosted.Select(h => h.Function)).ToList()).Verified(), hosted.Select(h => h.Entry).ToList());
    }

    private (FlatFunction Function, FlatEntry Entry) Entry(string name, ConcreteFunction f)
    {
        var arguments = new StructLayout(f.ParameterTypes.Select((t, i) => (f.Definition.Parameters[i].Name, _layouts[t])).ToList());
        var result = _layouts[f.ReturnType];
        var b = new FlatFunctionBuilder();
        var from = b.Parameter(FlatType.Pointer, FlatParameterKind.ReadOnlyMemory, arguments.Size);
        var to = b.Parameter(FlatType.Pointer, FlatParameterKind.Output, result.Size);
        var values = new List<FlatValue>();
        if (CallingConvention.IsByReference(result))
            values.Add(to);
        foreach (var field in arguments.Fields)
            if (CallingConvention.IsByReference(field.Layout))
                values.Add(b.Offset(from, field.Offset));
            else
                values.AddRange(b.LeavesOf(b.LoadValue(field.Layout, from, field.Offset)));
        var returned = b.Call(f.Name, CallingConvention.Results(result), values);
        if (!CallingConvention.IsByReference(result))
            b.StoreValue(ValueCode.FromLeaves(result, returned), to);
        b.Return();
        return (b.Build(name, Array.Empty<FlatType>(), isEntry: true), new(name, arguments, result));
    }
}

internal static class ParallelResults
{
    /// <summary>All results in order. If any call failed, throws what the first of them in that order threw, so that the error does not
    /// depend on which thread was faster.</summary>
    public static IReadOnlyList<TOut> AttemptAll<TIn, TOut>(this IReadOnlyList<TIn> items, Func<TIn, TOut> f)
    {
        var results = items.AsParallel().AsOrdered().Select(x =>
        {
            try
            {
                return (Value: f(x), Error: (ExceptionDispatchInfo?)null);
            }
            catch (Exception e)
            {
                return (Value: default(TOut)!, Error: (ExceptionDispatchInfo?)ExceptionDispatchInfo.Capture(e));
            }
        }).ToList();
        results.FirstOrDefault(r => r.Error != null).Error?.Throw();
        return results.Select(r => r.Value).ToList();
    }
}
