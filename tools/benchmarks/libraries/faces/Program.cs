using System.Diagnostics;
using Ara3D.Geometry;

Console.WriteLine("storage,width,round,calls,ns,bytes,checksum");
foreach (var width in new[] { 3, 4, 32, 256 })
{
    const int count = 12;
    var positions = Enumerable.Range(0, width * count).Select(i => new Point3D(i, i % 3, 0)).ToArray();
    var input = Enumerable.Range(0, count).Select(i => Enumerable.Range(i * width, width)
        .Select(v => new VertexIndex(v)).ToArray()).ToArray();
    foreach (var storage in new[] { "array", "wrapper", "mixed" })
    {
        var faces = input.Select<VertexIndex[], IReadOnlyList<VertexIndex>>((row, i) =>
            storage == "wrapper" || storage == "mixed" && i % 2 == 1 ? Array.AsReadOnly(row) : row).ToArray();
        var mesh = positions.PolygonMeshOfFaces(faces);
        if (!ReferenceEquals(mesh.Positions, positions) || mesh.Faces.Offsets.Count != count + 1
            || mesh.Faces.Values.Count != count * width)
            throw new InvalidOperationException("Unexpected mesh shape");
        for (int i = 0; i <= count; i++)
            if (mesh.Faces.Offsets[i].Value != i * width)
                throw new InvalidOperationException("Incorrect face offset");
        for (int i = 0; i < count * width; i++)
            if (mesh.Faces.Values[i].Value.Value != i)
                throw new InvalidOperationException("Incorrect vertex order");

        int calls = System.Math.Max(128, 262144 / (width * count));
        for (int round = -2; round < 9; round++)
        {
            long checksum = 0;
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int k = 0; k < calls; k++)
            {
                var result = positions.PolygonMeshOfFaces(faces).Faces;
                checksum += result.Values[^1].Value.Value + result.Offsets[^1].Value;
            }
            var elapsed = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            if (checksum != (long)calls * (2 * width * count - 1))
                throw new InvalidOperationException("Unexpected mesh checksum");
            if (round >= 0)
                Console.WriteLine(FormattableString.Invariant($"{storage},{width},{round},{calls},{elapsed},{bytes},{checksum}"));
        }
    }
}
