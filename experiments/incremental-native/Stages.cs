// Named wall-clock times of the steps of one build.
using System.Diagnostics;

namespace Ara3D.Geometry.IncrementalNative;

public sealed class Stages
{
    private readonly List<(string Name, double Milliseconds)> _times = new();

    public double Total => _times.Sum(t => t.Milliseconds);

    public T Time<T>(string name, Func<T> step)
    {
        var clock = Stopwatch.StartNew();
        var result = step();
        _times.Add((name, clock.Elapsed.TotalMilliseconds));
        return result;
    }

    public void Time(string name, Action step)
        => Time(name, () => { step(); return 0; });

    public override string ToString()
        => $"{Total,7:F0} ms  ({string.Join(", ", _times.Select(t => $"{t.Name} {t.Milliseconds:F0}"))})";
}
