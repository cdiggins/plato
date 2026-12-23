using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Ara3D.Geometry;
using G = Ara3D.Geometry.Extensions;

namespace Plato.Benchmarks;

public static class Program
{
    interface ITransform
    {
        Number Invoke(Number x);
    }

    readonly struct ShiftSquare(Number bias) : ITransform
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Number Invoke(Number x) => x.Add(bias).Multiply(x.Add(bias));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Number Fold<T>(IReadOnlyList<Number> xs, T callback) where T : struct, ITransform
    {
        Number s = 0.0;
        var n = xs.Count;
        for (var i = 0; i < n; i++)
            s = s.Add(callback.Invoke(xs[i]));
        return s;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Number FoldArray<T>(Number[] xs, T callback) where T : struct, ITransform
    {
        Number s = 0.0;
        for (var i = 0; i < xs.Length; i++)
            s = s.Add(callback.Invoke(xs[i]));
        return s;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Number FoldContext(IReadOnlyList<Number> xs, Number bias, Func<Number, Number, Number> callback)
    {
        Number s = 0.0;
        var n = xs.Count;
        for (var i = 0; i < n; i++)
            s = s.Add(callback(xs[i], bias));
        return s;
    }

    static Number Context(IReadOnlyList<Number> xs, Number bias)
        => FoldContext(xs, bias, static (x, b) => x.Add(b).Multiply(x.Add(b)));

    static Number Value(IReadOnlyList<Number> xs, Number bias)
        => Fold(xs, new ShiftSquare(bias));

    static Number ArrayPath(IReadOnlyList<Number> xs, Number bias)
        => xs is Number[] a ? FoldArray(a, new ShiftSquare(bias)) : Value(xs, bias);

    delegate Number Kernel(IReadOnlyList<Number> xs, Number bias);
    static readonly Kernel[] Cases = [G.Forward, Context, Value, ArrayPath, G.Capture];

    static Number[] Input(int size, int seed)
    {
        var rng = new System.Random(seed);
        return Enumerable.Range(0, size).Select(_ => new Number(rng.Next(-64, 65) / 64.0)).ToArray();
    }

    static double Verify(Kernel kernel, IReadOnlyList<Number> xs, Number bias)
    {
        var expected = 0.0;
        foreach (var x in xs)
        {
            var y = x.Value + bias.Value;
            expected += y * y;
        }
        var actual = kernel(xs, bias).Value;
        if (BitConverter.DoubleToInt64Bits(expected) != BitConverter.DoubleToInt64Bits(actual))
            throw new InvalidOperationException(kernel.Method.Name);
        return expected;
    }

    static void Measure(Kernel kernel, IReadOnlyList<Number> xs, int calls, int round)
    {
        var expected = (Verify(kernel, xs, 0.25) + Verify(kernel, xs, -0.125)) * (calls / 2);
        var sum = 0.0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < calls; i++)
            sum += kernel(xs, (i & 1) == 0 ? 0.25 : -0.125).Value;
        var ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        if (sum != expected) throw new InvalidOperationException("changed checksum");
        if (round >= 0)
            Console.WriteLine($"{kernel.Method.Name},{xs.Count},{round},{calls},{ns/calls:F3},{allocated/(double)calls:F2},{sum:R}");
    }

    public static void Main()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        foreach (var n in new[] { 0, 1, 2, 3, 7, 17, 65, 257, 4096 })
        foreach (var seed in new[] { 7, 93 })
        foreach (var bias in new[] { -0.125, 0.25, 0.0, 1.75 })
        {
            var xs = Input(n, seed);
            foreach (var k in Cases)
            {
                Verify(k, xs, bias);
                Verify(k, System.Array.AsReadOnly(xs), bias);
            }
        }

        Console.WriteLine("case,size,round,calls,ns,bytes,checksum");
        foreach (var n in new[] { 3, 64, 4096 })
        {
            var xs = Input(n, 2026);
            var calls = 2 * (131072 / n);
            for (var r = -2; r < 10; r++)
            for (var i = 0; i < Cases.Length; i++)
                Measure(Cases[(i + r + Cases.Length) % Cases.Length], xs, calls, r);
        }
    }
}
