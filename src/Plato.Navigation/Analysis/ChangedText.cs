// Finds which parts of source files differ from a git revision.
using System.Diagnostics;
using System.Text.RegularExpressions;
using Ara3D.Utils;

namespace Ara3D.Geometry.Navigation;

/// <summary>Parts of files that changed, as character ranges, so that a check can judge new code and leave old code
/// alone. The ranges follow the text when edits are applied (<see cref="After"/>).</summary>
public sealed class ChangedText
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<(int Begin, int End)>> _ranges;

    private ChangedText(IReadOnlyDictionary<string, IReadOnlyList<(int Begin, int End)>> ranges) => _ranges = ranges;

    /// <summary>Reads a unified diff made with no context lines. <paramref name="textOf"/> gives the current text of a
    /// path the diff names. Files in <paramref name="added"/> are changed from end to end.</summary>
    public static ChangedText FromDiff(string diff, IEnumerable<string> added, Func<string, string> textOf)
    {
        var ranges = added.ToDictionary(Key, f => (IReadOnlyList<(int, int)>)new[] { (0, textOf(f).Length) });
        foreach (var section in Regex.Split(diff.Replace("\r\n", "\n"), "^(?=\\+\\+\\+ b/)", RegexOptions.Multiline).Skip(1))
        {
            var file = section[6..section.IndexOf('\n')].TrimEnd('\t');
            var starts = LineStarts(textOf(file));
            ranges[Key(file)] = Regex.Matches(section, @"^@@ -\S+ \+(\d+)(?:,(\d+))? @@", RegexOptions.Multiline)
                .Select(m => (First: int.Parse(m.Groups[1].Value) - 1, Count: m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 1))
                .Where(h => h.Count > 0)
                .Select(h => (starts[h.First], starts[Math.Min(h.First + h.Count, starts.Count - 1)])).ToList();
        }
        return new(ranges);
    }

    /// <summary>The .plato text below some folders that differs from <paramref name="revision"/>, files git does not
    /// track included. Throws <see cref="IOException"/> when git fails.</summary>
    public static ChangedText Since(string revision, IReadOnlyList<DirectoryPath> folders)
    {
        var parts = folders.AsParallel().Select(folder =>
        {
            var directory = Path.GetFullPath(folder.Value);
            var diff = Task.Run(() => Git(directory, "diff", "-U0", "--relative", "--no-color", "--no-ext-diff", "--no-renames",
                "--src-prefix=a/", "--dst-prefix=b/", "--diff-filter=AM", revision, "--", "*.plato"));
            var added = Git(directory, "ls-files", "--others", "--exclude-standard", "--", "*.plato")
                .Split('\n', StringSplitOptions.RemoveEmptyEntries);
            return FromDiff(diff.Result, added, f => File.ReadAllText(Path.Combine(directory, f)))._ranges
                .Select(r => (File: Key(Path.Combine(directory, r.Key)), r.Value));
        }).ToList();
        return new(parts.SelectMany(p => p).GroupBy(p => p.File).ToDictionary(g => g.Key, g => g.First().Value));
    }

    public bool Includes(string file) => _ranges.TryGetValue(Key(file), out var ranges) && ranges.Count > 0;

    public bool Touches(SimplifyEdit edit)
        => _ranges.TryGetValue(Key(edit.File), out var ranges) && ranges.Any(r => edit.Begin < r.End && edit.End > r.Begin);

    /// <summary>The same parts after edits to one file. Text an edit writes over a changed part is changed too.</summary>
    public ChangedText After(string file, IReadOnlyList<SimplifyEdit> edits)
    {
        if (!_ranges.TryGetValue(Key(file), out var ranges))
            return this;
        int Moved(int at, bool isEnd)
        {
            var shift = 0;
            foreach (var e in edits)
            {
                if (e.End <= at)
                    shift += e.After.Length - (e.End - e.Begin);
                else if (e.Begin < at)
                    return edits.Where(x => x.End <= e.Begin).Sum(x => x.After.Length - (x.End - x.Begin))
                        + e.Begin + (isEnd ? e.After.Length : 0);
            }
            return at + shift;
        }
        return new(new Dictionary<string, IReadOnlyList<(int Begin, int End)>>(_ranges)
        {
            [Key(file)] = ranges.Select(r => (Moved(r.Begin, false), Moved(r.End, true))).ToList()
        });
    }

    private static string Key(string path) => path.Replace('\\', '/').ToLowerInvariant();

    /// <summary>The offset of each line, and the end of the text.</summary>
    private static List<int> LineStarts(string text)
        => text.Select((c, i) => (c, i)).Where(x => x.c == '\n').Select(x => x.i + 1).Prepend(0).Append(text.Length).ToList();

    private static string Git(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in new[] { "-c", "core.quotepath=off", "-C", directory }.Concat(arguments))
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("git did not start");
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? output : throw new IOException($"git {arguments[0]} failed in {directory}: {error.Result.Trim()}");
    }
}
