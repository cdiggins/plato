// What the build needs from LLVM.
namespace Ara3D.Geometry.LlvmWriter;

/// <summary>Turns LLVM IR into native code. Several threads may use it at once.</summary>
public interface ILlvmTools
{
    /// <summary>All that decides the output besides the input: the versions of the tools, the target and the passes.</summary>
    string Settings { get; }

    /// <summary>The target of the modules that it compiles.</summary>
    string Triple { get; }

    /// <summary>Writes the object file of one module.</summary>
    /// <exception cref="InvalidOperationException">A tool failed. The message has what it printed.</exception>
    void Compile(string ir, string objectFile);

    /// <summary>Writes a shared library.</summary>
    /// <param name="exports">The names that a host uses, and the symbols they stand for.</param>
    /// <exception cref="InvalidOperationException">The linker failed. The message has what it printed.</exception>
    void Link(IReadOnlyList<string> objectFiles, IReadOnlyList<(string Name, string Symbol)> exports, string library);
}
