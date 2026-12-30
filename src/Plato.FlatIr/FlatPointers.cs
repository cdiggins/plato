// Traces the pointers of a function back to the memory they point into.
namespace Ara3D.Geometry.FlatIr;

public enum FlatMemory
{
    /// <summary>A stack slot of the running call.</summary>
    Slot,
    /// <summary>Arena memory that this function took.</summary>
    Allocation,
    /// <summary>What an <see cref="FlatParameterKind.Output"/> points to.</summary>
    Output,
    /// <summary>Anything else: a parameter, a pointer read from memory, one that a call returned or that paths brought. It is
    /// complete, and nothing may write to it.</summary>
    Finished,
}

/// <summary>The value a pointer was made from, and what kind of memory that is.</summary>
public readonly record struct FlatPointerRoot(FlatMemory Memory, int Value);

public static class FlatPointers
{
    /// <summary>The root of every pointer of a function, by the number of the value.</summary>
    public static IReadOnlyDictionary<int, FlatPointerRoot> Roots(FlatFunction f)
    {
        var bases = new Dictionary<int, int>();
        var roots = f.Parameters.Where(p => p.Kind == FlatParameterKind.Output)
            .ToDictionary(p => p.Value.Id, p => new FlatPointerRoot(FlatMemory.Output, p.Value.Id));
        var pointers = f.Parameters.Select(p => p.Value).Concat(f.Blocks.SelectMany(b => b.Parameters)).ToList();
        foreach (var instruction in f.Instructions)
        {
            pointers.AddRange(instruction.Results);
            switch (instruction)
            {
                case FlatStackSlot s: roots[s.Result.Id] = new(FlatMemory.Slot, s.Result.Id); break;
                case FlatAllocate a: roots[a.Result.Id] = new(FlatMemory.Allocation, a.Result.Id); break;
                case FlatOffset o: bases[o.Result.Id] = o.Pointer.Id; break;
                case FlatElement e: bases[e.Result.Id] = e.Pointer.Id; break;
            }
        }

        foreach (var pointer in pointers.Where(p => p.Type == FlatType.Pointer))
        {
            var path = new HashSet<int>();
            var at = pointer.Id;
            // A malformed function may define pointers in a circle.
            while (!roots.ContainsKey(at) && path.Add(at) && bases.TryGetValue(at, out var origin))
                at = origin;
            var root = roots.TryGetValue(at, out var known) ? known : new(FlatMemory.Finished, at);
            foreach (var p in path)
                roots[p] = root;
        }
        return roots;
    }
}
