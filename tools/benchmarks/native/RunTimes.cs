// Times calls of the same function in several native libraries.
using System.Diagnostics;
using Ara3D.Geometry.FlatIr.Lowering;
using Ara3D.Geometry.Interpreter;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>Nanoseconds for one call: the median of several rounds, and the fastest and slowest.</summary>
public sealed record CallTime(string Library, string Function, double Median, double Fastest, double Slowest);

/// <summary>One timed function and the argument lists that each round goes through.</summary>
public sealed record Workload(FlatEntry Entry, IReadOnlyList<object[]> Arguments);

public static class RunTimes
{
    // Rounds alternate between the libraries, so that a busy moment of the machine falls on all of them.
    private const int Rounds = 15;
    private static readonly TimeSpan Round = TimeSpan.FromMilliseconds(40);

    /// <summary>Times each workload in each library. All libraries have an entry of the workload's name.</summary>
    public static IReadOnlyList<CallTime> Measure(IReadOnlyList<Workload> workloads, IReadOnlyList<(string Name, NativeProgram Program)> libraries)
    {
        var result = new List<CallTime>();
        foreach (var workload in workloads)
        {
            using var memory = new HostMemory();
            var arguments = workload.Arguments.Select(a => memory.Arguments(workload.Entry.Arguments, a)).ToArray();
            nint output;
            unsafe { output = (nint)memory.Take(workload.Entry.Result.Size); }
            var functions = libraries.Select(l => l.Program.Find(workload.Entry.Name)).ToArray();

            double Pass(int library, int passes)
            {
                var timer = Stopwatch.StartNew();
                for (var n = 0; n < passes; n++)
                    foreach (var a in arguments)
                        libraries[library].Program.Call(functions[library], a, output);
                return timer.Elapsed.TotalNanoseconds / ((double)passes * arguments.Length);
            }

            var times = libraries.Select(_ => new double[Rounds]).ToArray();
            var passes = libraries.Select((_, l) => (int)Math.Max(1, Round.TotalNanoseconds / (arguments.Length * Math.Min(Pass(l, 1), Pass(l, 3))))).ToArray();
            for (var round = 0; round < Rounds; round++)
                for (var l = 0; l < libraries.Count; l++)
                {
                    var library = (l + round) % libraries.Count;
                    times[library][round] = Pass(library, passes[library]);
                }
            for (var l = 0; l < libraries.Count; l++)
            {
                Array.Sort(times[l]);
                result.Add(new(libraries[l].Name, workload.Entry.Name, times[l][Rounds / 2], times[l][0], times[l][^1]));
            }
        }
        return result;
    }
}
