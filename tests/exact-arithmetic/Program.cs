// Standalone check against .NET integer arithmetic on a common 2^-1074 grid.
using System.Diagnostics;
using Ara3D.Geometry;
using Z = System.Numerics.BigInteger;

static void Check(bool ok)
{
    if (!ok)
        throw new InvalidOperationException("Exact arithmetic mismatch");
}

static Z Read(BigInt x)
{
    var result = Z.Zero;
    for (var i = x.Limbs.Count - 1; i >= 0; --i)
    {
        var digit = x.Limbs[i].Value;
        Check(digit is >= 0 and < 32768 && (i != x.Limbs.Count - 1 || digit != 0));
        result = (result << 15) + digit;
    }
    Check(result.IsZero ? x.Sign.Value == 0 : Math.Abs(x.Sign.Value) == 1);
    return result * x.Sign.Value;
}

static Z Grid(double x)
{
    if (x == 0)
        return 0;
    var exponent = Math.Max(-1022, Math.ILogB(x));
    return new Z(Math.ScaleB(x, 52 - exponent)) << (1022 + exponent);
}

static void CheckDivision(long a, long b, int bits)
{
    var x = new Dyadic(((Integer)a).ToBigInt(), -12);
    var y = new Dyadic(((Integer)b).ToBigInt(), 5);
    var actual = x.DivideTo(y, bits);
    var expected = Z.DivRem((Z)a << bits, (Z)b << 17, out var rem);
    Check(actual.Valid.Value && actual.Exact.Value == rem.IsZero);
    Check(actual.Value.Exponent.Value == -bits && Read(actual.Value.Coefficient) == expected);
    Check(Read(x.Coefficient.Multiply(y.Coefficient)) == (Z)a * b);
}

static void CheckTurn(double x, double y, double u, double v, double p, double q)
{
    var expected = (Grid(u) - Grid(x)) * (Grid(q) - Grid(y))
                 - (Grid(v) - Grid(y)) * (Grid(p) - Grid(x));
    var actual = new Point2D(x, y).OrientationSign(new Point2D(u, v), new Point2D(p, q));
    Check(actual.Valid.Value && actual.Sign.Value == expected.Sign);
    var det = RobustSigns.DeterminantSign(u, v, p, q);
    Check(det.Valid.Value && det.Sign.Value == (Grid(u) * Grid(q) - Grid(v) * Grid(p)).Sign);
}

static void Measure(string name, int count, Func<PredicateSign> run, bool escalated)
{
    for (var i = 0; i < 2000; i++)
        Check(run().Escalated.Value == escalated);
    var sum = 0L;
    var start = GC.GetAllocatedBytesForCurrentThread();
    var timer = Stopwatch.StartNew();
    for (var i = 0; i < count; i++)
        sum += run().Sign.Value;
    timer.Stop();
    var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
    Check(Math.Abs(sum) == count);
    Console.WriteLine($"{name} {timer.Elapsed.TotalNanoseconds / count:F1} ns/op {bytes / count} B/op");
}

var random = new System.Random(246);
double Sample() => Math.ScaleB(random.NextDouble() * 2 - 1, random.Next(-1074, 1024));
for (var i = 0; i < 2000; i++)
{
    CheckDivision(random.NextInt64() * (i % 2 == 0 ? -1 : 1), random.NextInt64(1, long.MaxValue), i % 512);
    CheckTurn(Sample(), Sample(), Sample(), Sample(), Sample(), Sample());
    var t = Sample();
    CheckTurn(t, t, 1, 1, 2, Math.BitIncrement(2));
}
CheckDivision(long.MinValue, -3, 8192);
CheckDivision(1, 65537, 4096);
CheckTurn(0, 0, 134217729, 134217728, 134217728, 134217727);
CheckTurn(double.MaxValue, double.MaxValue, double.Epsilon, 0, 0, double.Epsilon);
Console.WriteLine("Reference checks passed");
var origin = new Point2D(0, 0);
var b = new Point2D(134217729, 134217728);
var c = new Point2D(134217728, 134217727);
var easy = new Point2D(1, 2);
Measure("Filtered turn", 2000000, () => origin.OrientationSign(b, easy), false);
Measure("Cancellation turn", 20000, () => origin.OrientationSign(b, c), true);
