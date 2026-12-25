// Turns compiler type diagnostics into findings located in source files.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Utilities;

namespace Ara3D.Geometry.Navigation;

/// <summary>One type-check error, located in source. Line is 1-based; 0 when no source node is known.</summary>
public sealed record TypeFinding(string File, int Line, string Function, string? Owner, string Code, string Message)
{
    public override string ToString()
        => $"{File}:{Line}: {Code} in {(Owner == null ? "" : Owner + ".")}{Function}: {Message}";
}

/// <summary>The errors of one function, and the file that declares it as the parser recorded it (empty when
/// unknown). An error is located at the symbol the checker blamed, which need not be in that file.</summary>
public sealed record FunctionFindings(string File, IReadOnlyList<TypeFinding> Findings);

/// <summary>The type checker's errors over a whole compilation, each located at the symbol the
/// checker blamed when it mapped one to source, otherwise at the function being checked (the
/// Linter's fallback).</summary>
public static class TypeFindings
{
    /// <summary>The errors of every bodied function, or only of those whose declaration lies in a
    /// file <paramref name="inFile"/> accepts (by the file path the parser recorded).</summary>
    public static IReadOnlyList<TypeFinding> Check(Compilation compilation, Func<string, bool>? inFile = null)
        => CheckEach(compilation, inFile).SelectMany(r => r.Findings).ToList();

    /// <summary>The same check, function by function in definition order: each bodied function that
    /// <paramref name="inFile"/> accepts and that has errors, with the file it is declared in. A function's
    /// errors depend on its own body and on the signatures and types the program declares, never on another
    /// function's body, so a holder of these results may keep those of the functions whose bodies did not
    /// change for as long as no declaration changes (WarmProgram does, per file). Functions are checked on several
    /// threads, as in <see cref="TypeChecker.CheckAll"/>; only the findings are kept, not the solvers.</summary>
    public static IReadOnlyList<FunctionFindings> CheckEach(Compilation compilation, Func<string, bool>? inFile = null)
    {
        var checker = new TypeChecker(compilation);
        _ = compilation.NormalizedFunctions; // built once here, not by every worker
        var functions = compilation.FunctionDefinitions
            .Where(f => f.Body != null)
            .Select(f => (Function: f, File: FileOf(compilation, f)))
            .Where(f => inFile == null || inFile(f.File))
            .ToList();
        return OrderedParallel.Map(functions, f => new FunctionFindings(f.File, Errors(compilation, checker.Check(f.Function))))
            .Where(f => f.Findings.Count > 0)
            .ToList();
    }

    private static IReadOnlyList<TypeFinding> Errors(Compilation compilation, TypeCheckResult result)
        => result.Succeeded ? Array.Empty<TypeFinding>() : result.Errors.Select(d => Locate(compilation, result, d)).ToList();

    /// <summary>The file a function is declared in, as the parser recorded it; empty when unknown.</summary>
    public static string FileOf(Compilation compilation, FunctionDef f)
        => NodeOf(compilation, f)?.GetRange()?.FilePath.ToString() ?? "";

    private static TypeFinding Locate(Compilation compilation, TypeCheckResult r, CheckDiagnostic d)
    {
        // A type expression compares by value, so its one syntax node is that of some occurrence of the type
        // anywhere in the program (the one resolved last), not of this error: such an error is located at its function.
        var node = (d.Origin != null && d.Origin is not TypeExpression ? compilation.GetAstNode(d.Origin) : null) ?? NodeOf(compilation, r.Function);
        var range = node?.GetRange();
        return new TypeFinding(
            range?.FilePath.ToString() ?? "",
            range != null ? range.BeginLineIndex + 1 : 0,
            r.Function?.Name ?? "?",
            r.Function?.OwnerType?.Name,
            d.Code,
            d.Message);
    }

    private static AstNode? NodeOf(Compilation compilation, FunctionDef? fd)
    {
        if (fd == null)
            return null;
        var direct = compilation.GetAstNode(fd);
        if (direct != null)
            return direct;
        var method = fd.OwnerType?.Methods.FirstOrDefault(m => m.Function == fd);
        return method != null ? compilation.GetAstNode(method) : null;
    }
}
