using System.Diagnostics;
using System.Text.Json;
using Number = Ara3D.Geometry.Number;
using G = Ara3D.Geometry.Extensions;

namespace Plato.Benchmarks;

public static class Program
{
    delegate Number Kernel(IReadOnlyList<Number> xs, Number bias);
    record Case(string Name, Kernel Run, Func<double[], double, double> Reference, double Bias = 0.25);

    static double Energy(double[] xs, double b) => xs.Sum(x => (x + b) * (x + b));
    static double Triangle(double[] xs, double b) => xs.Sum(x => x * xs[0] + b + x * xs[1] + b + x * xs[2] + b);
    static double Selected(double[] xs, double b) => xs.Sum(x => x > b ? x * x : 0);
    static double Found(double[] xs, double b) => xs.Any(x => x > b) ? 1 : 0;

    static double Differences(double[] xs, double b)
    {
        var total = 0.0;
        for (var i = 2; i < xs.Length; i++)
        {
            var dx = (xs[i] - xs[i - 1]) - (xs[i - 1] - xs[i - 2]);
            total = total + dx * dx + b;
        }
        return total;
    }

    static readonly Func<Number, Number> Square = x => x.Value * x.Value;
    static readonly Case[] Cases =
    [
        new("Direct", G.Direct, Energy),
        new("Capture", G.Capture, Energy),
        new("Forward", G.Forward, Energy),
        new("Pipeline", G.Pipeline, Energy),
        new("External", (xs, _) => G.ApplySum(xs, Square), (xs, _) => xs.Sum(x => x * x)),
        new("Range3", G.Range3, Triangle),
        new("Explicit3", G.Explicit3, Triangle),
        new("Shared", G.Shared, (xs, b) => xs.Sum(x => x + b) + Energy(xs, b)),
        new("Adjacent", G.Adjacent, Differences),
        new("Gather", G.Gather, (xs, b) => Enumerable.Range(0, xs.Length).Sum(i =>
        {
            var x = xs[i * 17 % xs.Length];
            return x * x + b;
        })),
        new("Invariant", G.Invariant, (xs, b) => xs.Sum(x => x * (xs[0] + xs[^1] + b))),
        new("Guarded", G.Guarded, Selected),
        new("Builder", G.Builder, Selected),
        new("EarlyHit", G.Search, Found, -2),
        new("Miss", G.Search, Found, 2)
    ];

    static Number[] Input(int size, int seed)
    {
        var rng = new System.Random(seed);
        return Enumerable.Range(0, size).Select(_ => new Number(rng.Next(-64, 65) / 64.0)).ToArray();
    }

    static double Verify(Case c, Number[] xs)
    {
        var expected = c.Reference(xs.Select(x => x.Value).ToArray(), c.Bias);
        var actual = c.Run(xs, c.Bias).Value;
        if (BitConverter.DoubleToInt64Bits(actual) != BitConverter.DoubleToInt64Bits(expected))
            throw new Exception($"{c.Name} size {xs.Length}: {actual} != {expected}");
        return expected;
    }

    static void Measure(Case c, Number[] xs, int calls, int round)
    {
        var expected = Verify(c, xs);
        Number bias = c.Bias;
        var sum = 0.0;
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < calls; i++)
            sum += c.Run(xs, bias).Value;
        var ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        if (sum != expected * calls) throw new Exception($"Unstable result for {c.Name}");
        if (round >= 0)
            Console.WriteLine(JsonSerializer.Serialize(new { name = c.Name, size = xs.Length, round, calls, ns, bytes, expected }));
    }

    public static void Main(string[] args)
    {
        var rounds = int.Parse(args[0]);
        var budget = int.Parse(args[1]);
        foreach (var size in new[] { 0, 1, 2, 3, 7, 17, 65, 257 })
        foreach (var seed in new[] { 7, 93 })
        foreach (var c in Cases)
            if (size == 0 || size >= 3 || c.Name is not ("Range3" or "Explicit3"))
                Verify(c, Input(size, seed));

        foreach (var size in new[] { 3, 64, 4096 })
        {
            var xs = Input(size, 2026);
            for (var round = -2; round < rounds; round++)
            for (var k = 0; k < Cases.Length; k++)
            {
                var c = Cases[(k + 7 * (round + 2)) % Cases.Length];
                var calls = Math.Max(32, budget / (c.Name == "EarlyHit" ? 3 : size));
                Measure(c, xs, calls, round);
            }
        }
    }
}
