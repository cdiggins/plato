using System.Diagnostics;
using Number = Ara3D.Geometry.Number;
using G = Ara3D.Geometry.Extensions;

namespace Plato.Benchmarks;

public static class Program
{
    delegate Number Kernel(IReadOnlyList<Number> xs, Number bias);
    record Case(string Name, Kernel Run, bool Shared);

    static readonly Case[] Cases =
    [
        new("Shared", G.Shared, true),
        new("FusedShared", G.FusedShared, true),
        new("Builder", G.Builder, false),
        new("Guarded", G.Guarded, false),
        new("FusedBuilder", G.FusedBuilder, false)
    ];

    static Number[] Input(int size, int seed)
    {
        var rng = new System.Random(seed);
        return Enumerable.Range(0, size).Select(_ => new Number(rng.Next(-64, 65) / 64.0)).ToArray();
    }

    static double Verify(Case c, Number[] xs, double bias)
    {
        double a = 0, b = 0, selected = 0;
        foreach (var item in xs)
        {
            var x = item.Value;
            var y = x + bias;
            a += y;
            b += y * y;
            if (x > bias) selected += x * x;
        }
        var expected = c.Shared ? a + b : selected;
        var actual = c.Run(xs, bias).Value;
        if (BitConverter.DoubleToInt64Bits(actual) != BitConverter.DoubleToInt64Bits(expected))
            throw new Exception($"{c.Name} size {xs.Length}: {actual} != {expected}");
        return expected;
    }

    static void Measure(Case c, Number[] xs, int calls, int round)
    {
        var expected = Verify(c, xs, 0.25);
        var sum = 0.0;
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < calls; i++)
            sum += c.Run(xs, 0.25).Value;
        var ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        if (sum != expected * calls) throw new Exception($"Unstable result for {c.Name}");
        if (round >= 0)
            Console.WriteLine(FormattableString.Invariant($"{c.Name},{xs.Length},{round},{calls},{ns},{bytes},{expected}"));
    }

    public static void Main(string[] args)
    {
        var rounds = int.Parse(args[0]);
        var budget = int.Parse(args[1]);
        foreach (var size in new[] { 0, 1, 2, 3, 7, 17, 65, 257, 4096 })
        foreach (var seed in new[] { 7, 93, 10, 12 })
        foreach (var bias in new[] { -2.0, 0.0, 0.1, 0.25, 2.0 })
        foreach (var c in Cases)
            Verify(c, Input(size, seed), bias);

        Console.WriteLine("case,size,round,calls,ns,bytes,result");
        foreach (var size in new[] { 3, 64, 4096 })
        {
            var xs = Input(size, 2026);
            for (var round = -2; round < rounds; round++)
            for (var k = 0; k < Cases.Length; k++)
                Measure(Cases[(k + 2 * (round + 2)) % Cases.Length], xs, Math.Max(32, budget / size), round);
        }
    }
}
