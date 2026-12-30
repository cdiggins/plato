// The memory in which native functions place the arrays they make.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>Blocks that a native function fills from the start. <see cref="Reset"/> empties them all, and whatever pointed
/// into them must not be read after that.</summary>
public sealed unsafe class HostArena : IDisposable
{
    // What LlvmRuntime says an arena starts with. The rest is the host's.
    private struct Header
    {
        public byte* Next;
        public byte* End;
        public delegate* unmanaged<Header*, long, byte*> Grow;
        public Block* Current;
        public Block* First;
    }

    private struct Block
    {
        public Block* After;
        public long Size;
    }

    // Keeps the first byte of a block a multiple of 16.
    private const int BlockHeader = 16;
    private const long UsualSize = 1 << 20;

    private Header* _header;

    public nint Address => (nint)_header;

    public HostArena()
    {
        _header = (Header*)NativeMemory.AllocZeroed((nuint)sizeof(Header));
        _header->Grow = &Grow;
    }

    public void Reset()
    {
        _header->Current = null;
        if (_header->First != null)
            Use(_header, _header->First);
    }

    private static void Use(Header* arena, Block* block)
    {
        arena->Current = block;
        arena->Next = (byte*)block + BlockHeader;
        arena->End = arena->Next + block->Size;
    }

    [UnmanagedCallersOnly]
    private static byte* Grow(Header* arena, long bytes)
    {
        // The next block may be there from before a reset. One that is too small is left out for good.
        var last = arena->Current;
        var next = last == null ? arena->First : last->After;
        while (next != null && next->Size < bytes)
        {
            var after = next->After;
            NativeMemory.AlignedFree(next);
            next = after;
        }
        if (next == null)
        {
            var size = Math.Max(bytes, UsualSize);
            next = (Block*)NativeMemory.AlignedAlloc((nuint)(size + BlockHeader), 16);
            next->Size = size;
            next->After = null;
        }
        if (last == null)
            arena->First = next;
        else
            last->After = next;
        Use(arena, next);
        var result = arena->Next;
        arena->Next += bytes;
        return result;
    }

    public void Dispose()
    {
        if (_header == null)
            return;
        for (var block = _header->First; block != null;)
        {
            var after = block->After;
            NativeMemory.AlignedFree(block);
            block = after;
        }
        NativeMemory.Free(_header);
        _header = null;
    }
}
