// Takes Plato source files to a flat program, with the passes and switches of the C++ writer.
using Ara3D.Geometry.CLI;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.CppWriter;
using Ara3D.Geometry.FlatIr.Lowering;
using Ara3D.Geometry.Navigation;
using Ara3D.Parakeet.Grammars;
using Ara3D.Utils;

namespace Ara3D.Geometry.NativeBenchmarks;

public static class PlatoFrontEnd
{
    // The grammar makes each rule on first use, in a table that two threads must not fill at once. So all are made here, before any use.
    static PlatoFrontEnd()
        => _ = PlatoGrammar.Instance.GetRules().ToList();

    /// <summary>Parses, resolves and type-checks files.</summary>
    /// <exception cref="InvalidOperationException">The program has an error.</exception>
    public static Compilation Check(IReadOnlyList<string> files)
    {
        var documents = DocumentLoader.ParseAll(files.Select(f => new FilePath(f)).ToList(), Ara3D.Logging.Logger.Null);
        if (documents.FirstOrDefault(d => !d.Parser.Succeeded) is { } bad)
            throw new InvalidOperationException($"{bad.Input.File}: {string.Join("; ", bad.Parser.ErrorMessages)}");
        var compilation = new Compilation(Ara3D.Logging.Logger.Null, documents.Select(d => d.Ast));
        if (!compilation.CompletedCompilation)
            throw new InvalidOperationException("The program does not compile: " + string.Join("; ", compilation.SymbolFactory.Errors.Select(e => e.Message).Concat(compilation.SemanticErrors).Concat(compilation.InternalErrors)));
        var errors = TypeFindings.CheckBeforeWriting(compilation).Select(e => e.ToString()).Distinct().ToList();
        return errors.Count == 0 ? compilation : throw new InvalidOperationException(string.Join("\n", errors));
    }

    public static ProgramLowering Lowering(Compilation compilation)
        => new(compilation, new(compilation, CppTirPipeline.PassOrder, WriterSwitches.Resolve(Array.Empty<string>(), WriterTarget.Cpu).Switches));
}
