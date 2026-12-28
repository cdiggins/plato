// Scalar regions (TKT-1211, --cpp-scalar-regions): a call whose result holds no arena memory runs between an arena mark and a rollback.
using System;
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.CppWriter;

public partial class TirCppBodyWriter
{
    // The rule, decided per call site from declared types alone:
    //   (a) the callee's result holds no arena memory (CppWriter.HoldsNoArenaMemory), so nothing it returns can point
    //       into the span rolled back;
    //   (b) the enclosing result does hold arena memory (the function's, or the innermost lambda's), or the call is
    //       written inside a loop of the enclosing function or lambda. A scalar function called once from a scalar
    //       function is not wrapped again: the region on the outer call already covers it. That region frees the scratch
    //       of a loop only when the loop is over, so without a region of its own each turn adds to the peak (plato-brep
    //       TKT-1587: a check of every triangle of a face held 0.1 MiB a point and ran out of memory);
    //   (c) some argument holds arena memory (an array, a record of arrays, a function value): a callee handed only
    //       scalars has little to build scratch from, and the small vector and comparison functions called in every
    //       loop stay free of a mark;
    //   (d) the callee may allocate (CppWriter.MayAllocate, a transitive analysis of the TIR): without it the first
    //       measurement wrapped 738 M calls for 152 M allocations on c211, most of them predicates and readers that
    //       touch the arena not at all.
    // Excluded: a call to a function value (TirInvoke), a bodiless intrinsic, a prelude array template (Count, At,
    // Reduce, Contains, ...), a zero-argument call (a constant), and every call inside a lambda that is not written
    // directly as a call's argument (a lambda bound to a name or returned may escape; one that is an argument runs
    // inside its call, on this thread). The arguments are evaluated inside the region: they feed only the call.
    private bool ScalarRegions => UsesCpuLambdas && _w.CpuOptions.ScalarRegions;

    private int _nextRegionId;

    /// <summary>Per lambda being written: whether it is a call's argument, so calls inside it may be wrapped, and whether its result holds arena memory.</summary>
    private readonly Stack<(bool Admits, bool ResultHoldsArena)> _regionScopes = new Stack<(bool Admits, bool ResultHoldsArena)>();

    /// <summary>The loops being written around the current position, within the innermost lambda or else the function.</summary>
    private int _loopDepth;

    /// <summary>Writes what runs once a turn of a loop.</summary>
    private void WriteInLoop(Action writeTurn)
    {
        _loopDepth++;
        writeTurn();
        _loopDepth--;
    }

    /// <summary>The lambdas written directly as a call's argument (see <see cref="WriteArgs"/>).</summary>
    private readonly HashSet<TirLambda> _argumentLambdas = new HashSet<TirLambda>(ReferenceEqualityComparer.Instance);

    private bool EnclosingScopeAdmitsRegions
    {
        get
        {
            var (admits, resultHoldsArena) = _regionScopes.Count > 0
                ? _regionScopes.Peek()
                : (true, !_w.HoldsNoArenaMemory(_tir.ZonkedReturnType ?? _tir.ReturnType));
            return admits && (resultHoldsArena || _loopDepth > 0);
        }
    }

    private (bool Admits, bool ResultHoldsArena) RegionScopeOf(TirLambda lam, TypeExpression returnType)
        => (ScalarRegions && _argumentLambdas.Contains(lam), !_w.HoldsNoArenaMemory(returnType));

    private bool WrapsInRegion(TirCall call)
    {
        if (!ScalarRegions || call.Args.Count == 0 || !EnclosingScopeAdmitsRegions)
            return false;
        if (call.Callee?.Body == null)
            return false;
        if (!_w.HoldsNoArenaMemory(call.Type ?? call.ReturnType))
            return false;
        if (_w.CpuOptions.ScalarRegionHeavy != null ? !_w.ReachesHeavyAllocator(call.Callee, _w.CpuOptions.ScalarRegionHeavy) : !_w.MayAllocate(call.Callee))
            return false;
        var argTypes = call.Args.Select(a => _w.CppTypeNameOrNull(a.Type) ?? "").ToList();
        if (CppWriter.IsPreludeArrayTemplate(call.Name, argTypes))
            return false;
        return call.Args.Any(a => !_w.HoldsNoArenaMemory(a.Type));
    }

    /// <summary>Writes the call <paramref name="writeCall"/> produces, between a mark and a rollback when the rule admits it.</summary>
    private void WriteInRegion(TirCall call, Action writeCall)
    {
        if (!WrapsInRegion(call))
        {
            writeCall();
            return;
        }
        var id = _nextRegionId++;
        Write($"[&]() {{ const auto _rm{id} = plato::arena_mark(); auto _rv{id} = ");
        writeCall();
        Write($"; plato::arena_rollback(_rm{id}); return _rv{id}; }}()");
    }
}
