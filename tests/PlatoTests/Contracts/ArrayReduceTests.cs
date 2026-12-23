using Ara3D.Geometry;
using NUnit.Framework;

namespace PlatoTests;

public static class ArrayReduceTests
{
    [Test]
    public static void EmptyArrayReturnsSeedWithoutCallingStep()
    {
        var seed = new object();
        Assert.That(Array.Empty<int>().Reduce(seed, null!), Is.SameAs(seed));
    }

    [Test]
    public static void ArrayReadsEachElementWhenItsTurnArrives()
    {
        var items = new[] { 1, 2, 3 };
        var result = items.Reduce(4, (acc, x) =>
        {
            if (x == 1)
                items[1] = 9;
            return 10 * acc + x;
        });

        Assert.That(result, Is.EqualTo(4193));
    }

    [Test]
    public static void CovariantArrayPreservesNullElements()
    {
        IReadOnlyList<object?> items = new string?[] { "a", null, "c" };
        Assert.That(items.Reduce("", (s, x) => s + (x ?? "?")), Is.EqualTo("a?c"));
    }

    [Test]
    public static void ListGrowthDuringCallbackIsObserved()
    {
        var items = new List<int> { 1, 2 };
        var result = items.Reduce(0, (acc, x) =>
        {
            if (x == 1)
                items.Add(3);
            return 10 * acc + x;
        });

        Assert.That(result, Is.EqualTo(123));
    }

    [Test]
    public static void CallbackFailureStopsTheFoldImmediately()
    {
        var seen = new List<int>();
        var items = new[] { 1, 2, 3 };
        Assert.Throws<InvalidOperationException>(() => items.Reduce(0, (acc, x) =>
        {
            seen.Add(x);
            return x == 2 ? throw new InvalidOperationException() : acc + x;
        }));
        Assert.That(seen, Is.EqualTo(new[] { 1, 2 }));
    }

    [Test]
    public static void NullSourceAndNullStepOnNonemptyArrayStillFail()
    {
        IReadOnlyList<int> missing = null!;
        Assert.Throws<NullReferenceException>(() => missing.Reduce(0, (a, b) => a + b));
        Assert.Throws<NullReferenceException>(() => new[] { 1 }.Reduce(0, null!));
    }
}
