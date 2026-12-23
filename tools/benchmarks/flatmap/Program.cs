using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Ara3D.Geometry;

namespace Plato.Benchmarks;

public static class Program
{
    delegate IReadOnlyList<Number> Flatten(IReadOnlyList<int> xs, Func<int, IReadOnlyList<Number>> step);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static IReadOnlyList<TResult> Original<T, TResult>(IReadOnlyList<T> xs, Func<T, IReadOnlyList<TResult>> f)
    {
        var r = new List<TResult>();
        for (var i = 0; i < xs.Count; i++)
        {
            var ys = f(xs[i]);
            for (var j = 0; j < ys.Count; j++)
                r.Add(ys[j]);
        }
        return r;
    }

    static void Compare(int width, string kind)
    {
        var xs = Enumerable.Range(0, 32).ToArray();
        Number Value(int row, int col) => row * 0.5 + col;
        var arrays = xs.Select(i => Enumerable.Range(0, width).Select(j => Value(i, j)).ToArray()).ToArray();
        var wrappers = arrays.Select(Array.AsReadOnly).ToArray();
        Func<int, IReadOnlyList<Number>> step = kind switch
        {
            "array" => i => arrays[i],
            "wrapper" => i => wrappers[i],
            "map" => i => width.MapRange(j => Value(i, j.Value)),
            _ => throw new ArgumentException(kind)
        };
        Flatten[] methods = [Original, ArrayIntrinsics.FlatMap];
        var calls = Math.Max(2, 65536 / (xs.Length * Math.Max(1, width)));
        foreach (var method in methods)
        {
            var result = method(xs, step);
            if (result.Count != xs.Length * width)
                throw new InvalidOperationException("Different length");
            for (int i = 0; i < result.Count; i++)
                if (result[i].Value != Value(i / width, i % width).Value)
                    throw new InvalidOperationException("Different values or order");
        }
        for (var round = -2; round < 12; round++)
        for (var k = 0; k < methods.Length; k++)
        {
            var method = methods[(round + k) & 1];
            var checksum = 0.0;
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < calls; i++)
            {
                var result = method(xs, step);
                if (result.Count != 0)
                    checksum += result[^1].Value;
            }
            var ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            if (checksum != (width == 0 ? 0 : calls * Value(xs.Length - 1, width - 1).Value))
                throw new InvalidOperationException("Unexpected checksum");
            if (round >= 0)
                Console.WriteLine($"{kind},{width},{method.Method.Name},{round},{calls},{ns/calls:R},{bytes/(double)calls:R},{checksum:R}");
        }
    }

    public static void Main()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine("kind,width,method,round,calls,ns,bytes,checksum");
        foreach (var width in new[] { 0, 1, 3, 16, 128, 4096 })
        foreach (var kind in new[] { "array", "wrapper", "map" })
            Compare(width, kind);
    }
}
