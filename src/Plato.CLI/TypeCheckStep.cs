// Stops a command on the type errors of its program, before it writes or runs anything.
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Navigation;

namespace Ara3D.Geometry.CLI;

internal static class TypeCheckStep
{
    /// <summary>Continue in spite of type errors, which are still printed: for a program known to have some.</summary>
    public const string AllowSwitch = "--allow-type-errors";

    /// <summary>Type-checks every body of a completed compilation, the cases of its sum types and matches included
    /// (CHK300 to CHK305), and prints each error to stderr as
    /// "file:line: CHKnnn in Library.Function: message", then one line with the count and the seconds.
    /// False when there is an error and the arguments do not hold <see cref="AllowSwitch"/>. With
    /// <paramref name="beforeWriting"/> the compilation keeps the check for the code writer that follows.</summary>
    public static bool Passes(Compilation compilation, IReadOnlyList<string> args, bool beforeWriting = false)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var findings = beforeWriting ? TypeFindings.CheckBeforeWriting(compilation) : TypeFindings.Check(compilation);
        var errors = findings.Select(e => e.ToString()).Distinct().ToList();
        foreach (var error in errors)
            Console.Error.WriteLine(error);
        var summary = $"Type check: {errors.Count} error(s) ({timer.Elapsed.TotalSeconds:F1}s)";
        if (errors.Count == 0)
        {
            Console.WriteLine(summary);
            return true;
        }
        var allowed = args.Contains(AllowSwitch);
        Console.Error.WriteLine(summary + (allowed ? $"; continuing, {AllowSwitch} was given" : "; stopped"));
        return allowed;
    }
}
