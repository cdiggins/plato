// Records the elapsed time of consecutive compiler phases for profiling reports.
using System.Collections.Generic;
using System.Diagnostics;

namespace Ara3D.Geometry.Compiler.Utilities
{
    /// <summary>A list of (phase, milliseconds): each <see cref="Mark"/> closes the phase that began at the
    /// previous mark (or at construction). Two timestamp reads per phase, so it stays on in every build.</summary>
    public sealed class PhaseLog
    {
        private long _last = Stopwatch.GetTimestamp();

        public List<(string Name, double Ms)> Entries { get; } = new List<(string Name, double Ms)>();

        public void Mark(string name)
        {
            var now = Stopwatch.GetTimestamp();
            Entries.Add((name, (now - _last) * 1000.0 / Stopwatch.Frequency));
            _last = now;
        }
    }
}
