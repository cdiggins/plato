// Takes Plato source files to a flat program, with the passes and switches of the C++ writer.
using Ara3D.Geometry.CLI;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Geometry.FlatIr.Lowering;
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;

namespace Ara3D.Geometry.NativeBenchmarks;

public static class PlatoFrontEnd
{
    /// <summary>The files as they are now, in the order given.</summary>
    public static IReadOnlyList<SourceFile> Read(IReadOnlyList<string> files)
        => files.Select((f, i) => new SourceFile(i, new FilePath(f), File.ReadAllText(f))).ToList();

    /// <summary>Parses, resolves and type-checks files.</summary>
    /// <exception cref="InvalidOperationException">The program has an error.</exception>
    public static Compilation Check(IReadOnlyList<string> files)
        => Check(Read(files), new());

    /// <summary>Resolves and type-checks a whole program. Only files that <paramref name="parsed"/> lacks are parsed.</summary>
    /// <exception cref="InvalidOperationException">The program has an error.</exception>
    public static Compilation Check(IReadOnlyList<SourceFile> files, ParseCache parsed)
    {
        var trees = parsed.ParseAll(files);
        if (trees.FirstOrDefault(t => !t.Parsed) is { } bad)
            throw new InvalidOperationException($"{bad.File.Path}: {string.Join("; ", bad.ParseErrors)}");
        var compilation = new Compilation(Ara3D.Logging.Logger.Null, trees.Select(t => t.Ast));
        if (!compilation.CompletedCompilation)
            throw new InvalidOperationException("The program does not compile: " + string.Join("; ", compilation.SymbolFactory.Errors.Select(e => e.Message).Concat(compilation.SemanticErrors).Concat(compilation.InternalErrors)));
        var errors = TypeFindings.CheckBeforeWriting(compilation).Select(e => e.ToString()).Distinct().ToList();
        return errors.Count == 0 ? compilation : throw new InvalidOperationException(string.Join("\n", errors));
    }

    public static ProgramLowering Lowering(Compilation compilation)
        => new(compilation, new(compilation, CppTirPipeline.PassOrder, WriterSwitches.Resolve(Array.Empty<string>(), WriterTarget.Cpu).Switches));
}
