using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Utils;

namespace Ara3D.Geometry.CppWriter;

// Passes (--cpp-passes): ParallelMapRange over a named struct, ParallelRevise in place, and loops whose turns release their memory.
public partial class TirCppBodyWriter
{
    /// <summary>The pass structs the body uses. The writer puts their definitions before the function.</summary>
    public List<PassFunction> Passes { get; } = new();

    /// <summary>Why a card cannot run the body, when that shows while writing it and not in the text.</summary>
    public string HostReason { get; private set; }

    // The loops being written that revise a variable in place, by variable: the name of the flag that says the loop owns the array.
    private readonly Dictionary<object, string> _ownFlags = new();
    private int _nextLoopId;

    private static bool IsLambdaCall(TirNode n, string name, int lambdas, out TirCall call)
        => (call = StripCoerce(n) as TirCall) != null && call.Name == name && call.Args.Count == lambdas + 1
           && call.Args.Skip(1).All(a => StripCoerce(a) is TirLambda);

    private static object DefinitionOf(TirNode n)
        => StripCoerce(n) switch { TirVariable v => v.Def, TirParameter p => p.Def, _ => null };

    /// <summary>The name of a parameter here: the callbacks of lowered loops have others than in Plato.</summary>
    private string NameOf(TirParameter p)
        => p.Def != null && _loopParamNames.TryGetValue(p.Def, out var name) ? name : CppWriter.EscapeName(p.Def?.Name ?? "?");

    // --- one pass ------------------------------------------------------------

    // Lambdas that the function they are given to runs for each cell.
    private readonly Dictionary<TirLambda, PassFunction> _cellLambdas = new(ReferenceEqualityComparer.Instance);

    internal static bool IsUseOf(TirNode n, ParameterDef p)
        => StripCoerce(n) is TirParameter use && ReferenceEquals(use.Def, p);

    private bool IsPassCall(TirCall call)
        => call.Name == CppWriter.PassName && call.Args.Count == 2 && _w.CppTypeNameOrNull(call.Args[0].Type) == _w.IntegerCpp;

    private bool TryWritePass(TirCall call)
    {
        if (!_w.CpuOptions.Passes)
            return false;
        if (IsPassCall(call))
        {
            // The callback is a lambda, or a parameter for which the callers supply one.
            var pass = StripCoerce(call.Args[1]) is TirLambda lambda ? PassOf(lambda) : null;
            if (pass == null && StripCoerce(call.Args[1]) is not TirParameter)
                return false;
            Write("plato::PassMapRange(");
            WriteNode(call.Args[0]);
            Write(", ");
            if (pass != null)
                Write(pass.Construction);
            else
                WriteNode(call.Args[1]);
            Write(")");
            return true;
        }
        for (var i = 0; i < call.Args.Count; i++)
            if (StripCoerce(call.Args[i]) is TirLambda cell && !_cellLambdas.ContainsKey(cell) && _w.RunsOnCells(call.Callee, i) && PassOf(cell) is { } supplied)
                _cellLambdas[cell] = supplied;
        if (!IsRevisionCall(call))
            return false;
        Write("plato::PassRevised(");
        WriteNode(call.Args[0]);
        Write($", {RevisionPasses(call)})");
        return true;
    }

    /// <summary>The struct for a callback, or null when the callback uses something that C++ cannot name, such as a function value.</summary>
    private PassFunction PassOf(TirLambda lambda)
    {
        var captures = CapturesOf(lambda);
        var parameters = lambda.Parameters.Select(p => (Type: ResolveLambdaParamCpp(lambda, p), Name: CppWriter.EscapeName(p.Name))).ToList();
        var resultType = LambdaReturnType(lambda);
        var result = _w.CppTypeNameOrNull(resultType);
        var types = captures?.Select(c => c.Type).Concat(parameters.Select(p => p.Type)).Append(result).ToList();
        if (types == null || types.Any(t => t == null || _w.NamesTemplateVariable(t)))
        {
            _w.PassNotes.Add($"{_tir.Original?.Name}: a lambda stays on the host because it uses a function value, a type parameter or an element of an enclosing loop");
            return null;
        }
        var body = new TirCppBodyWriter(_w, new TirFunction(_tir.Original, lambda.Parameters, resultType, lambda.Body), result, CppWriter.PlatoTypeName(resultType));
        Passes.AddRange(body.Passes);
        Callees.AddRange(body.Callees);
        var pass = new PassFunction(_w.NextPassName(_tir.Original?.Name), captures.Select(c => (c.Type, c.Name)).ToList(),
            $"{result} operator()({parameters.Select(p => $"{p.Type} {p.Name}").JoinStringsWithComma()})", body.ToString(), body.Callees,
            !_w.HoldsNoArenaMemory(resultType) ? "its result holds arrays"
            : captures.FirstOrDefault(c => !_w.HoldsPlainArraysOnly(c.PlatoType)).Name is { } nested ? $"{nested} holds text, or arrays inside arrays"
            : body.Passes.Count > 0 ? "it contains another pass" : body.HostReason);
        Passes.Add(pass);
        return pass;
    }

    /// <summary>What a callback uses from outside, under the names it has there. Null when a use has no name to copy.</summary>
    private List<(string Type, string Name, TypeExpression PlatoType)> CapturesOf(TirLambda lambda)
    {
        var nodes = lambda.Body.Descendants().ToList();
        var bound = new HashSet<object>(lambda.Parameters, ReferenceEqualityComparer.Instance);
        var temporaries = new HashSet<string>();
        foreach (var n in nodes)
            switch (n)
            {
                case TirLambda l: bound.UnionWith(l.Parameters); break;
                case TirLet l: bound.Add(l.Def); break;
                case TirInlineBinding b: bound.Add(b.Def); break;
                case TirInlineRegion r: bound.Add(r.Result); break;
                case TirLoweredLoop l:
                    temporaries.Add(l.TempName);
                    bound.UnionWith(l.Hoisted.Select(h => h.Def));
                    break;
            }
        var captures = new List<(string Type, string Name, TypeExpression PlatoType)>();
        foreach (var n in nodes)
        {
            var (def, name, declared) = n switch
            {
                TirParameter { Def: not null } p => (p.Def, p.Def.Name, p.Def.Type),
                TirVariable { Def: not null } v => ((object)v.Def, v.Def.Name, v.Def.Type),
                TirTempRef t when !temporaries.Contains(t.Name) => (t.Name, t.Name, t.Type),
                _ => (null, null, null),
            };
            if (def == null || !bound.Add(def))
                continue;
            if (def is ParameterDef parameter && _loopParamNames.ContainsKey(parameter))
                return null;
            var type = _w.CppTypeNameOrNull(n.Type) != null ? n.Type : declared;
            captures.Add((_w.CppTypeNameOrNull(type), CppWriter.EscapeName(name), type));
        }
        return captures;
    }

    // --- in place ------------------------------------------------------------

    /// <summary>
    /// The variables a loop only ever revises: every use in the loop is <c>x = x.ParallelRevise(chosen, f)</c>. No other name can then see
    /// the array the loop owns, so writing over it gives what the pure function gives.
    /// </summary>
    private IEnumerable<object> RevisedIn(TirNode loop)
    {
        var nodes = loop.Descendants().ToList();
        var revised = nodes.OfType<TirAssign>().Where(IsRevision).Select(a => DefinitionOf(a.LValue)).GroupBy(d => d, ReferenceEqualityComparer.Instance);
        var declared = DeclaredIn(nodes);
        return revised.Where(g => !_ownFlags.ContainsKey(g.Key) && !declared.Contains(g.Key)
                && nodes.Count(n => n is not TirCoerce && ReferenceEquals(DefinitionOf(n), g.Key)) == 2 * g.Count())
            .Select(g => g.Key).ToList();
    }

    private bool IsRevision(TirAssign a)
        => StripCoerce(a.RValue) is TirCall call && IsRevisionCall(call) && DefinitionOf(a.LValue) is { } x && ReferenceEquals(x, DefinitionOf(call.Args[0]));

    // A call of ParallelRevise that can be passes: C++ can name what its callbacks use, and the elements are plain values.
    private bool IsRevisionCall(TirCall call)
        => IsLambdaCall(call, CppWriter.ReviseName, 2, out _) && call.Args.Skip(1).All(f => HasNamedCaptures((TirLambda)StripCoerce(f)))
           && _w.HoldsNoArenaMemory(ElementTypeOf(call.Args[0].Type)) && _w.CppTypeNameOrNull(call.Args[0].Type)?.StartsWith("Array<") == true;

    private string RevisionPasses(TirCall call)
        => call.Args.Skip(1).Select(f => PassOf((TirLambda)StripCoerce(f)).Construction).JoinStringsWithComma();

    private bool HasNamedCaptures(TirLambda lambda)
        => CapturesOf(lambda)?.All(c => c.Type != null && !_w.NamesTemplateVariable(c.Type)) == true;

    private static TypeExpression ElementTypeOf(TypeExpression array)
        => array?.TypeArgs?.Count == 1 ? array.TypeArgs[0] : null;

    private bool TryWriteRevision(TirAssign assign)
    {
        if (!_w.CpuOptions.Passes || DefinitionOf(assign.LValue) is not { } x || !_ownFlags.TryGetValue(x, out var own))
            return false;
        var call = (TirCall)StripCoerce(assign.RValue);
        Write("plato::PassRevise(");
        WriteNode(assign.LValue);
        Write($", {own}, {RevisionPasses(call)})");
        return true;
    }

    // --- turns ---------------------------------------------------------------

    private static HashSet<object> DeclaredIn(IEnumerable<TirNode> nodes)
        => new(nodes.Select(n => n switch
        {
            TirLet l => l.Def,
            TirInlineBinding b => b.Def,
            TirInlineRegion r => r.Result,
            _ => (object)null,
        }).Where(d => d != null), ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The variables that a loop with passes carries from turn to turn and that hold arrays. Null when its turns do not release their
    /// memory: no pass allocates in it, or <paramref name="reason"/> says why they cannot.
    /// </summary>
    private List<string> KeptByTurns(TirNode loop, TirNode body, out string reason)
    {
        reason = null;
        var nodes = loop.Descendants().ToList();
        if (!nodes.Any(n => n is TirCall c && _w.ReachesPass(c)))
            return null;
        var declared = DeclaredIn(nodes);
        if (nodes.Any(n => n is TirReturn && !InsideLambda(loop, n) || n is TirInlineExit e && !declared.Contains(e.Result)))
            reason = "it can end in the middle of a turn";
        var inBody = body.Descendants().ToHashSet<TirNode>(ReferenceEqualityComparer.Instance);
        var kept = new List<string>();
        foreach (var assign in nodes.OfType<TirAssign>())
        {
            var target = StripCoerce(assign.LValue);
            var def = DefinitionOf(target);
            if (def != null && declared.Contains(def))
                continue;
            var name = target switch { TirVariable v => CppWriter.EscapeName(v.Def?.Name), TirParameter p => NameOf(p), _ => "a field" };
            if (def == null || !inBody.Contains(assign))
                reason ??= $"it changes {name} in a way that the writer does not follow";
            else if (_w.HoldsNoArenaMemory(target.Type))
                continue;
            else if (_ownFlags.ContainsKey(def))
                reason ??= $"it changes {name} in place";
            else if (!_w.HoldsPlainArraysOnly(target.Type))
                reason ??= $"{name} holds more than plain arrays";
            else if (!kept.Contains(name))
                kept.Add(name);
        }
        return reason == null ? kept : null;
    }

    private static bool InsideLambda(TirNode root, TirNode node)
        => root.Descendants().OfType<TirLambda>().Any(l => l.Descendants().Any(n => ReferenceEquals(n, node)));

    /// <summary>Writes a loop in the forms above. False, with nothing written, when neither applies.</summary>
    private bool TryWritePassLoop(TirNode loop)
    {
        if (!_w.CpuOptions.Passes)
            return false;
        var (before, condition, body) = loop is TirGuardedLoop g ? (g.Test.Statements, g.Test.Value, g.Body)
            : (Array.Empty<TirNode>(), ((TirLoop)loop).Condition, ((TirLoop)loop).Body);
        var revised = RevisedIn(loop).ToList();
        foreach (var x in revised)
            _ownFlags[x] = $"_own{_nextLoopId++}";
        var kept = OnlyRevises(loop) ? null : KeptByTurns(loop, body, out var reason) ?? Noted(reason);
        if (revised.Count > 0 || kept != null)
        {
            WriteStartBlock();
            foreach (var x in revised)
                WriteLine($"bool {_ownFlags[x]} = false;");
            if (kept != null)
            {
                var turns = $"_turns{_nextLoopId++}";
                WriteLine($"plato::loop_turns {turns};");
                WriteGuardedLoop(before, condition, body, turns, kept.JoinStringsWithComma());
            }
            else if (loop is TirLoop plain)
                WriteLoop(plain);
            else
                WriteGuardedLoop(before, condition, body);
            WriteEndBlock();
        }
        foreach (var x in revised)
            _ownFlags.Remove(x);
        return revised.Count > 0 || kept != null;
    }

    // True when every pass of the loop is a revision in place, so that its turns allocate nothing worth releasing.
    private bool OnlyRevises(TirNode loop)
    {
        var inPlace = loop.Descendants().OfType<TirAssign>().Where(a => DefinitionOf(a.LValue) is { } x && _ownFlags.ContainsKey(x))
            .SelectMany(a => a.Descendants()).ToHashSet<TirNode>(ReferenceEqualityComparer.Instance);
        return loop.Descendants().All(n => inPlace.Contains(n) || n is not TirCall c || !_w.ReachesPass(c));
    }

    private List<string> Noted(string reason)
    {
        if (reason != null)
            _w.PassNotes.Add($"{_tir.Original?.Name}: a loop with passes keeps its memory until it ends because {reason}");
        return null;
    }
}
