// Proposes, applies or enforces the simplifier's edits from the command line.
using System.IO.Enumeration;
using Ara3D.Utils;

namespace Ara3D.Geometry.Navigation.CLI;

/// <summary>`simplify`: preview by default; `--write` applies every edit, repeating until none is left; `--check`
/// exits 1 when more than `--ceiling` edits remain, so a gate can hold new code to the rules. The roots supply the
/// vocabulary; the paths and `--changed` choose what is judged. Reports never fail a check.</summary>
public static class SimplifyVerb
{
    public const string Usage = """
          simplify [path ...] [--code C,...] [--changed[=REV]] [--write] [--check [--ceiling N]] [--exclude NAME,...]
                                         propose (or apply) edits that say the same with less; paths limit it to
                                         files and folders, --changed to text that differs from REV (HEAD);
                                         --check exits 1 when more than N (0) edits are left; --exclude skips
                                         file names, with * as a wildcard
          simplify ... --detail summary|auto|full [--top N] [--budget CHARS] [--style]
                                         the same proposals as a budgeted findings report (--style adds the STY checks)
        """;

    private static readonly string[] WithValue = { "--root", "--code", "--ceiling", "--exclude", "--detail", "--top", "--budget" };
    private static readonly string[] Alone = { "--write", "--check", "--style", "--changed" };

    public static int Run(IReadOnlyList<string> args, IReadOnlyList<DirectoryPath> roots, TextWriter output)
    {
        var (options, paths) = Parse(args.Skip(1).ToList());
        var codes = options.GetValueOrDefault("--code")?.Split(',') ?? Array.Empty<string>();
        if (codes.FirstOrDefault(c => !Simplifier.Codes.Contains(c, StringComparer.OrdinalIgnoreCase) && !c.StartsWith("STY", StringComparison.OrdinalIgnoreCase)) is { } unknown)
            throw new ArgumentException($"unknown code {unknown}; the codes are {string.Join(", ", Simplifier.Codes)}");
        var ceiling = int.Parse(options.GetValueOrDefault("--ceiling") ?? "0");
        var scope = paths.Select(Path.GetFullPath).ToList();
        if (scope.FirstOrDefault(p => !File.Exists(p) && !Directory.Exists(p)) is { } missing)
            throw new ArgumentException($"no such file or folder: {missing}");

        var excluded = options.GetValueOrDefault("--exclude")?.Split(',') ?? Array.Empty<string>();
        IReadOnlyList<ParsedFile> Read() => new ParseCache().ParseAll(SourceSnapshot.FromDirectories(roots).Files
            .Where(f => !excluded.Any(x => FileSystemName.MatchesSimpleExpression(x, Path.GetFileName(f.Path)))).ToList());

        var parsed = Read();
        var changed = options.TryGetValue("--changed", out var revision)
            ? ChangedText.Since(revision ?? "HEAD", roots.Where(r => scope.Count == 0 || scope.Any(p => Within(p, r) || Within(r, p))).ToList())
            : null;
        // Failing is safer than passing: a file that does not parse has no findings.
        if (parsed.FirstOrDefault(f => !f.Parsed && InScope(scope, f.File.Path) && changed?.Includes(f.File.Path) != false) is { } broken)
            throw new ArgumentException($"{broken.File.Path} does not parse: {broken.ParseErrors.FirstOrDefault()}");
        bool HasCode(string code) => codes.Count(c => c.Equals(code, StringComparison.OrdinalIgnoreCase)) > 0 || codes.Length == 0;
        bool Wanted(SimplifyEdit e) => HasCode(e.Code) && InScope(scope, e.File) && changed?.Touches(e) != false;

        var applied = 0;
        if (options.ContainsKey("--write"))
        {
            var original = parsed.ToDictionary(f => f.File.Path.ToString()!, f => f.File.Text);
            var texts = Simplifier.Fix(parsed, (e, _) => Wanted(e), (file, edits) =>
            {
                applied += edits.Count;
                changed = changed?.After(file, edits);
            });
            foreach (var (file, text) in texts)
                Write(file, original[file], text);
            parsed = Read();
        }

        var left = Simplifier.Check(parsed).Where(Wanted).ToList();
        if (Report(options) is { } report)
        {
            var labelled = AnalysisFindings.RootsOf(roots.Select(r => r.Value));
            var style = options.ContainsKey("--style")
                ? StyleChecker.Check(parsed).Where(f => HasCode(f.Code) && InScope(scope, f.File)).ToFindings(labelled)
                : Array.Empty<Finding>();
            output.WriteLine(BudgetedReport.Build(left.ToFindings(labelled).Concat(style).ToList(), report).ToText());
        }
        else
            foreach (var e in left)
                output.WriteLine(e.Applicable
                    ? $"{e.File}:{e.Line}:{e.Column}\t{e.Code}\t{OneLine(e.Before)}\t=>\t{OneLine(e.After)}"
                    : $"{e.File}:{e.Line}:{e.Column}\t{e.Code}\t{OneLine(e.Before)}\treport\t{e.Message}");

        var edits = left.Count(e => e.Applicable);
        output.WriteLine($"{edits} edit(s) and {left.Count - edits} report(s) in {left.Select(e => e.File).Distinct().Count()} file(s)"
            + (options.ContainsKey("--write") ? $" after applying {applied} edit(s)" : ", preview only (--write applies the edits; reports are never applied)"));
        if (!options.ContainsKey("--check"))
            return 0;
        output.WriteLine(edits > ceiling
            ? $"FAIL: {edits} edit(s), {ceiling} allowed. Run the same command with --write in place of --check to apply them."
            : $"PASS: {edits} edit(s), {ceiling} allowed.");
        return edits > ceiling ? 1 : 0;
    }

    /// <summary>Options with their values (null for one that takes none), and the paths. An unknown option is an
    /// error, so that a misspelled `--check` cannot pass.</summary>
    private static (IReadOnlyDictionary<string, string?> Options, IReadOnlyList<string> Paths) Parse(IReadOnlyList<string> args)
    {
        var options = new Dictionary<string, string?>();
        var paths = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            var name = args[i].Split('=', 2)[0];
            if (!args[i].StartsWith("--"))
                paths.Add(args[i]);
            else if (name == "--changed" && args[i].Contains('='))
                options[name] = args[i].Split('=', 2)[1];
            else if (Alone.Contains(args[i]))
                options[args[i]] = null;
            else if (WithValue.Contains(args[i]) && i + 1 < args.Count)
                options[args[i]] = args[++i];
            else
                throw new ArgumentException($"unknown option or missing value: {args[i]}");
        }
        return (options, paths);
    }

    /// <summary>A budgeted report is asked for by any of --detail, --top, --budget or --style; otherwise null.</summary>
    private static ReportOptions? Report(IReadOnlyDictionary<string, string?> options)
        => new[] { "--detail", "--top", "--budget", "--style" }.Any(options.ContainsKey)
            ? new ReportOptions(ReportOptions.ParseDetail(options.GetValueOrDefault("--detail")),
                int.Parse(options.GetValueOrDefault("--budget") ?? "12000"), int.Parse(options.GetValueOrDefault("--top") ?? "50"))
            : null;

    /// <summary>Writes a file unless it changed since it was read, so another writer's work is never lost.</summary>
    private static void Write(string file, string original, string text)
    {
        if (File.ReadAllText(file) != original)
            throw new IOException($"{file} changed while it was being simplified; nothing was written to it");
        File.WriteAllText(file, text);
    }

    private static bool InScope(IReadOnlyList<string> scope, string file) => scope.Count == 0 || scope.Any(p => Within(file, p));

    private static bool Within(string path, string folder)
        => (Path.GetFullPath(path).Replace('\\', '/') + "/")
            .StartsWith(Path.GetFullPath(folder).Replace('\\', '/').TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);

    private static string OneLine(string text)
        => string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
