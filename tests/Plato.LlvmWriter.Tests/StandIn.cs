// LLVM tools for tests that need none: they write what they are given.
using Ara3D.Geometry.LlvmWriter;

namespace PlatoLlvmWriterTests;

public sealed class StandIn : ILlvmTools
{
    public string Settings { get; init; } = "stand-in";
    public bool Fails { get; set; }
    public string Triple => "none";

    public void Compile(string ir, string objectFile)
    {
        if (Fails)
            throw new InvalidOperationException("no");
        File.WriteAllText(objectFile, ir);
    }

    public void Link(IReadOnlyList<string> objectFiles, IReadOnlyList<(string Name, string Symbol)> exports, string library)
        => File.WriteAllText(library, string.Join("\n", exports));
}
