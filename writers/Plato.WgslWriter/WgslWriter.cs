// Writes one compilation as a WGSL module and a description of its storage-buffer layouts.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.WgslWriter;

/// <summary>
/// The WGSL backend. Every function whose body and callees WGSL can express becomes a free function
/// named after its parameter types; every other one is listed in <see cref="Skipped"/> with the reason.
/// </summary>
public sealed class WgslWriter
{
    private sealed record Candidate(string Name, string Label, TirFunction Function, IReadOnlyList<TypeExpression> ParameterTypes, TypeExpression ReturnType);
    private sealed record Emitted(Candidate Source, string Text, IReadOnlyCollection<string> Callees);

    private readonly Compilation _compilation;
    private readonly WgslTypes _types;
    private readonly List<string> _skipped = new();

    public Dictionary<string, StringBuilder> Files { get; } = new();
    public IReadOnlyList<string> Skipped => _skipped;
    public int FunctionsEmitted { get; }

    public WgslWriter(Compilation compilation)
    {
        _compilation = compilation;
        _types = new(compilation.ConcreteTypes);
        _skipped.AddRange(_types.Skipped);

        var candidates = Candidates();
        _skipped.AddRange(candidates.Where(c => _types.CaseNames.Contains(c.Name)).Select(c => $"{c.Label}: a case is already named {c.Name}"));
        candidates.RemoveAll(c => _types.CaseNames.Contains(c.Name));
        var names = candidates.Select(c => c.Name).ToHashSet();
        var functions = CalleesFirst(candidates.Select(c => Emit(c, names)).OfType<Emitted>().ToList());
        FunctionsEmitted = functions.Count;

        Files.Add("plato.wgsl", new(Module(functions)));
        Files.Add("plato.layout.json", new(LayoutJson()));
    }

    // --- which functions ---

    private List<Candidate> Candidates()
    {
        // Outside a loop, a match on a call with arguments runs the call once, not once for each case (compiler-660).
        var tirs = new TirEmitSource(_compilation, new ElaborationOptions(BindMatchScrutinees: true));
        var result = new Dictionary<string, Candidate>();

        void Add(string label, TirFunction? tir, FunctionInstance? f = null, string? refusal = null)
        {
            if (tir == null)
            {
                _skipped.Add($"{label}: {refusal ?? "no fully typed body"}");
                return;
            }
            var parameterTypes = tir.ZonkedParameterTypes ?? tir.Parameters.Select((p, i) => Concrete(p.Type, f?.ParameterTypes[i])).ToList();
            var name = WgslNames.Function(tir.Original.Name, parameterTypes);
            var candidate = new Candidate(name, label, tir, parameterTypes, tir.ZonkedReturnType ?? Concrete(tir.ReturnType, f?.ReturnType));
            if (!result.TryAdd(name, candidate) && result[name].Function.Original != tir.Original)
                _skipped.Add($"{label}: {result[name].Label} has the same name and parameter types");
        }

        foreach (var f in _compilation.Libraries.AllConstants())
            Add(f.Name, tirs.TryGetStaticTir(f));
        foreach (var type in _compilation.ConcreteTypes.Where(t => WgslTypes.IsNative(t.TypeDef.Name) || _types.IsEnum(t.TypeDef.ToTypeExpression()) || _types.Structs.Contains(t.TypeDef)))
            foreach (var f in type.InterfaceFunctionGroups
                         .Select(g => FunctionSelection.ChooseBestFunction(g, out _))
                         .Concat(type.UnimplementedFunctions)
                         .Where(f => f?.Implementation?.Body != null))
                Add($"{type.TypeDef.Name}.{f.Name}", tirs.TryGetInstanceTir(f.Implementation, type.TypeDef), f, tirs.Refusal(f.Implementation, type.TypeDef.Name));
        return result.Values.ToList();
    }

    /// <summary>The declared type, or where that is an interface or a type variable, the one it stands for in this instance.</summary>
    private TypeExpression Concrete(TypeExpression declared, TypeInstance? inInstance)
        => inInstance == null || WgslTypes.IsArray(declared) || _types.NameOrNull(declared) != null ? declared : inInstance.Expr;

    private Emitted? Emit(Candidate c, IReadOnlySet<string> names)
    {
        try
        {
            var body = new WgslBodyWriter(_types, names, c.Function, c.ReturnType);
            var parameters = c.Function.Parameters
                .Zip(c.ParameterTypes, (p, t) => $"{body.ParameterName(p.Name)}: {_types.ParameterName(t)}");
            var text = new StringBuilder($"fn {c.Name}({string.Join(", ", parameters)}) -> {_types.Name(c.ReturnType)} {{\n");
            foreach (var line in body.Lines)
                text.Append("    ").Append(line).Append('\n');
            return new(c, text.Append("}\n").ToString(), body.Callees);
        }
        catch (WgslUnsupportedException e)
        {
            _skipped.Add($"{c.Label}: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// Orders functions after the ones they call. What is left over calls a skipped function or
    /// itself, and WGSL allows neither.
    /// </summary>
    private List<Emitted> CalleesFirst(List<Emitted> functions)
    {
        var done = new HashSet<string>();
        var ordered = new List<Emitted>();
        var pending = functions;
        while (true)
        {
            var ready = pending.Where(f => f.Callees.All(done.Contains)).ToList();
            if (ready.Count == 0)
                break;
            ordered.AddRange(ready);
            done.UnionWith(ready.Select(f => f.Source.Name));
            pending = pending.Where(f => !done.Contains(f.Source.Name)).ToList();
        }
        foreach (var f in pending)
            _skipped.Add($"{f.Source.Label}: calls {f.Callees.First(c => !done.Contains(c))}, which is recursive or not emitted");
        return ordered;
    }

    // --- text ---

    private string Module(IEnumerable<Emitted> functions)
    {
        var text = new StringBuilder("// Autogenerated by Plato.WgslWriter: DO NOT EDIT\n\n");
        foreach (var e in _types.Enums)
        {
            foreach (var c in e.Cases)
                text.Append($"const {WgslTypes.CaseName(e, c)}: i32 = {c.Tag};\n");
            text.Append('\n');
        }
        foreach (var s in _types.Structs)
        {
            text.Append($"struct {WgslNames.Escape(s.Name)} {{\n");
            foreach (var f in s.Fields)
                text.Append($"    {WgslNames.Escape(f.Name)}: {_types.Name(f.Type)},\n");
            text.Append("}\n\n");
        }
        foreach (var f in functions)
            text.Append(f.Text).Append('\n');
        if (_skipped.Count > 0)
            text.Append("// Not emitted:\n");
        foreach (var s in _skipped)
            text.Append($"// {s}\n");
        return text.ToString();
    }

    /// <summary>Byte offsets for the host that fills the buffers, so it never repeats WGSL's alignment rules.</summary>
    private string LayoutJson()
    {
        var layouts = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var s in _types.Structs)
            try
            {
                var (layout, fields) = _types.LayoutOf(s);
                layouts.Add(s.Name, new { size = layout.Size, fields = fields.Select(f => new { name = f.Name, type = f.Type, offset = f.Offset }) });
            }
            catch (WgslUnsupportedException)
            {
                // A struct with a Boolean lives only inside a shader and needs no layout.
            }
        return JsonSerializer.Serialize(layouts, new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }
}
