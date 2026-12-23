using Ara3D.IO.StepParser;

namespace Ara3D.StepTypes.Tests;

public static class ReaderBoundaryTests
{
    static void Read(string record, Action<StepEntity> check)
    {
        var path = System.IO.Path.Combine(TestContext.CurrentContext.WorkDirectory, $"list-{Guid.NewGuid():N}.step");
        File.WriteAllText(path, $"""
            ISO-10303-21;
            HEADER;
            FILE_DESCRIPTION((''),'1');
            FILE_NAME('t','',(''),(''),'','','');
            FILE_SCHEMA(('AP242'));
            ENDSEC;
            DATA;
            #1={record};
            ENDSEC;
            END-ISO-10303-21;
            """);
        using var document = new StepDocument(path);
        check(new StepModel(document).Get(1));
    }

    [TestCase("$")]
    [TestCase("*")]
    public static void MissingListReturnsNull(string value)
        => Read($"CARTESIAN_POINT('',{value})", e =>
            Assert.That(e.Numbers(CartesianPoint.Instance.Coordinates), Is.Null));

    [Test]
    public static void EmptyListReturnsNoElements()
        => Read("CARTESIAN_POINT('',())", e =>
            Assert.That(e.Numbers(CartesianPoint.Instance.Coordinates), Is.Empty));

    [TestCase("7.")]
    [TestCase("(1.,'wrong')")]
    public static void InvalidListOrItemFails(string value)
        => Read($"CARTESIAN_POINT('',{value})", e =>
            Assert.Throws<InvalidDataException>(() => e.Numbers(CartesianPoint.Instance.Coordinates)));

    [Test]
    public static void UnknownReferenceFails()
        => Read("FACE('',(#2))", e =>
            Assert.Throws<KeyNotFoundException>(() => e.Refs(Face.Instance.Bounds)));
}
