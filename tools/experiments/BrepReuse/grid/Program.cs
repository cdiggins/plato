using System.Diagnostics;
using System.Text.Json;
using Ara3D.IO.StepParser;
using Ara3D.Step.CorpusHarness;
using Ara3D.Step.Entities;
using Ara3D.Step.Mesher.Plato;
using Ara3D.StepBrep;
using Ara3D.Utils;

Console.InputEncoding = System.Text.Encoding.UTF8;
var bound = TimedMesh.ChordalMillimetres;
while (Console.ReadLine() is { } request)
{
    var fields = request.Split('|');
    var offset = int.Parse(fields[0]) % 4;
    using var watchdog = new Timer(_ => Environment.Exit(124), null, 120000, Timeout.Infinite);
    try
    {
        GridProbe.Calls = 0;
        string reference = null;
        var data = new List<object>();
        for (var round = -1; round < 2; round++)
        for (var k = 0; k < 4; k++)
        {
            var mode = round < 0 ? k : (offset + (round == 0 ? k : 3 - k)) % 4;
            GridProbe.Mode = mode;
            GridProbe.Profile = round < 0 && mode == 0;
            var bytes = GC.GetTotalAllocatedBytes(true);
            var start = Stopwatch.GetTimestamp();
            var model = new StepModel(new StepDocument(new FilePath(fields[1])));
            var mesh = model.MeshFile(bound);
            var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes = GC.GetTotalAllocatedBytes(true) - bytes;
            var digest = MeshDigest.Of(mesh.Mesh);
            var check = MeshCheck.Of(mesh.Mesh);
            var signature = JsonSerializer.Serialize(new { digest, check });
            reference ??= signature;
            if (reference != signature || digest.Hash != fields[2] || mesh.Failures.Count != 0)
                throw new InvalidDataException("Mismatch");
            if (round >= 0) data.Add(new { mode, round, ms, bytes });
        }
        Console.WriteLine(JsonSerializer.Serialize(new { status = "ok", calls = GridProbe.Calls, data }));
    }
    catch (Exception ex)
    {
        Console.WriteLine(JsonSerializer.Serialize(new { status = ex.Message == "Mismatch" ? "mismatch" : ex.GetType().Name }));
    }
}
