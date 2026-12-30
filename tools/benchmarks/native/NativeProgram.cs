// Calls the entries of a native library.
using System.Runtime.InteropServices;
using Ara3D.Geometry.FlatIr.Lowering;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>A loaded library whose functions take the arguments, the memory for the result, and the arena. It is not
/// unloaded, because a result may point into it.</summary>
public sealed unsafe class NativeProgram(string library) : IDisposable
{
    private readonly nint _library = NativeLibrary.Load(library);
    private readonly HostArena _arena = new();

    /// <summary>The address of an entry, or 0 if the library has none of that name.</summary>
    public nint Find(string entry) => NativeLibrary.TryGetExport(_library, entry, out var address) ? address : 0;

    /// <summary>Calls an entry once. Arrays in the result last until the next call.</summary>
    public void Call(nint function, nint arguments, nint result)
    {
        _arena.Reset();
        ((delegate* unmanaged<nint, nint, nint, void>)function)(arguments, result, _arena.Address);
    }

    public IReadOnlyList<ResultPart> Results(FlatEntry entry, IReadOnlyList<object> values)
    {
        using var memory = new HostMemory();
        var result = (nint)memory.Take(entry.Result.Size);
        Call(Find(entry.Name), memory.Arguments(entry.Arguments, values), result);
        return ResultParts.Read(entry.Result, result);
    }

    public void Dispose() => _arena.Dispose();
}
