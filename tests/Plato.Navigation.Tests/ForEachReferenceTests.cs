// Checks that a foreach gives definitions and references for what is written, and none for the loop it resolves to.
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class ForEachReferenceTests
{
    [Test]
    public void OnlyWrittenNamesAreIndexed()
    {
        const string source = """
            type Integer { }
            type Boolean { }
            type Array<T> { }
            library Loops
            {
                MapRange(n: Integer, f: Function1<Integer, $T>): Array<$T>;
                Range(n: Integer): Array<Integer> => MapRange(n, i => i);
                Count(xs: Array<$T>): Integer;
                At(xs: Array<$T>, i: Integer): $T;
                Add(a: Integer, b: Integer): Integer;
                LessThan(a: Integer, b: Integer): Boolean;
                Last(limit: Integer): Integer
                {
                    var last = limit;
                    foreach (var item in limit.Range) { last = item; }
                    return last;
                }
            }
            type Function1<T0, TR> { }
            """;
        var path = new FilePath("loops.plato");
        var index = NavigationIndex.Build(SourceSnapshot.FromTexts(new Dictionary<FilePath, string> { [path] = source }));
        Assert.That(index.Diagnostics, Is.Empty);

        IEnumerable<string> DefinitionsAt(string text)
        {
            var hit = index.FindAt(path, source.IndexOf(text, StringComparison.Ordinal) + text.Length - 1);
            Assert.That(hit?.Ref, Is.Not.Null, text);
            return index.GetDefinitions(hit!).Select(d => d.Name);
        }

        Assert.That(DefinitionsAt("last = item"), Is.EqualTo(new[] { "item" }));
        Assert.That(DefinitionsAt("limit.Range"), Is.EqualTo(new[] { "Range" }));
        Assert.That(DefinitionsAt("item in limit"), Is.EqualTo(new[] { "limit" }));
        Assert.That(index.Refs.Select(r => r.Name).Where(n => n is "Count" or "At" or "Add" or "LessThan" || n.StartsWith('_')), Is.Empty);
    }
}
