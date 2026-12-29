// Checks a program against its module declarations when a command asks for it, and prints the warnings.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Modules;

namespace Ara3D.Geometry.CLI;

internal static class ModuleCheckStep
{
    /// <summary>Check the <c>module</c> declarations of the input folders. Without it they are read and ignored.</summary>
    public const string Switch = "--check-modules";

    public static bool IsAsked(IReadOnlyList<string> args)
        => args.Contains(Switch);

    /// <summary>Prints each warning to stderr as "file:line: warning MODnnn: message", then a line with the counts and the
    /// seconds to stdout. Never stops the command. Does nothing without <see cref="Switch"/>.</summary>
    public static void Report(Compilation compilation, IReadOnlyList<Document> documents, IReadOnlyList<string> args)
    {
        if (!IsAsked(args))
            return;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var modules = new ModuleGraph(documents.Select(d => d.Module).OfType<ModuleDeclaration>());
        var result = ModuleChecker.Check(compilation, modules);
        foreach (var finding in result.Findings)
            Console.Error.WriteLine(finding);
        var byCode = result.Findings.GroupBy(f => f.Code).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} x{g.Count()}");
        Console.WriteLine($"Module check: {modules.Count} module(s), {result.Findings.Count} warning(s)"
            + (result.Findings.Count > 0 ? $" ({string.Join(", ", byCode)})" : "")
            + $", {result.ExemptUses} use(s) exempt as interface implementations, {result.Unsettled} call(s) unsettled ({timer.Elapsed.TotalSeconds:F1}s)");
    }

    /// <summary>Prints what is wrong with the module declarations that did not parse.</summary>
    public static void ReportSyntaxErrors(IReadOnlyList<Document> documents)
    {
        foreach (var error in documents.Select(d => d.ModuleError).OfType<string>())
            Console.Error.WriteLine(error);
    }
}
