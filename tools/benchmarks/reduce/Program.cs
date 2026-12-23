using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Ara3D.Geometry;

namespace Plato.Benchmarks;

// Compare the runtime path used when the C# writer leaves a call to Reduce.
public static class Program
{
    delegate Number Fold(IReadOnlyList<Number> xs, Number seed, Func<Number, Number, Number> step);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static TAcc Original<T, TAcc>(IReadOnlyList<T> xs, TAcc acc, Func<TAcc, T, TAcc> f)
    {
        for (var i = 0; i < xs.Count; i++)
            acc = f(acc, xs[i]);
        return acc;
    }

    static void Measure(Fold fold, IReadOnlyList<Number> xs, string storage, int round)
    {
        Number bias = 0.25;
        Func<Number, Number, Number> step = (s, x) => s + (x + bias) * (x + bias);
        var calls = Math.Max(64, 262144 / Math.Max(1, xs.Count));
        var expected = 1.0;
        foreach (var x in xs)
        {
            var shifted = x.Value + bias.Value;
            expected += shifted * shifted;
        }

        var sum = 0.0;
        var used = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < calls; i++)
            sum += fold(xs, 1.0, step).Value;
        var elapsed = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        used = GC.GetAllocatedBytesForCurrentThread() - used;
        if (sum != expected * calls)
            throw new InvalidOperationException("Unexpected fold result");
        if (round >= 0)
            Console.WriteLine($"{storage},{xs.Count},{fold.Method.Name},{round},{calls},{elapsed/calls:F3},{used/(double)calls:F3},{sum:R}");
    }

    static void Compare(IReadOnlyList<Number> xs, string storage)
    {
        Fold[] folds = [Original, ArrayIntrinsics.Reduce];
        for (var round = -2; round < 12; round++)
        {
            Measure(folds[round & 1], xs, storage, round);
            Measure(folds[1 - (round & 1)], xs, storage, round);
        }
    }

    public static void Main()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine("storage,size,method,round,calls,ns,bytes,checksum");
        foreach (var n in new[] { 0, 3, 64, 4096 })
        {
            var rng = new System.Random(2026);
            var xs = Enumerable.Range(0, n).Select(_ => new Number(rng.Next(-64, 65) / 64.0)).ToArray();
            Compare(xs, "array");
            Compare(System.Array.AsReadOnly(xs), "wrapper");
        }
    }
}
