using System.Diagnostics;
using System.Text.Json;
using Ara3D.IO.StepParser;
using Ara3D.Step.CorpusHarness;
using Ara3D.Step.Decode;
using Ara3D.Step.Entities;
using Ara3D.Step.Mesher.Plato;
using Ara3D.Utils;

Console.InputEncoding = System.Text.Encoding.UTF8;
var bound = TimedMesh.ChordalMillimetres;
while (Console.ReadLine() is { } request)
{
    var fields = request.Split('|');
    using var watchdog = new Timer(_ => Environment.Exit(124), null, 120000, Timeout.Infinite);
    try
    {
        var data = new List<object>();
        for (var round = -1; round < 3; ++round)
        {
            var start = Stamp.Now();
            using var doc = new StepDocument(new FilePath(fields[1]));
            var parsed = Stamp.Now();
            var model = new StepModel(doc);
            var indexed = Stamp.Now();
            var raw = model.DecodeRaw();
            var decoded = Stamp.Now();
            var mesh = StepPlatoMesher.MeshRaw(raw, bound);
            var finished = Stamp.Now();

            var digest = MeshDigest.Of(mesh.Mesh);
            var check = MeshCheck.Of(mesh.Mesh);
            if (digest.Hash != fields[2] || mesh.Failures.Count != 0)
                throw new InvalidDataException("Mismatch");
            if (round < 0) continue;
            data.Add(new
            {
                round, entities = model.Count, digest, check,
                document = parsed.Since(start), index = indexed.Since(parsed),
                parser = indexed.Since(start), decoder = decoded.Since(indexed),
                mesher = finished.Since(decoded), total = finished.Since(start)
            });
        }
        Console.WriteLine(JsonSerializer.Serialize(new { status = "ok", data }));
    }
    catch (Exception ex)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { status = ex.Message == "Mismatch" ? "mismatch" : ex.GetType().Name }));
    }
}

readonly record struct Stamp(long Bytes, long Ticks)
{
    public static Stamp Now() => new(GC.GetTotalAllocatedBytes(true), Stopwatch.GetTimestamp());
    public object Since(Stamp start) => new
    {
        ms = (Ticks - start.Ticks) * 1000.0 / Stopwatch.Frequency,
        bytes = Bytes - start.Bytes
    };
}
