// Defines the detector contract: a small analysis from facts to findings.
using System.Globalization;

namespace Ara3D.Geometry.Navigation;

/// <summary>Which roots are "ours" and which are the standard library, plus a bag of per-detector
/// thresholds (<c>--opt key=value</c> on the command line). Root labels are those of the facts header.</summary>
public sealed record DetectorOptions(
    IReadOnlyCollection<string> ConsumerRoots,
    IReadOnlyCollection<string> StdlibRoots,
    IReadOnlyDictionary<string, string> Settings)
{
    public static DetectorOptions Empty { get; } = new(Array.Empty<string>(), Array.Empty<string>(),
        new Dictionary<string, string>());

    /// <summary>Roots given explicitly, else every root labelled "stdlib" is the standard library and
    /// the rest are the consumer's.</summary>
    public static DetectorOptions For(FactsHeader header, IReadOnlyCollection<string>? consumer,
        IReadOnlyCollection<string>? stdlib, IReadOnlyDictionary<string, string>? settings = null)
    {
        var labels = header.Roots.Select(r => r.Label).ToList();
        foreach (var label in (consumer ?? Array.Empty<string>()).Concat(stdlib ?? Array.Empty<string>()))
            if (!labels.Contains(label))
                throw new ArgumentException($"Unknown root label '{label}'. Known: {string.Join(", ", labels)}");
        var std = stdlib is { Count: > 0 } ? stdlib : labels.Where(l => l == "stdlib").ToList();
        var own = consumer is { Count: > 0 } ? consumer : labels.Where(l => !std.Contains(l)).ToList();
        return new DetectorOptions(own, std, settings ?? new Dictionary<string, string>());
    }

    public bool IsConsumer(string root) => ConsumerRoots.Contains(root);
    public bool IsStdlib(string root) => StdlibRoots.Contains(root);

    public int Int(string key, int fallback)
        => Settings.TryGetValue(key, out var v) && int.TryParse(v, out var n) ? n : fallback;

    public double Number(string key, double fallback)
        => Settings.TryGetValue(key, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
            ? n
            : fallback;

    public string Text(string key, string fallback) => Settings.TryGetValue(key, out var v) ? v : fallback;
}

/// <summary>One analysis. It reads <see cref="Facts"/> only (no source text, no AST), is a pure function
/// of its inputs, and returns findings with a score where higher means more worth a person's time.
/// Register it in <see cref="DetectorRegistry"/>.</summary>
public interface IDetector
{
    /// <summary>Short upper-case code, unique in the registry; it is the first part of every finding key.</summary>
    string Code { get; }

    /// <summary>One line: what the detector looks for.</summary>
    string Description { get; }

    IEnumerable<Finding> Run(Facts facts, DetectorOptions options);
}
