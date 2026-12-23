using Ara3D.Geometry;
using NUnit.Framework;

namespace PlatoTests;

public static class ArrayFlatMapTests
{
    [Test]
    public static void EmptySourceReturnsNewEmptyListWithoutCallingStep()
    {
        var first = Array.Empty<int>().FlatMap<int, int>(null!);
        var second = Array.Empty<int>().FlatMap<int, int>(null!);
        Assert.That(first, Is.TypeOf<List<int>>());
        Assert.That(first, Is.Empty);
        Assert.That(second, Is.Not.SameAs(first));
    }

    [Test]
    public static void SharedArrayIsCopiedBeforeNextCallback()
    {
        var buffer = new int[2];
        var seen = new List<int>();
        var result = new[] { 2, 0, 4 }.FlatMap<int, int>(x =>
        {
            seen.Add(x);
            buffer[0] = x;
            buffer[1] = -x;
            return x == 0 ? Array.Empty<int>() : buffer;
        });
        buffer[0] = 99;
        Assert.That(seen, Is.EqualTo(new[] { 2, 0, 4 }));
        Assert.That(result, Is.EqualTo(new[] { 2, -2, 4, -4 }));
    }

    [Test]
    public static void CovariantArraysAndReadOnlyListsMayAlternate()
    {
        var result = new[] { 1, 2 }.FlatMap<int, object?>(x =>
            x == 1 ? new string?[] { "a", null } : Array.AsReadOnly(new object[] { 3 }));
        Assert.That(result, Is.EqualTo(new object?[] { "a", null, 3 }));
    }

    [Test]
    public static void MutableSourceLengthIsObserved()
    {
        var source = new List<int> { 1 };
        var result = source.FlatMap<int, int>(x =>
        {
            if (x == 1)
                source.Add(2);
            return new[] { x };
        });
        Assert.That(result, Is.EqualTo(new[] { 1, 2 }));
    }

    sealed class ObservedRow : IReadOnlyList<int>
    {
        public readonly List<string> Reads = new();
        public int Count { get { Reads.Add("count"); return 2; } }
        public int this[int index] { get { Reads.Add($"index {index}"); return index; } }
        public IEnumerator<int> GetEnumerator() => throw new NotSupportedException();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Test]
    public static void CustomRowsKeepIndexedReadsAndCountChecks()
    {
        var row = new ObservedRow();
        var result = new[] { 0 }.FlatMap<int, int>(_ => row);
        Assert.That(result, Is.EqualTo(new[] { 0, 1 }));
        Assert.That(row.Reads, Is.EqualTo(new[] { "count", "index 0", "count", "index 1", "count" }));
    }

    [Test]
    public static void NullRowStopsBeforeLaterCallbacks()
    {
        var seen = new List<int>();
        Assert.Throws<NullReferenceException>(() => new[] { 1, 2, 3 }.FlatMap<int, int>(x =>
        {
            seen.Add(x);
            return x == 2 ? null! : new[] { x };
        }));
        Assert.That(seen, Is.EqualTo(new[] { 1, 2 }));
    }
}
