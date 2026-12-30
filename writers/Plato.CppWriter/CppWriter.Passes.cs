using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.CppWriter;

// Passes (--cpp-passes): which functions a graphics card can run, where they are written, and the report.
public partial class CppWriter
{
    /// <summary>The library function whose calls are passes.</summary>
    public const string PassName = "ParallelMapRange";
    /// <summary>The library function that a loop may carry out in place.</summary>
    public const string ReviseName = "ParallelRevise";

    /// <summary>For the report: what the body writers could not turn into passes or memory of turns, and why.</summary>
    internal List<string> PassNotes { get; } = new();

    private int _nextPassId;
    internal string NextPassName(string function) => $"Pass{_nextPassId++}_{function}";

    private readonly Dictionary<FunctionDef, bool> _reachesPass = new();
    private readonly Dictionary<(FunctionDef, int), bool> _runsOnCells = new();

    /// <summary>True when the call is a pass or the function it calls leads to one. Calls of function values are not followed.</summary>
    internal bool ReachesPass(TirCall call)
        => IsPassName(call.Name) || call.Callee != null && Known(_reachesPass, call.Callee, def => CallsIn(def)
            .Select(c => (IsPassName(c.Name), c.Callee)));

    private static bool IsPassName(string name) => name == PassName || name == ReviseName;

    /// <summary>
    /// True when <paramref name="def"/> gives its parameter number <paramref name="index"/> to a pass, itself or through another
    /// function. A lambda that a caller supplies there is the function of one cell.
    /// </summary>
    internal bool RunsOnCells(FunctionDef def, int index)
        => def != null && Known(_runsOnCells, (def, index), at => CallsIn(at.Item1)
            .SelectMany(c => c.Args.Select((a, i) => (Arg: a, Index: i, Call: c)))
            .Where(u => TirCppBodyWriter.IsUseOf(u.Arg, TryGetStaticTir(at.Item1).Parameters.ElementAtOrDefault(at.Item2)))
            .Select(u => (u.Call.Name == PassName && u.Index == 1, (u.Call.Callee, u.Index))));

    private IEnumerable<TirCall> CallsIn(FunctionDef def)
        => def == null ? Enumerable.Empty<TirCall>() : TryGetStaticTir(def)?.Body?.Descendants().OfType<TirCall>() ?? Enumerable.Empty<TirCall>();

    // Walks from `start` along `next`, which says of each step whether it arrives. Only the answer for `start` is kept: what a walk
    // finds out about the places between depends, where calls form a circle, on where it began.
    private static bool Known<T>(Dictionary<T, bool> answers, T start, Func<T, IEnumerable<(bool Arrives, T To)>> next)
    {
        if (answers.TryGetValue(start, out var known))
            return known;
        var seen = new HashSet<T> { start };
        var open = new Stack<T>(seen);
        var found = false;
        while (!found && open.TryPop(out var at))
            foreach (var (arrives, to) in next(at))
            {
                found |= arrives;
                if (to != null && seen.Add(to))
                    open.Push(to);
            }
        return answers[start] = found;
    }

    internal bool NamesTemplateVariable(string cppType)
        => CppIdentifiers(cppType).Any(id => IsTemplateParamType(id) || CpuTemplateVarsInUse().Contains(id));

    /// <summary>
    /// True when the arrays in a value of <paramref name="type"/> can all be reached by name and hold plain values: numbers, arrays of what
    /// <see cref="HoldsNoArenaMemory(TypeExpression)"/> accepts, and records of these.
    /// </summary>
    public bool HoldsPlainArraysOnly(TypeExpression type)
        => type != null && HoldsPlainArraysOnly(TypeInstance.Create(type), new HashSet<string>());

    private bool HoldsPlainArraysOnly(TypeInstance type, HashSet<string> visiting)
    {
        var cpp = CppTypeNameOrNull(type);
        if (cpp == null)
            return false;
        if (HoldsNoArenaMemory(type, new HashSet<string>()))
            return true;
        if (cpp.StartsWith("Array<"))
            return type.Args.Count == 1 && HoldsNoArenaMemory(type.Args[0], new HashSet<string>());
        var record = type.Args.Count == 0 && StructNames.Contains(type.Name) ? ConcreteNamed(type.Name) : null;
        if (record == null || record.TypeDef.IsSum || record.TypeDef.TypeParameters.Count > 0 || !visiting.Add(type.Name))
            return false;
        var plain = record.TypeDef.Fields.All(f => HoldsPlainArraysOnly(TypeInstance.Create(f.Type), visiting));
        visiting.Remove(type.Name);
        return plain;
    }

    /// <summary>For plato_types.hpp: how plato_passes.hpp finds the arrays in each record that holds some.</summary>
    private string ArrayVisitors()
        => string.Concat(CpuStructs()
            .Where(s => s.Type != null && !s.Type.TypeDef.IsSum && s.Type.TypeDef.TypeParameters.Count == 0)
            .Select(s => (s.Name, Fields: s.Fields.Where(f => !HoldsNoArenaMemory(f.Type)).ToList(), Plain: s.Fields.All(f => HoldsPlainArraysOnly(f.Type))))
            .Where(s => s.Plain && s.Fields.Count > 0)
            .Select(s => $"template <class V> inline void visit_arrays(V& v, {s.Name}& x) {{ {string.Concat(s.Fields.Select(f => $"visit_arrays(v, x.{EscapeName(f.Name)}); "))}}}\n"));

    // ---- which functions a card can run ----

    /// <summary>The functions of the runtime that both machines can run: those marked PLATO_CELL.</summary>
    private static readonly Lazy<HashSet<string>> RuntimeCellNames = new(()
        => Regex.Matches(CppCpuPrelude.Text, @"PLATO_CELL [^;{()]*?(\w+)\(").Select(m => m.Groups[1].Value).ToHashSet());

    private static readonly HashSet<string> CallLikeWords = new()
    {
        "if", "while", "for", "switch", "return", "sizeof", "static_cast", "double", "float", "int32_t", "bool", "char16_t",
    };

    private static readonly Regex CalledName = new(@"(\w+)\s*(?:<[\w\s,:]*>)?\s*\(", RegexOptions.Compiled);

    /// <summary>
    /// Sorts the passes of <paramref name="live"/> by where they can run. A card can run a pass when everything it reaches is written in
    /// this program without allocation, text, function values or recursion. The check reads the written text, so a construct it does
    /// not know keeps a pass on the host and cannot break the build for the card.
    /// </summary>
    private sealed class CardPasses
    {
        private readonly CppWriter _writer;
        private readonly Dictionary<string, Emitted> _byKey = new();
        private readonly ILookup<string, Emitted> _byName;
        private readonly Dictionary<Emitted, string> _reasons = new();
        private readonly Dictionary<string, string> _passReasons = new();

        /// <summary>The functions to write inline, marked for both machines.</summary>
        public HashSet<Emitted> Cells { get; } = new();

        public CardPasses(CppWriter writer, IReadOnlyList<Emitted> live)
        {
            _writer = writer;
            foreach (var e in live)
                _byKey.TryAdd(e.Key, e);
            _byName = live.Where(e => e.Label != "generated.template").ToLookup(e => e.Name);
            foreach (var pass in live.SelectMany(e => e.Passes))
            {
                var reason = pass.HostReason ?? ReasonIn(pass.Body, pass.Callees);
                _passReasons[pass.Name] = reason;
                if (reason == null)
                    AddCells(pass.Callees);
            }
        }

        public bool OnCard(PassFunction pass) => _passReasons[pass.Name] == null;

        public IEnumerable<string> Report
            => _passReasons.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}: {(p.Value == null ? "card" : $"host, {p.Value}")}");

        private IEnumerable<Emitted> Targets(IReadOnlyList<CallSite> callees)
            => callees.Select(c => _writer.FindCpu(c, _byKey, _byName, true)).Where(e => e != null && !e.Provided).Distinct();

        private void AddCells(IReadOnlyList<CallSite> callees)
        {
            foreach (var e in Targets(callees))
                if (Cells.Add(e))
                    AddCells(e.Callees);
        }

        private string ReasonOf(Emitted e)
        {
            if (_reasons.TryGetValue(e, out var known))
                return known;
            _reasons[e] = $"{e.Name} calls itself";
            return _reasons[e] = e.IsTemplate ? $"{e.Name} is generic" : e.HostReason ?? ReasonIn(e.Definition.Substring(e.Prototype.Length), e.Callees);
        }

        private string ReasonIn(string body, IReadOnlyList<CallSite> callees)
        {
            var targets = Targets(callees).ToList();
            var written = targets.Select(e => DeclaredName(e.Prototype)).ToHashSet();
            var unknown = CalledName.Matches(body).Select(m => m.Groups[1].Value)
                .FirstOrDefault(n => !written.Contains(n) && !CallLikeWords.Contains(n) && !RuntimeCellNames.Value.Contains(n) && !_writer.StructNames.Contains(n));
            return unknown != null ? $"it calls {unknown}, which only the host has"
                : body.Contains("PLATO_S") || body.Contains("String") ? "it uses text"
                : targets.Select(ReasonOf).FirstOrDefault(r => r != null);
        }
    }

    private CardPasses _cardPasses;

    private bool IsCell(Emitted e) => _cardPasses?.Cells.Contains(e) == true;

    private string DefinitionOf(Emitted e) => e.Passes.Count == 0 ? e.Definition : WithPasses(e, _cardPasses.OnCard);

    private static string WithPasses(Emitted e, Func<PassFunction, bool> onCard)
        => string.Concat(e.Passes.Select(p => p.Definition(onCard(p)))) + e.Definition;

    /// <summary>plato_cells.hpp: the functions of one cell, for <c>cl</c> to inline and for <c>nvcc</c> to compile for both machines.</summary>
    private string BuildCells(IEnumerable<Emitted> live)
    {
        var cells = live.Where(IsCell).ToList();
        var sb = new StringBuilder(Banner)
            .Append("// The functions that passes call for each cell. PLATO_CELL marks them for the processor and a graphics card.\n")
            .Append("#pragma once\n#include \"plato_types.hpp\"\n\nnamespace plato {\n\n");
        foreach (var e in cells)
            sb.Append($"PLATO_CELL inline {e.Prototype};\n");
        sb.Append('\n');
        foreach (var e in cells)
            sb.Append($"PLATO_CELL inline {e.Definition.TrimEnd('\r', '\n')}\n\n");
        return sb.Append("} // namespace plato\n").ToString();
    }

    private void WritePassFiles(IReadOnlyList<Emitted> live)
    {
        if (!CpuOptions.Passes)
            return;
        _cardPasses = new CardPasses(this, live);
        Files["plato_cells.hpp"] = new StringBuilder(BuildCells(live));
        Files["plato_passes.txt"] = new StringBuilder(string.Concat(_cardPasses.Report.Concat(PassNotes.Distinct()).Select(l => l + "\n")));
    }
}
