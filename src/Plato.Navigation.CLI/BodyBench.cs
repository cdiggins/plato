// Times warm law runs through a script of edits and compares body-only updates with whole compiles.
using System.Diagnostics;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;

namespace Ara3D.Geometry.Navigation.CLI;

/// <summary>
/// <c>bodybench</c> (TKT-1273): runs the laws of a filter cold and unchanged, then after each step of
/// an edit script, and prints where each run's time went. With <c>--incremental</c> the runner has
/// <see cref="WarmLawRunner.IncrementalBodies"/> on. With <c>--compare</c> a second runner with the
/// switch off follows the same files, and after every step the two are compared on verdicts and on
/// <see cref="ProgramText"/>; any difference is printed and the exit code is 2.
///
/// The script has one edit per line, tab-separated: <c>label, file, old text, new text</c> (the
/// first occurrence of the old text is replaced; <c>\n</c> and <c>\t</c> are escapes). Consecutive
/// lines with one label are one step. A line <c>label, @restore</c> puts every edited file back.
/// Every file is restored at the end; point the script at a copy of the library all the same.
/// </summary>
internal static class BodyBench
{
    private sealed record Edit(string Label, string? File, string Old, string New);

    public static int Run(IReadOnlyList<string> args, IReadOnlyList<DirectoryPath> roots, Func<string, string?> option, Func<string, IReadOnlyList<string>> options)
    {
        var script = option("--edits");
        var filter = option("--filter");
        var profile = Ara3D.Geometry.Compiler.Types.NumberProfile.TryParse(option("--profile") ?? "cpu64");
        if (script == null || !File.Exists(script) || filter == null || profile == null)
        {
            Console.Error.WriteLine("bodybench needs --edits <script>, --filter <laws> and a known --profile");
            return 1;
        }
        var steps = File.ReadAllLines(script).Where(l => l.Trim().Length > 0 && !l.StartsWith("#")).Select(Parse).ToList();
        var request = new LawRunRequest
        {
            Folders = roots.Select(r => r.Value).ToList(),
            Recursive = args.Contains("--recursive"),
            Exclude = options("--exclude"),
            Profile = profile,
            TypeCheck = args.Contains("--types") ? TypeCheckScope.ChangedFiles : TypeCheckScope.None,
            Options = new LawRunOptions { Filters = LawSelection.SplitList(filter) },
        };
        var runner = new WarmLawRunner { IncrementalBodies = args.Contains("--incremental") };
        var whole = args.Contains("--compare") ? new WarmLawRunner { IncrementalBodies = false } : null;
        var originals = new Dictionary<string, string>();
        var differences = 0;

        void Step(string label)
        {
            var timer = Stopwatch.StartNew();
            var o = runner.Run(request);
            var total = timer.Elapsed;
            Console.WriteLine($"{label,-34}: {Ms(total),6} ms  read {Ms(o.ReadTime)}, parse {Ms(o.ParseTime)} ({o.FilesParsed} files), "
                              + $"{(o.BodiesReplaced > 0 ? $"replace {o.BodiesReplaced} bodies" : "compile")} {Ms(o.CompileTime)}, types {Ms(o.TypeCheckTime)}, "
                              + $"laws {Ms(o.LawTime)} (elaboration {Ms(o.ElaborationTime)}); {Summary(o)}"
                              + (o.RebuildReason == null ? "" : $"; whole compile: {o.RebuildReason}"));
            if (whole == null)
                return;
            var reference = whole.Run(request);
            var verdicts = FirstDifference(Verdicts(o), Verdicts(reference));
            var text = reference.Compiled ? FirstDifference(runner.StateText(request), whole.StateText(request)) : null;
            Console.WriteLine($"{"",-34}  against a whole compile: verdicts {(verdicts == null ? "same" : "DIFFERENT")}, program text {(text == null ? "same" : "DIFFERENT")}");
            foreach (var d in new[] { verdicts, text }.Where(d => d != null))
            {
                differences++;
                Console.WriteLine($"    {d}");
            }
        }

        try
        {
            Step("cold");
            Step("unchanged");
            for (var i = 0; i < steps.Count;)
            {
                var label = steps[i].Label;
                for (; i < steps.Count && steps[i].Label == label; i++)
                    Apply(steps[i], originals);
                Step(label);
            }
        }
        finally
        {
            foreach (var (file, text) in originals)
                File.WriteAllText(file, text);
        }
        return differences == 0 ? 0 : 2;
    }

    private static Edit Parse(string line)
    {
        var parts = line.Split('\t');
        if (parts.Length == 2 && parts[1] == "@restore")
            return new Edit(parts[0], null, "", "");
        if (parts.Length != 4)
            throw new FormatException($"an edit is label<TAB>file<TAB>old<TAB>new: {line}");
        return new Edit(parts[0], parts[1], Unescape(parts[2]), Unescape(parts[3]));
    }

    private static string Unescape(string s)
        => s.Replace("\\n", "\n").Replace("\\t", "\t");

    private static void Apply(Edit edit, Dictionary<string, string> originals)
    {
        if (edit.File == null)
        {
            foreach (var (file, original) in originals)
                File.WriteAllText(file, original);
            return;
        }
        var text = File.ReadAllText(edit.File);
        originals.TryAdd(edit.File, text);
        var at = text.IndexOf(edit.Old, StringComparison.Ordinal);
        if (at < 0)
            throw new InvalidOperationException($"{edit.Label}: {edit.File} does not contain: {edit.Old}");
        File.WriteAllText(edit.File, text[..at] + edit.New + text[(at + edit.Old.Length)..]);
    }

    private static string Ms(TimeSpan t)
        => t.TotalMilliseconds.ToString("F0");

    private static string Summary(LawRunOutcome o)
        => o.Compiled
            ? string.Join(", ", o.Results.GroupBy(r => r.Status).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key.ToString().ToLowerInvariant()}"))
              + (o.TypeErrors == null ? "" : $", {o.TypeErrors.Count} type errors")
            : "errors: " + string.Join("; ", o.Errors.Take(2));

    private static IReadOnlyList<string> Verdicts(LawRunOutcome o)
        => o.Errors.Select(e => "error: " + e)
            .Concat(o.Results.Select(r => $"{r.Name} {r.Status} trials={r.Trials} {r.Message}"))
            .Concat((o.TypeErrors ?? Array.Empty<TypeFinding>()).Select(t => "type: " + t))
            .ToList();

    private static string? FirstDifference(IReadOnlyList<string>? a, IReadOnlyList<string>? b)
    {
        if (a == null || b == null)
            return a == null && b == null ? null : "one side has no state";
        for (var i = 0; i < Math.Min(a.Count, b.Count); i++)
            if (a[i] != b[i])
                return $"line {i + 1} of {a.Count}/{b.Count}:\n      here : {Around(a[i], b[i])}\n      whole: {Around(b[i], a[i])}";
        return a.Count == b.Count ? null : $"{a.Count} lines here, {b.Count} in a whole compile";
    }

    private static string Around(string s, string other)
    {
        var at = 0;
        while (at < s.Length && at < other.Length && s[at] == other[at])
            at++;
        var from = Math.Max(0, at - 120);
        return (from > 0 ? "..." : "") + s.Substring(from, Math.Min(s.Length - from, 320));
    }
}
