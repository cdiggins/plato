using Ara3D.StepBrep;

static IEnumerable<long> Bits(HomogeneousPoint3D point)
{
    yield return BitConverter.DoubleToInt64Bits(point.X.Value);
    yield return BitConverter.DoubleToInt64Bits(point.Y.Value);
    yield return BitConverter.DoubleToInt64Bits(point.Z.Value);
    yield return BitConverter.DoubleToInt64Bits(point.W.Value);
}

static string Evaluate(IReadOnlyList<HomogeneousPoint3D> points, double t)
{
    try
    {
        var result = points.CasteljauPair(t);
        return string.Join(",", Bits(result.A).Concat(Bits(result.B)));
    }
    catch (Exception ex) when (ex is ArgumentOutOfRangeException or NullReferenceException)
    {
        return ex.GetType().Name;
    }
}

if (!ColumnTrial.Enabled)
    throw new InvalidOperationException("Enable the level optimization for these checks");

var checks = 0;
foreach (int width in Enumerable.Range(0, 35))
{
    var points = Enumerable.Range(0, width).Select(i =>
        new HomogeneousPoint3D(i * i + i / 3.0, i % 2 == 0 ? -0.0 : -i, 1.0 / (i + 1), i + 0.5)).ToArray();
    var original = points.SelectMany(Bits).ToArray();
    foreach (double t in new[] { -0.25, -0.0, 0.25, 0.5, 1.0, 1.5 })
    {
        // A wrapper always uses the generated reference loop.
        var expected = Evaluate(Array.AsReadOnly(points), t);
        var actual = Evaluate(points, t);
        if (actual != expected || width > 0 && !actual.Contains(',') || !original.SequenceEqual(points.SelectMany(Bits)))
            throw new InvalidOperationException($"Mismatch for width {width} at {t}");
        checks++;
    }
}
if (Evaluate(null, 0.5) != nameof(NullReferenceException))
    throw new InvalidOperationException("Null behavior changed");
Console.WriteLine($"Passed {checks} comparisons and null source check");
