// Lists every detector in one place and runs a chosen set of them.
namespace Ara3D.Geometry.Navigation;

/// <summary>The one list of detectors. Adding a detector is one line in <see cref="All"/>.</summary>
public static class DetectorRegistry
{
    public static IReadOnlyList<IDetector> All { get; } = new IDetector[]
    {
        new ExampleDetector(),
        new MovableDetector(),
        new TwinsDetector(),
        new FamiliesDetector(),
        new ParameterGroups(),
        new DuplicatesDetector(),
        new ShadowsDetector(),
        new TinyDetector(),
    };

    public static IDetector? Find(string code)
        => All.FirstOrDefault(d => string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Runs the detectors with these codes (all of them when <paramref name="codes"/> is empty)
    /// and returns their findings in detector order. An unknown code throws, naming the known ones.</summary>
    public static IReadOnlyList<Finding> Run(Facts facts, DetectorOptions options, IReadOnlyCollection<string> codes)
    {
        var chosen = codes.Count == 0
            ? All
            : codes.Select(c => Find(c) ?? throw new ArgumentException(
                $"Unknown detector '{c}'. Known: {string.Join(", ", All.Select(d => d.Code))}")).ToList();
        return chosen.SelectMany(d => d.Run(facts, options)).ToList();
    }
}
