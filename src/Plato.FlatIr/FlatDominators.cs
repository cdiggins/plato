// Finds which blocks lie on every path to a block.
namespace Ara3D.Geometry.FlatIr;

/// <summary>The dominator tree of a function whose edges all lead to blocks that exist (Cooper, Harvey and Kennedy,
/// "A Simple, Fast Dominance Algorithm").</summary>
public sealed class FlatDominators
{
    // Blocks by number, in reverse postorder: a block comes after the block that immediately dominates it.
    private readonly Dictionary<int, int> _position = new();
    private readonly int[] _immediate;

    public FlatDominators(FlatFunction f)
    {
        var order = f.ReversePostorder();
        for (var i = 0; i < order.Count; i++)
            _position[order[i].Id] = i;
        var predecessors = order.Select(_ => new List<int>()).ToArray();
        for (var i = 0; i < order.Count; i++)
            foreach (var edge in order[i].Terminator.Edges)
                predecessors[_position[edge.Block]].Add(i);

        _immediate = Enumerable.Repeat(-1, order.Count).ToArray();
        _immediate[0] = 0;
        for (var changed = true; changed;)
        {
            changed = false;
            for (var i = 1; i < order.Count; i++)
            {
                var best = -1;
                foreach (var p in predecessors[i])
                    if (_immediate[p] >= 0)
                        best = best < 0 ? p : Common(best, p);
                changed |= _immediate[i] != best;
                _immediate[i] = best;
            }
        }
    }

    public bool IsReachable(int block) => _position.ContainsKey(block);

    /// <summary>Whether every path from the start to <paramref name="block"/> goes through <paramref name="other"/>.
    /// A block dominates itself. Both must be reachable.</summary>
    public bool Dominates(int other, int block)
    {
        var target = _position[other];
        var at = _position[block];
        while (at > target)
            at = _immediate[at];
        return at == target;
    }

    private int Common(int a, int b)
    {
        while (a != b)
            if (a > b) a = _immediate[a];
            else b = _immediate[b];
        return a;
    }
}
