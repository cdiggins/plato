using System.Diagnostics;
using System.Text.Json;
using Ara3D.Geometry;

var rounds = int.Parse(args[0]);
var scale = int.Parse(args[1]);

void Measure<T>(string name, T[] faces, int width,
    Func<IReadOnlyList<T>, IReadOnlyList<VertexPair>> edges)
{
    foreach (var wrapped in new[] { false, true })
    {
        var size = faces.Length;
        var label = name + (wrapped ? "Wrapper" : "Array");
        IReadOnlyList<T> input = wrapped ? Array.AsReadOnly(faces) : faces;
        var output = edges(input);
        if (output.Count != size * width)
            throw new InvalidOperationException("Different edge count");
        for (int i = 0; i < output.Count; i++)
        {
            var first = i / width * width;
            if (output[i].A.Value.Value != i || output[i].B.Value.Value != first + (i + 1) % width)
                throw new InvalidOperationException($"Wrong edge order at {i}");
        }

        var calls = System.Math.Max(8, 2048 * scale / size);
        var reference = (long)calls * (size * width - 1 + (size - 1) * width);
        for (var round = -2; round < rounds; round++)
        {
            long checksum = 0;
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var k = 0; k < calls; k++)
            {
                var last = edges(input)[^1];
                checksum += last.A.Value.Value + last.B.Value.Value;
            }
            var ns = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            if (checksum != reference)
                throw new InvalidOperationException("Incorrect final edge");
            if (round >= 0)
                Console.WriteLine(JsonSerializer.Serialize(new { name = label, size, calls, round, ns, bytes, reference }));
        }
    }
}

foreach (var n in new[] { 1, 16, 128, 1024 })
{
    var triangles = Enumerable.Range(0, n).Select(i =>
        new TriangleFace(new VertexIndex(3 * i), new VertexIndex(3 * i + 1), new VertexIndex(3 * i + 2))).ToArray();
    var quads = Enumerable.Range(0, n).Select(i =>
        new QuadFace(new VertexIndex(4 * i), new VertexIndex(4 * i + 1), new VertexIndex(4 * i + 2), new VertexIndex(4 * i + 3))).ToArray();
    Measure("Triangle", triangles, 3, rows => rows.DirectedEdges());
    Measure("Quad", quads, 4, rows => rows.DirectedEdges());
}
