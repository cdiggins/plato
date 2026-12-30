// Makes arguments for native functions: ordinary values, and those that floating-point code tends to get wrong.
using Ara3D.Geometry.FlatIr;
using Ara3D.Geometry.FlatIr.Lowering;
using Ara3D.Geometry.Interpreter;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>The same seed gives the same values.</summary>
public sealed class InputGenerator(int seed)
{
    private readonly Random _random = new(seed);

    private static readonly double[] Special =
    {
        0.0, -0.0, 1.0, -1.0, 0.5, double.PositiveInfinity, double.NegativeInfinity, double.NaN, double.Epsilon, -double.Epsilon,
        2.2250738585072014e-308, 1.1125369292536007e-308, double.MaxValue, double.MinValue, 1e300, -1e300, 1e-300, 1e16, -1e16, 1e9,
        2147483647.0, 2147483647.5, 2147483648.0, -2147483648.0, -2147483649.0, 4503599627370497.5, 0.1, Math.PI, 1.0 + double.BitIncrement(0),
    };

    private static readonly long[] SpecialIntegers = { 0, 1, -1, 31, 32, 33, int.MaxValue, int.MinValue, int.MaxValue - 1, 65536, 46341 };

    public double Between(double low, double high) => low + (high - low) * _random.NextDouble();

    public int Below(int n) => _random.Next(n);

    /// <param name="wild">The share of special values and random bit patterns. The rest are ordinary.</param>
    public double Number(double wild)
        => _random.NextDouble() >= wild ? (_random.Next(4) == 0 ? _random.Next(-5, 6) : Between(-4, 4))
            : _random.Next(3) == 0 ? BitConverter.Int64BitsToDouble(_random.NextInt64(long.MinValue, long.MaxValue))
            : Special[_random.Next(Special.Length)];

    /// <summary>A value of any type without arrays.</summary>
    /// <param name="smallIntegers">Whether integers stay near 0, for functions that count up to one.</param>
    public object Value(PlatoLayout layout, double wild, bool smallIntegers)
        => layout switch
        {
            ScalarLayout { Scalar: FlatType.F64 } => Number(wild),
            ScalarLayout { Scalar: FlatType.I32 } => _random.NextDouble() >= wild || smallIntegers ? _random.Next(-3, 12) : SpecialIntegers[_random.Next(SpecialIntegers.Length)],
            ScalarLayout => _random.Next(2) == 0,
            RecordLayout r => new PlatoRecord(r.Type, r.Fields.Select(f => Value(f.Layout, wild, smallIntegers)).ToArray()),
            ArrayLayout a => new PlatoArray(a.Element.Type, Enumerable.Range(0, _random.Next(9)).Select(_ => Value(a.Element, wild, smallIntegers)).ToArray()),
            _ => throw new ArgumentException($"No values for {layout}."),
        };
}
