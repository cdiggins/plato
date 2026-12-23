using System.Diagnostics;
using System.Text.Json;
using Ara3D.IO.StepParser;
using Ara3D.Step.CorpusHarness;
using Ara3D.Step.Entities;
using Ara3D.Step.Mesher.Plato;
using Ara3D.StepBrep;
using Ara3D.Utils;

var bound = TimedMesh.ChordalMillimetres;
var timeout = int.Parse(args[0]);
while (Console.ReadLine() is { } path)
{
    using var watchdog = new Timer(_ => Environment.Exit(124), null, timeout * 1000, Timeout.Infinite);
    try
    {
        Probe.Counts.Clear();
        string reference = null;
        var data = new List<object>();
        var calls = 0L;
        var rounds = 2;
        for (var i = -1; i < rounds; i++)
        for (var j = 0; j < 2; j++)
        {
            Probe.Profile = i == -1 && j == 0;
            Probe.Mode = i < 0 ? j * 4 : ((i + j) % 2) * 4;
            var bytes = GC.GetTotalAllocatedBytes(true);
            var start = Stopwatch.GetTimestamp();
            var model = new StepModel(new StepDocument(new FilePath(path)));
            var mesh = model.MeshFile(bound);
            var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes = GC.GetTotalAllocatedBytes(true) - bytes;
            if (Probe.Profile)
            {
                calls = Probe.Counts.GetValueOrDefault("SurfaceOffPiece_c56fe58c");
                if (calls > 0) rounds = 6;
            }
            var digest = MeshDigest.Of(mesh.Mesh);
            var check = MeshCheck.Of(mesh.Mesh);
            var failures = mesh.Failures.Select(f => $"{f.Kind} {f.Index}: {f.Exception}: {f.Message}").Order().ToArray();
            var signature = JsonSerializer.Serialize(new { digest, check, failures });
            reference ??= signature;
            if (reference != signature) throw new InvalidDataException("Result changed");
            data.Add(new { i, mode = Probe.Mode, ms, bytes, calls, digest, check, failures = failures.Length });
        }
        Console.WriteLine(JsonSerializer.Serialize(new { status = "ok", data }));
    }
    catch (Exception ex)
    {
        var status = ex is InvalidDataException && ex.Message == "Result changed" ? "mismatch" : ex.GetType().Name;
        Console.WriteLine(JsonSerializer.Serialize(new { status }));
    }
}
