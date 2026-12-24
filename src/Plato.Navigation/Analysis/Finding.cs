// Defines the one finding record every detector returns, with its stable key and JSON-lines files.
using System.Security.Cryptography;
using System.Text;

namespace Ara3D.Geometry.Navigation;

/// <summary>Where a finding points: root label, file path relative to the root, 1-based line.</summary>
public sealed record FindingSite(string Root, string File, int Line)
{
    public override string ToString() => $"{Root}/{File}:{Line}";
}

/// <summary>One result of one detector. <see cref="Key"/> is a short hash of the detector code and the
/// sorted <see cref="Subjects"/> (qualified names, never ids), so it survives re-indexing and lets two
/// runs be compared. <see cref="Evidence"/> holds named integer counts in a fixed order; there is no
/// free-form prose beyond <see cref="Message"/>, one line.</summary>
public sealed record Finding(string Code, string Key, IReadOnlyList<int> SubjectIds, IReadOnlyList<string> Subjects,
    double Score, IReadOnlyDictionary<string, int> Evidence, IReadOnlyList<FindingSite> Sites, string Message)
{
    /// <summary>The first twelve hex digits of SHA-256 over the code and the ordinally sorted subjects.</summary>
    public static string KeyOf(string code, IEnumerable<string> subjects)
    {
        var text = code + "\n" + string.Join("\n", subjects.OrderBy(s => s, StringComparer.Ordinal));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12].ToLowerInvariant();
    }

    /// <summary>The usual way a detector builds a finding: subjects are definition ids (their names
    /// come from <see cref="Facts.QualifiedName"/>), and sites default to the subjects' declarations.</summary>
    public static Finding Create(Facts facts, string code, IReadOnlyList<int> subjectIds, double score, string message,
        IEnumerable<KeyValuePair<string, int>>? evidence = null, IEnumerable<FindingSite>? sites = null)
    {
        var names = subjectIds.Select(facts.QualifiedName).ToList();
        return new Finding(code, KeyOf(code, names), subjectIds, names, score,
            new Dictionary<string, int>(evidence ?? Enumerable.Empty<KeyValuePair<string, int>>()),
            (sites ?? subjectIds.Select(facts.SiteOf).OfType<FindingSite>()).ToList(),
            OneLine(message));
    }

    /// <summary>Evidence from pairs, keeping the order given: <c>Finding.Counts(("uses", 3), ("files", 2))</c>.</summary>
    public static IEnumerable<KeyValuePair<string, int>> Counts(params (string Name, int Count)[] pairs)
        => pairs.Select(p => new KeyValuePair<string, int>(p.Name, p.Count));

    private static string OneLine(string text) => text.Replace('\r', ' ').Replace('\n', ' ');
}

/// <summary>Reads and writes findings as JSON lines, one finding per line.</summary>
public static class FindingFiles
{
    public static void Write(string path, IEnumerable<Finding> findings) => JsonLines.Write(path, findings);

    public static IReadOnlyList<Finding> Read(string path) => JsonLines.Read<Finding>(path).ToList();
}
