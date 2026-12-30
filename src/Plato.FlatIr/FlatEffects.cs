// Finds what the functions of a module do besides compute their results.
namespace Ara3D.Geometry.FlatIr;

/// <summary>What a call of a function can do, itself or through the functions it calls. The function must be
/// <see cref="FlatVerifier.Verified">verified</see>: the answers rest on what the verifier allows a store to write to.</summary>
/// <param name="Reads">It reads memory that its caller can see.</param>
/// <param name="Writes">It fills an <see cref="FlatParameterKind.Output"/> of its own.</param>
/// <param name="Allocates">It takes memory from the arena.</param>
/// <param name="MayRunForever">It has a loop or calls itself, so nothing proves here that it ends.</param>
public readonly record struct FlatEffects(bool Reads, bool Writes, bool Allocates, bool MayRunForever)
{
    /// <summary>The effects of every function of a module, by name.</summary>
    public static IReadOnlyDictionary<string, FlatEffects> Of(FlatModule module)
    {
        var effects = module.Functions.ToDictionary(f => f.Name, Own, StringComparer.Ordinal);
        foreach (var group in FlatCallGraph.Groups(module).Where(g => g.IsRecursive))
            foreach (var f in group.Functions)
                effects[f.Name] = effects[f.Name] with { MayRunForever = true };
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var f in module.Functions)
            {
                var before = effects[f.Name];
                // What a callee writes is a slot, an allocation or an output of the caller. The verifier sees to it, and Own
                // counts the outputs.
                var after = f.Callees.Select(c => effects[c]).Aggregate(before, (a, c)
                    => new(a.Reads || c.Reads, a.Writes, a.Allocates || c.Allocates, a.MayRunForever || c.MayRunForever));
                if (after == before)
                    continue;
                effects[f.Name] = after;
                changed = true;
            }
        }
        return effects;
    }

    private static FlatEffects Own(FlatFunction f)
        => new(f.Instructions.Any(i => i is FlatLoad), f.Parameters.Any(p => p.Kind == FlatParameterKind.Output),
            f.Instructions.Any(i => i is FlatAllocate), f.HasLoop());
}
