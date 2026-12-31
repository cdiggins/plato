// The writers' optimisation switches: one table of names, the targets each applies to, per-target defaults,
// dependencies and parameters, and the resolution of --x / --no-x / --x=value spellings against it, shared by
// generate and run.
using Ara3D.Geometry.CSharpWriter;
using Ara3D.Geometry.Optimizer;

namespace Ara3D.Geometry.CLI;

/// <summary>The outputs a switch can apply to. <see cref="Cpu"/> is <c>--cpp --profile=cpu64i32</c>;
/// <see cref="Other"/> is every other writer (TypeScript, Rust, GLSL, plain C++, CUDA).</summary>
[Flags]
public enum WriterTarget
{
    None = 0,
    CSharp = 1,
    Cpu = 2,
    Other = 4,
}

/// <summary>The value a parameterised switch takes (<c>--name=value</c>): what it must be, as the error names it.</summary>
public sealed record SwitchParameter(string Expectation, Func<string, bool> IsValid)
{
    public static SwitchParameter PositiveInt { get; } = new("a positive integer", v => int.TryParse(v, out var n) && n >= 1);
    public static SwitchParameter Text { get; } = new("a value", v => v.Length > 0);
    public static SwitchParameter NumberType { get; } = new("float or double", v => v is "float" or "double");
    /// <summary>Names between commas, or <c>@FILE</c> for a file that holds them (<see cref="WriterSwitches.WithNamesFromFiles"/>).</summary>
    public static SwitchParameter Names { get; } = new("names separated by commas, or @FILE", _ => true);
}

/// <summary>One writer switch: its name without dashes, the targets it applies to, the targets it is on by default
/// for, the switch it depends on (null for none), and for a parameterised switch the value it takes.</summary>
public sealed record WriterSwitch(string Name, WriterTarget Targets, WriterTarget Defaults = WriterTarget.None, string? Requires = null)
{
    /// <summary>Non-null for a switch spelled <c>--name=value</c>; it is on when a value is given.</summary>
    public SwitchParameter? Parameter { get; init; }

    /// <summary>For a parameterised switch, the value it takes for the targets in <see cref="Defaults"/> when it is not spelled.</summary>
    public string? DefaultValue { get; init; }

    /// <summary>On by default for C# output.</summary>
    public bool Default => Defaults.HasFlag(WriterTarget.CSharp);
}

/// <summary>
/// The writer switches. Each is accepted as <c>--name</c> and <c>--no-name</c> (a parameterised one as
/// <c>--name=value</c>, and <c>--no-name</c> to drop a value given earlier); the last spelling wins. A switch is on
/// by default for the targets in its <see cref="WriterSwitch.Defaults"/>; elsewhere it starts off. A defaulted
/// switch whose dependency is off is off too, silently; a switch the user passed explicitly stays on, and
/// <see cref="Check"/> reports the missing dependency or a target the switch does not apply to.
/// <c>--no-writer-defaults</c> turns every default off (the output before defaults existed); an explicit
/// <c>--name</c> still turns that one switch on.
/// <para>Adding a switch is one row in <see cref="Table"/> plus the pass or emitter that reads it through
/// <see cref="SwitchSet.On"/> (a pass: <c>ctx.On("name")</c>; a parameterised switch: <c>ctx.Switches.Int("name", fallback)</c>).
/// A C++ switch names <see cref="WriterTarget.Cpu"/> in its targets; a pass already in both backends' lists that
/// becomes valid for C++ needs only <see cref="WriterTarget.Cpu"/> added to its row.</para>
/// </summary>
public static class WriterSwitches
{
    public const string Umbrella = "--no-writer-defaults";

    private const WriterTarget CS = WriterTarget.CSharp;
    private const WriterTarget CsCpu = WriterTarget.CSharp | WriterTarget.Cpu;
    private const WriterTarget Cpu = WriterTarget.Cpu;

    // Order matters: a switch comes after the one it requires.
    public static readonly IReadOnlyList<WriterSwitch> Table = new WriterSwitch[]
    {
        new("loops", CsCpu, CsCpu), // a Cpu default too: hoist-invariants, on for Cpu, needs it and a defaulted switch whose dependency is off is silently off
        new("fuse", CsCpu, CS),
        new("fuse-consumers", CsCpu, CS, "loops"),
        new("exact-output", CsCpu, CS, "loops"),
        new("lean-inlining", CS, CS),
        new("share-calls", CsCpu, CsCpu),
        new("lower-scalars", CS, CS),
        new("concrete-arrays", CS, CS),
        new("presize", CS, CS),
        new("in-place", CS, CS),
        new("sink-bindings", CsCpu, CsCpu),
        new("bind-scrutinee", CsCpu, CsCpu),
        new("share-calls-wide", CsCpu, CsCpu),
        new("closure-free", CS, CS),
        new("in-params", CS, CS),
        new("switch-match", CS, CS),
        new("hoist-invariants", CsCpu, CsCpu, "loops"),
        new("cache-constants", CS, CS),
        new("primitive-compare", CS, CS),
        new("lower-more", CS, CS, "loops"),
        new("specialize-callbacks", CS, CS),
        new("specialize-callbacks-lean", CS, Requires: "specialize-callbacks"),
        // TKT-1152: off by default until each is measured and pinned in plato-brep.
        // On for Cpu since timing window 2 (2026-11-04, geomean 0.951 with bind-component-receivers); C# keeps it off.
        new("scalar-arrays", CsCpu, Cpu),
        // A case test inside a match arm on the same name folds (the Cpu list runs it after inlining); on for Cpu since 2026-11-07.
        new("refine-sums", Cpu, Cpu),
        // --refine-split=A,B: each named function is wrapped at entry in a match on the sum value its callees test most, and the
        // calls below it go to clones specialized per case; --refine-clones=N caps the clones (default 2000). Off until measured.
        new("refine-split", Cpu, Requires: "refine-sums") { Parameter = SwitchParameter.Names },
        new("refine-clones", Cpu, Requires: "refine-sums") { Parameter = SwitchParameter.PositiveInt },
        new("owned-arrays", CS),
        new("stack-arrays", CS, Requires: "owned-arrays"),
        new("span-params", CS, Requires: "owned-arrays"),
        // C++ (Cpu dialect) only. --cpp-roots names the functions whose reachable set must all be emitted.
        new("cpp-roots", Cpu) { Parameter = SwitchParameter.Names },
        // Native copy removal (on for Cpu since timing window 1, 2026-11-04; see CppCpuOptions): the parameter borrow rule and borrowed reads.
        new("cpp-borrow-params", Cpu, Cpu),
        new("cpp-borrow-reads", Cpu, Cpu),
        new("cpp-borrow-nontrivial", Cpu, Cpu),
        // The record size at or over which a read-only parameter borrows: 32 by default for Cpu (W2); CppCpuOptions.BorrowMinBytes (256) when absent.
        new("cpp-borrow-min-bytes", Cpu, Cpu) { Parameter = SwitchParameter.PositiveInt, DefaultValue = "32" },
        // Sum layout (on for Cpu since timing window 1): a chain of case predicates on one sum becomes switch (Kind); a sum is Kind plus one union of per-case structs.
        new("cpp-sum-switch", Cpu, Cpu),
        new("cpp-sum-compact", Cpu, Cpu),
        // String literals (on for Cpu since timing window 1): each constant is built once per use site.
        new("cpp-static-strings", Cpu, Cpu),
        // TKT-1223, on for Cpu since 2026-11-07 (link 60 to 18.5 s, cold build 69 to 21 s, ten files byte-identical, no slowdown): the program's distinct
        // string constants are one table with one initializer (plato_strings.cpp) and each site an index; replaces the per-site static when on.
        new("cpp-string-pool", Cpu, Cpu),
        // TKT-1211, on for Cpu since 2026-11-06 (c211 at 22 threads x0.62, peak 102 MB to 25 MB, ten files identical): a call whose result holds no arena memory, made inside a function whose result does, runs between an arena mark and a rollback.
        new("cpp-scalar-regions", Cpu, Cpu),
        // TKT-1211: with cpp-scalar-regions, wrap only calls that reach one of these functions (the heaviest allocators of a tally).
        new("cpp-scalar-region-heavy", Cpu, Requires: "cpp-scalar-regions") { Parameter = SwitchParameter.Names },
        // TKT-1208: an array literal is one call to plato::make_literal<T>(a, b, ...) instead of an immediately invoked lambda
        // (1,360 of the mesher's 2,904 lambda literals); off until plato-brep measures the link and pins it.
        new("cpp-literal-calls", Cpu),
        // A FlatMap that keeps or drops one element per input, and with --fuse a Filter, fills a growing buffer, not one array per element. On for Cpu since
        // 2026-12-29 (TKT-1632): two sparse STEP kernels fell from 24 MiB of arena to under 0.2 MiB with 40% less CPU; dense output cost 9.5% more.
        new("cpp-stream-flatmap", Cpu, Cpu, "loops"),
        // 2026-11-07 (plato-brep docs/plans/cpp-simd-under-tolerance-2026-11-07.md): the record arithmetic of Policies/SimdKernels.cs is also written as AVX2 kernel calls under #if PLATO_SIMD.
        new("cpp-simd-kernels", Cpu),
        // compiler-665: ParallelMapRange over named structs, which nvcc compiles into kernels; ParallelRevise in place; loops whose turns release their memory.
        new("cpp-passes", Cpu),
        // compiler-665: --cpp-number=float makes Number a 32-bit number; double when absent.
        new("cpp-number", Cpu) { Parameter = SwitchParameter.NumberType },
        // The most lines of definitions in one emitted function unit; CppCpuOptions.DefaultUnitLines (5000) when absent.
        new("cpp-unit-lines", Cpu) { Parameter = SwitchParameter.PositiveInt },
        // --cpp-prune-to-roots=A,B writes only what --cpp-roots and A,B (functions or types a host names) reach; absent, everything.
        new("cpp-prune-to-roots", Cpu) { Parameter = SwitchParameter.Names },
        // With --cpp-prune-to-roots, only the bodies the roots demand go through the optimizer, not every body of the program.
        new("cpp-demand-bodies", Cpu),
    };

    private static WriterSwitch? Find(string name) => Table.FirstOrDefault(s => s.Name == name);

    public static bool IsSwitch(string name) => Find(name) != null;

    /// <summary>The names the unknown-option check accepts for the table: <c>--x</c>, <c>--no-x</c>, <c>--x=value</c> for a
    /// parameterised switch, and the umbrella.</summary>
    public static bool IsSpelling(string arg)
    {
        if (arg == Umbrella) return true;
        if (!arg.StartsWith("--", StringComparison.Ordinal)) return false;
        if (arg.StartsWith("--no-", StringComparison.Ordinal) && IsSwitch(arg[5..])) return true;
        var eq = arg.IndexOf('=');
        var row = Find(eq < 0 ? arg[2..] : arg[2..eq]);
        return row != null && (eq < 0) == (row.Parameter == null);
    }

    /// <summary>The first <c>--no-</c> option that names no writer switch, or null.</summary>
    public static string? UnknownNegation(IEnumerable<string> args)
        => args.FirstOrDefault(a => a.StartsWith("--no-", StringComparison.Ordinal) && !IsSpelling(a));

    /// <summary>The arguments, with <c>--name=@FILE</c> replaced by <c>--name=A,B</c> for each switch that takes names, because
    /// Windows allows a command line of 32,767 characters. The file has names on lines or between commas; <c>#</c> starts a
    /// comment. Call it before <see cref="Resolve(IEnumerable{string}, WriterTarget)"/>, which reads no files; only generate does,
    /// because these switches are for C++. Throws <see cref="ArgumentException"/>, naming the switch, for a file that cannot be read or has no names.</summary>
    public static string[] WithNamesFromFiles(IEnumerable<string> args)
        => args.Select(WithNamesFromFile).ToArray();

    private static string WithNamesFromFile(string arg)
    {
        var at = arg.IndexOf("=@", StringComparison.Ordinal);
        if (at < 0 || !arg.StartsWith("--", StringComparison.Ordinal) || Find(arg[2..at])?.Parameter != SwitchParameter.Names) return arg;
        var path = arg[(at + 2)..];
        try
        {
            var names = File.ReadLines(path).SelectMany(line => line.Split('#')[0]
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList();
            return names.Count > 0 ? arg[..(at + 1)] + string.Join(",", names)
                : throw new ArgumentException($"{arg[..at]}: no names in {path}.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException || e is ArgumentException && path.Length == 0)
        {
            throw new ArgumentException($"{arg[..at]}: cannot read the names in '{path}'. {e.Message}", e);
        }
    }

    /// <summary>Resolves the switches of an argument list. <paramref name="csharpTarget"/> says whether the
    /// output is C# (C# defaults apply) or something else (every switch starts off).</summary>
    public static ResolvedWriterSwitches Resolve(IEnumerable<string> args, bool csharpTarget)
        => Resolve(args, csharpTarget ? WriterTarget.CSharp : WriterTarget.Other);

    /// <summary>Resolves the switches of an argument list for one target: its defaults, then the explicit spellings.</summary>
    public static ResolvedWriterSwitches Resolve(IEnumerable<string> args, WriterTarget target)
    {
        var list = args.ToList();
        var defaults = !list.Contains(Umbrella);
        var explicitState = new Dictionary<string, bool>();
        var values = new Dictionary<string, string>();
        foreach (var a in list)
        {
            if (!a.StartsWith("--", StringComparison.Ordinal)) continue;
            if (a.StartsWith("--no-", StringComparison.Ordinal) && IsSwitch(a[5..]))
            {
                explicitState[a[5..]] = false;
                values.Remove(a[5..]);
                continue;
            }
            var eq = a.IndexOf('=');
            var row = Find(eq < 0 ? a[2..] : a[2..eq]);
            if (row == null || (eq < 0) != (row.Parameter == null)) continue;
            explicitState[row.Name] = true;
            if (eq >= 0) values[row.Name] = a[(eq + 1)..];
        }
        var on = new HashSet<string>();
        foreach (var s in Table.Where(s => s.Parameter == null))
        {
            var value = explicitState.TryGetValue(s.Name, out var e)
                ? e
                : defaults && s.Defaults.HasFlag(target) && (s.Requires == null || on.Contains(s.Requires));
            if (value) on.Add(s.Name);
        }
        foreach (var s in Table.Where(s => s.Parameter != null && s.DefaultValue != null && !explicitState.ContainsKey(s.Name)))
            if (defaults && s.Defaults.HasFlag(target) && (s.Requires == null || on.Contains(s.Requires)))
                values[s.Name] = s.DefaultValue!;
        return new ResolvedWriterSwitches(new SwitchSet(on, values));
    }

    /// <summary>The first problem with the resolved switches for <paramref name="target"/>, or null: a switch on that does
    /// not apply to the target, a switch on whose dependency is off, or a parameter value of the wrong form.</summary>
    public static string? Check(ResolvedWriterSwitches resolved, WriterTarget target)
    {
        foreach (var s in Table.Where(s => resolved.Switches.On(s.Name)))
        {
            if (!s.Targets.HasFlag(target))
                return $"--{s.Name} applies to {TargetNames(s.Targets)} generation only.";
            if (s.Requires != null && !resolved.Switches.On(s.Requires))
                return $"--{s.Name} requires --{s.Requires}.";
            if (s.Parameter != null && !s.Parameter.IsValid(resolved.Switches.Value(s.Name)!))
                return $"--{s.Name} requires {s.Parameter.Expectation}.";
        }
        return null;
    }

    private static string TargetNames(WriterTarget targets)
        => string.Join(" and ", new[] { (WriterTarget.CSharp, "C#"), (WriterTarget.Cpu, "C++ (--cpp --profile=cpu64i32)"), (WriterTarget.Other, "other") }
            .Where(t => targets.HasFlag(t.Item1)).Select(t => t.Item2));

    /// <summary>The loop-optimisation options the resolved switches select; they carry the whole set too.</summary>
    public static LoopOptimizationOptions ToLoopOptions(ResolvedWriterSwitches s)
        => LoopOptimizationOptions.From(s.Switches);
}

/// <summary>The switches that are on after defaults, dependencies and explicit spellings.</summary>
public sealed class ResolvedWriterSwitches
{
    internal ResolvedWriterSwitches(SwitchSet switches) => Switches = switches;

    /// <summary>The resolved set, as writers and passes read it.</summary>
    public SwitchSet Switches { get; }

    public bool this[string name]
        => WriterSwitches.IsSwitch(name) ? Switches.On(name) : throw new ArgumentException($"Not a writer switch: {name}");

    /// <summary>The value of a parameterised switch, or null when it was not given.</summary>
    public string? Value(string name)
        => WriterSwitches.IsSwitch(name) ? Switches.Value(name) : throw new ArgumentException($"Not a writer switch: {name}");
}
