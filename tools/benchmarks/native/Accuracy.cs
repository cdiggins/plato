// Compares the results of the native code, the C++ and the interpreter, bit by bit.
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.FlatIr.Lowering;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.LlvmWriter;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>A call whose results differ. <see cref="Expected"/> is of <see cref="Reference"/>, the other of the native code.</summary>
public sealed record Mismatch(string Function, string Reference, string Arguments, ResultPart Expected, ResultPart Actual)
{
    /// <summary>Both are NaN, with another sign or payload. IEEE 754 leaves these bits open.</summary>
    public bool IsNaNBits => Expected.IsNaN && Actual.IsNaN;

    public override string ToString() => $"{Function}({Arguments}){Actual.Path}: {Reference} {Expected}, native {Actual}";
}

/// <param name="Functions">How many functions were compared.</param>
/// <param name="Omitted">The functions that could not be, and why.</param>
public sealed record AccuracyResult(string Program, int Functions, long InterpreterCalls, long CppCalls, IReadOnlyList<Mismatch> Mismatches,
    IReadOnlyList<string> Omitted);

/// <summary>How many calls to compare for each function: with the interpreter and with C++, for functions with loops and without.</summary>
public sealed record AccuracyOptions(int Interpreted, int InterpretedLoops, int Compiled, int CompiledLoops)
{
    public static readonly AccuracyOptions Quick = new(60, 6, 300, 30);
    public static readonly AccuracyOptions Full = new(600, 30, 20000, 2000);
}

public static class Accuracy
{
    /// <summary>An entry for every function of a program that takes and returns data, and the function it stands for.</summary>
    public static (FlatProgram Program, IReadOnlyList<FlatRoot> Roots, IReadOnlyList<string> Omitted) EveryFunction(Compilation compilation)
    {
        var lowering = PlatoFrontEnd.Lowering(compilation);
        var omitted = new List<string>();
        var roots = new List<FlatRoot>();
        foreach (var (f, i) in lowering.Callable.Select((f, i) => (f, i)))
        {
            var root = new FlatRoot($"{f.Name}_{i}", f);
            try
            {
                lowering.Lower(new[] { root });
                roots.Add(root);
            }
            catch (UnsupportedConstructException e)
            {
                omitted.Add($"{f.OwnerType.Name}.{f.Name}: {e.Message}");
            }
        }
        return (lowering.Lower(roots), roots, omitted);
    }

    /// <summary>The first parts that differ, or null. Parts that are both NaN count only when no others differ, so that they hide nothing.</summary>
    public static (ResultPart Expected, ResultPart Actual)? Difference(IReadOnlyList<ResultPart> expected, IReadOnlyList<ResultPart> actual)
    {
        (ResultPart, ResultPart)? inNaN = null;
        for (var i = 0; i < Math.Max(expected.Count, actual.Count); i++)
        {
            var (e, a) = (expected.ElementAtOrDefault(i), actual.ElementAtOrDefault(i));
            if (e == a)
                continue;
            if (!e.IsNaN || !a.IsNaN)
                return (e, a);
            inNaN ??= (e, a);
        }
        return inNaN;
    }

    /// <summary>Compares all functions of a program.</summary>
    /// <param name="folder">Where the libraries go.</param>
    /// <param name="compiler">The C++ compiler, or null to compare with the interpreter only.</param>
    public static AccuracyResult Run(BenchmarkProgram program, ILlvmTools tools, CppCompiler? compiler, AccuracyOptions options, string folder)
    {
        var sources = Path.Combine(folder, "plato");
        var compilation = PlatoFrontEnd.Check(program.Stage(sources));
        var (flat, roots, omitted) = EveryFunction(compilation);
        var build = NativeBuild.Run(flat.Module, tools, Path.Combine(folder, "cache"), NativeBuildOptions.Default);
        using var native = new NativeProgram(build.Library);

        NativeProgram? cpp = null;
        if (compiler != null)
        {
            var generated = Path.Combine(folder, "cpp");
            CppBaseline.Generate(sources, flat.Entries.Zip(roots, (_, r) => r.Function.Name), generated, false);
            CppBaseline.WriteShims(generated, flat.Module, flat.Entries.Zip(roots, (e, r) => (e, r.Function.Name)).ToList());
            cpp = new(CppBaseline.Build(generated, compiler, $"{program.Name}.dll", System.Environment.ProcessorCount / 2));
        }

        var effects = FlatEffects.Of(flat.Module);
        var interpreter = new Interpreter.Interpreter(compilation, Compiler.Types.NumberProfile.Cpu64I32);
        var mismatches = new List<Mismatch>();
        var (interpreted, compiled) = (0L, 0L);
        for (var i = 0; i < roots.Count; i++)
        {
            var (entry, function) = (flat.Entries[i], roots[i].Function);
            var hasLoop = effects[entry.Name].MayRunForever;
            var random = new InputGenerator(i);
            var (byInterpreter, byCpp) = (hasLoop ? options.InterpretedLoops : options.Interpreted, cpp == null ? 0 : hasLoop ? options.CompiledLoops : options.Compiled);
            for (var n = 0; n < Math.Max(byInterpreter, byCpp); n++)
            {
                // From tame to wild: with many special values at once, most results are NaN and say little.
                var arguments = EntryInputs.For(entry, random, (n % 4) * 0.12, hasLoop);
                var actual = native.Results(entry, arguments);
                void Compare(string reference, IReadOnlyList<ResultPart> expected)
                {
                    if (Difference(expected, actual) is var (e, a))
                        mismatches.Add(new(function.Name, reference, string.Join(", ", arguments), e, a));
                }
                if (n < byInterpreter)
                {
                    interpreted++;
                    Compare("interpreter", ResultParts.Of(entry.Result, interpreter.Invoke(function, arguments)));
                }
                if (n < byCpp)
                {
                    compiled++;
                    Compare("C++", cpp!.Results(entry, arguments));
                }
            }
        }
        cpp?.Dispose();
        return new(program.Name, roots.Count, interpreted, compiled, mismatches, omitted);
    }
}
