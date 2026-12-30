// Chooses arguments that suit each function: sizes that match arrays, and counts that loops can reach.
using Ara3D.Geometry.FlatIr.Lowering;
using Ara3D.Geometry.Interpreter;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>Arguments are random, but a function that indexes arrays by the size of a picture needs a size that fits the arrays, and
/// one that counts to a number needs a number it can reach. The trees of the path tracer must lead somewhere.</summary>
public static class EntryInputs
{
    private const int Columns = 7, Rows = 5;
    private const int Things = 12;

    public static object[] For(FlatEntry entry, InputGenerator random, double wild, bool hasLoop)
        => entry.Arguments.Fields.Select(f => Value(entry, f, random, wild, hasLoop)).ToArray();

    private static object Value(FlatEntry entry, FieldLayout parameter, InputGenerator random, double wild, bool hasLoop)
        => (parameter.Name, parameter.Layout) switch
        {
            // PixelColor and the loops over a picture.
            ("side", _) => new[] { 1.0, 2.0, 0.0, -0.0, 0.5, double.NaN }[random.Below(6)],
            ("column", { Type.Name: "Integer" }) => (long)random.Below(Columns),
            ("row", { Type.Name: "Integer" }) => (long)random.Below(Rows),
            ("step", _) => (long)(1 << random.Below(3)),
            ("previous" or "camera", RecordLayout camera) => Picture(camera, random, wild),
            ("guides" or "pixels" or "estimates", ArrayLayout a) => Elements(a, Columns * Rows, random, wild),
            ("materials" or "normals", ArrayLayout a) => Elements(a, Things, random, wild),
            ("triangles", ArrayLayout a) => With(Elements(a, Things, random, wild), a, (t, _) => t["Material"] = (long)random.Below(Things)),
            ("nodes", ArrayLayout a) => Tree(a, random, wild),
            _ => random.Value(parameter.Layout, wild, hasLoop || entry.Arguments.Fields.Any(f => f.Layout is ArrayLayout)),
        };

    private static PlatoRecord Picture(RecordLayout camera, InputGenerator random, double wild)
    {
        var value = (PlatoRecord)random.Value(camera, wild, true);
        value.Fields[camera.IndexOf("Columns")] = (long)Columns;
        value.Fields[camera.IndexOf("Rows")] = (long)Rows;
        return value;
    }

    private static PlatoArray Elements(ArrayLayout array, int count, InputGenerator random, double wild)
        => new(array.Element.Type, Enumerable.Range(0, count).Select(_ => random.Value(array.Element, wild, true)).ToArray());

    // One tree for each of the 8 octants of a direction, in which a node leads to a later one of the same tree or to its end.
    private static PlatoArray Tree(ArrayLayout array, InputGenerator random, double wild)
    {
        const int size = 6;
        return With(Elements(array, 8 * size, random, wild), array, (node, i) =>
        {
            node["Skip"] = (long)(i + 1 + random.Below(size - i % size));
            var first = random.Below(Things - 4);
            node["Leaf"] = random.Below(2) == 0 ? -1L : first * 8L + 1 + random.Below(4);
        });
    }

    private static PlatoArray With(PlatoArray array, ArrayLayout layout, Action<Fields, int> change)
    {
        for (var i = 0; i < array.Count; i++)
            change(new((PlatoRecord)array[i], (RecordLayout)layout.Element), i);
        return array;
    }

    private readonly record struct Fields(PlatoRecord Record, RecordLayout Layout)
    {
        public object this[string name] { set => Record.Fields[Layout.IndexOf(name)] = value; }
    }
}
