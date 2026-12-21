// Runs the facts verb: index the roots, compute the facts, write the directory, summarize.
using System.Diagnostics;
using Ara3D.Utils;

namespace Ara3D.Geometry.Navigation;

/// <summary>The work behind <c>Plato.Navigation.CLI facts</c>, kept out of the CLI so tests and other
/// hosts can call it.</summary>
public static class FactsExport
{
    /// <summary>A root argument is <c>label=path</c> or just <c>path</c> (label = last path segment).
    /// The path is made absolute.</summary>
    public static FactsRoot ParseRoot(string argument)
    {
        var eq = argument.IndexOf('=');
        var labelled = eq > 0 && argument[..eq].IndexOfAny(new[] { '/', '\\', ':' }) < 0;
        var path = Path.GetFullPath(labelled ? argument[(eq + 1)..] : argument);
        var label = labelled ? argument[..eq] : Path.GetFileName(path.TrimEnd('/', '\\'));
        return new FactsRoot(label, path);
    }

    /// <summary>The commit of the git checkout containing <paramref name="directory"/>, or "" when git
    /// is missing or the folder is not a checkout.</summary>
    public static string GitCommit(string directory)
    {
        try
        {
            var start = new ProcessStartInfo("git", $"-C \"{directory}\" rev-parse HEAD")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            return process.ExitCode == 0 ? output : "";
        }
        catch (Exception)
        {
            return "";
        }
    }

    /// <summary>What a facts build produced, for a caller that formats its own answer.</summary>
    public sealed record FactsBuild(Facts Facts, string Commit, double Seconds, double ParseSeconds, double BindSeconds);

    /// <summary>Indexes the roots, computes the facts and writes the directory. The one build behind both the
    /// CLI verb and the MCP tool.</summary>
    public static FactsBuild Build(IReadOnlyList<string> rootArguments, string outDirectory, string? platoCommit,
        string? consumerCommit, IReadOnlyList<IFactContributor>? contributors = null)
    {
        var timer = Stopwatch.StartNew();
        var roots = rootArguments.Select(ParseRoot).ToList();
        var stdlib = roots.FirstOrDefault(r => r.Label == "stdlib") ?? roots[0];
        var commit = platoCommit ?? GitCommit(stdlib.Path);

        var snapshot = SourceSnapshot.FromDirectories(roots.Select(r => new DirectoryPath(r.Path)).ToList());
        var bound = BoundSnapshot.Create(snapshot);
        var index = NavigationIndex.Build(bound);
        var facts = FactsBuilder.Build(bound, index, roots, new FactsBuildInfo(commit, consumerCommit ?? ""), contributors);
        facts.Save(outDirectory);
        return new FactsBuild(facts, commit, timer.Elapsed.TotalSeconds, bound.ParseTime.TotalSeconds, bound.BindTime.TotalSeconds);
    }

    public static int Run(IReadOnlyList<string> rootArguments, string outDirectory, string? platoCommit,
        string? consumerCommit, TextWriter output, IReadOnlyList<IFactContributor>? contributors = null)
    {
        var build = Build(rootArguments, outDirectory, platoCommit, consumerCommit, contributors);
        var facts = build.Facts;
        var commit = build.Commit;
        var notBound = facts.Files.Where(f => !f.IsBound).ToList();
        output.WriteLine($"files          : {facts.Files.Count} ({facts.Files.Count - notBound.Count} bound, {notBound.Count} not bound)");
        foreach (var (name, count) in facts.Header.Counts)
            output.WriteLine($"  {name,-14}: {count}");
        foreach (var f in notBound.Take(10))
            output.WriteLine($"  not bound    : {f.Root}/{f.Path}: {f.Diagnostic}");
        if (notBound.Count > 10)
            output.WriteLine($"  ... and {notBound.Count - 10} more (see files.jsonl)");
        output.WriteLine($"plato commit   : {(commit == "" ? "(unknown)" : commit[..Math.Min(12, commit.Length)])}");
        output.WriteLine($"seconds        : {build.Seconds:F1} (parse {build.ParseSeconds:F1}, bind {build.BindSeconds:F1})");
        output.WriteLine($"written to     : {outDirectory}");
        return 0;
    }
}
