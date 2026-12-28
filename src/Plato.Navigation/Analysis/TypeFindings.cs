// Turns compiler type diagnostics into findings located in source files.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Utilities;

namespace Ara3D.Geometry.Navigation;

/// <summary>One type-check error, located in source. Line is 1-based; 0 when no source node is known. Function
/// names the function checked, or the sum type when its declaration is at fault.</summary>
public sealed record TypeFinding(string File, int Line, string Function, string? Owner, string Code, string Message)
{
    public override string ToString()
        => $"{File}:{Line}: {Code} in {(Owner == null ? "" : Owner + ".")}{Function}: {Message}";
}

/// <summary>The errors of one function or sum type declaration, and the file that declares it as the parser
/// recorded it (empty when unknown). An error is located at the symbol the checker blamed, which need not be in
/// that file.</summary>
public sealed record DeclarationFindings(string File, IReadOnlyList<TypeFinding> Findings);

/// <summary>The errors that make a compiled program wrong, over a whole compilation: those of the
/// <see cref="TypeChecker"/> and those of the <see cref="SumTypeChecker"/>, whose malformed matches the elaborator
/// would lower without complaint. Each is located at the symbol the checker blamed when it mapped one to source,
/// otherwise at the function or type being checked (the Linter's fallback).</summary>
public static class TypeFindings
{
    /// <summary>The errors of every sum type and bodied function, or only of those whose declaration lies in a
    /// file <paramref name="inFile"/> accepts (by the file path the parser recorded).</summary>
    public static IReadOnlyList<TypeFinding> Check(Compilation compilation, Func<string, bool>? inFile = null)
        => CheckEach(compilation, inFile).SelectMany(r => r.Findings).ToList();

    /// <summary>The errors of the whole program, read from <see cref="Compilation.TypeCheckResults"/>: for a program that
    /// a code writer reads next, which then need not check it again.</summary>
    public static IReadOnlyList<TypeFinding> CheckBeforeWriting(Compilation compilation)
    {
        var results = compilation.TypeCheckResults.ToDictionary(r => r.Function);
        return CheckEach(compilation, null, f => results[f]).SelectMany(r => r.Findings).ToList();
    }

    /// <summary>The same check, one declaration at a time: each sum type, then each bodied function in definition
    /// order, that <paramref name="inFile"/> accepts and that has errors, with the file it is declared in. A function's
    /// errors depend on its own body and on the signatures and types the program declares, never on another
    /// function's body, so a holder of these results may keep those of the functions whose bodies did not
    /// change for as long as no declaration changes (WarmProgram does, per file). Functions are checked on several
    /// threads, as in <see cref="TypeChecker.CheckAll"/>; only the findings are kept, not the solvers.</summary>
    public static IReadOnlyList<DeclarationFindings> CheckEach(Compilation compilation, Func<string, bool>? inFile = null)
        => CheckEach(compilation, inFile, new TypeChecker(compilation).Check);

    private static IReadOnlyList<DeclarationFindings> CheckEach(Compilation compilation, Func<string, bool>? inFile,
        Func<FunctionDef, TypeCheckResult> check)
    {
        var sums = new SumTypeChecker(compilation);
        _ = compilation.NormalizedFunctions; // built once here, not by every worker
        var functions = compilation.FunctionDefinitions
            .Where(f => f.Body != null)
            .Select(f => (Function: f, File: FileOf(compilation, f)))
            .Where(f => inFile == null || inFile(f.File))
            .ToList();
        var ofTypes = sums.SumDeclarations
            .Select(t => (Type: t, Node: compilation.GetAstNode(t)))
            .Select(t => (t.Type, t.Node, File: FileOf(t.Node)))
            .Where(t => inFile == null || inFile(t.File))
            .Select(t => new DeclarationFindings(t.File, sums.CheckDeclaration(t.Type)
                .Select(d => Locate(compilation, d, t.Node, t.Type.Name, null)).ToList()));
        var ofFunctions = OrderedParallel.Map(functions, f => new DeclarationFindings(f.File,
            check(f.Function).Errors.Concat(sums.CheckMatches(f.Function))
                .Select(d => Locate(compilation, d, NodeOf(compilation, f.Function), f.Function.Name, f.Function.OwnerType?.Name)).ToList()));
        return ofTypes.Concat(ofFunctions)
            .Where(f => f.Findings.Count > 0)
            .ToList();
    }

    /// <summary>The file a function is declared in, as the parser recorded it; empty when unknown.</summary>
    public static string FileOf(Compilation compilation, FunctionDef f)
        => FileOf(NodeOf(compilation, f));

    private static string FileOf(AstNode? node)
        => node?.GetRange()?.FilePath.ToString() ?? "";

    /// <summary>The error at the symbol it blames, or at <paramref name="declaration"/>, the node of what was
    /// checked, when that symbol has no node of its own.</summary>
    private static TypeFinding Locate(Compilation compilation, CheckDiagnostic d, AstNode? declaration, string name, string? owner)
    {
        // A type expression compares by value, so its one syntax node is that of some occurrence of the type
        // anywhere in the program (the one resolved last), not of this error: such an error is located at its declaration.
        var node = (d.Origin != null && d.Origin is not TypeExpression ? compilation.GetAstNode(d.Origin) : null) ?? declaration;
        var range = node?.GetRange();
        return new TypeFinding(
            FileOf(node),
            range != null ? range.BeginLineIndex + 1 : 0,
            name,
            owner,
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
