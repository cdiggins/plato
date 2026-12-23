using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Ara3D.IO.StepParser;

// Positions are relative to the input. Absolute token addresses change between processes.
static unsafe void WriteToken(BinaryWriter writer, StepDocument document, StepToken token)
{
    writer.Write(token.Begin == null ? -1L : token.Begin - document.DataStart);
    writer.Write(token.Index);
    writer.Write(token.Length);
}

Console.InputEncoding = System.Text.Encoding.UTF8;
while (Console.ReadLine() is { } path)
{
    if (args.Contains("--time"))
    {
        var times = new List<double>();
        int count = -1;
        for (var round = -1; round < 9; round++)
        {
            var start = Stopwatch.GetTimestamp();
            using var parsed = new StepDocument(path);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (round >= 0)
            {
                if (count != parsed.Definitions.Count)
                    throw new InvalidOperationException("Inconsistent parse");
                times.Add(elapsed);
            }
            count = parsed.Definitions.Count;
        }
        Console.WriteLine(JsonSerializer.Serialize(new { count, times }));
        continue;
    }
    using var document = new StepDocument(path);
    using var hash = SHA256.Create();
    using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
    using var writer = new BinaryWriter(stream);
    writer.Write(JsonSerializer.Serialize(document.Header));
    writer.Write(JsonSerializer.Serialize(document.Diagnostics));
    writer.Write(document.Definitions.Count);
    foreach (var definition in document.Definitions)
    {
        writer.Write(definition.Id);
        WriteToken(writer, document, definition.NameToken);
        WriteToken(writer, document, definition.AttributesToken);
    }
    writer.Write(document.Tokens.Count);
    for (var index = 0; index < document.Tokens.Count; index++)
        WriteToken(writer, document, document.Tokens[index]);
    writer.Flush();
    stream.FlushFinalBlock();
    Console.WriteLine($"{document.Definitions.Count} {document.Diagnostics.Count} {Convert.ToHexString(hash.Hash!)}");
}
