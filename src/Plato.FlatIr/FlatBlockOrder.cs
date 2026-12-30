// Orders the blocks of a function from its start.
namespace Ara3D.Geometry.FlatIr;

public static class FlatBlockOrder
{
    /// <summary>The blocks that can be reached, each after every block on the way to it but for the ends of loops (reverse
    /// postorder). All edges must lead to blocks that exist.</summary>
    public static IReadOnlyList<FlatBlock> ReversePostorder(this FlatFunction f)
    {
        var blocks = f.Blocks.ToDictionary(b => b.Id);
        var seen = new HashSet<int> { f.Blocks[0].Id };
        var result = new List<FlatBlock>();
        var path = new Stack<(FlatBlock Block, int Next)>();
        path.Push((f.Blocks[0], 0));
        while (path.TryPop(out var top))
        {
            var edges = top.Block.Terminator.Edges;
            if (top.Next == edges.Count)
            {
                result.Add(top.Block);
                continue;
            }
            path.Push((top.Block, top.Next + 1));
            var target = edges[top.Next].Block;
            if (seen.Add(target))
                path.Push((blocks[target], 0));
        }
        result.Reverse();
        return result;
    }

    /// <summary>Whether a block can be reached from itself.</summary>
    public static bool HasLoop(this FlatFunction f)
    {
        var order = f.ReversePostorder();
        var position = order.Select((b, i) => (b.Id, i)).ToDictionary(p => p.Id, p => p.i);
        return order.Any(b => b.Terminator.Edges.Any(e => position[e.Block] <= position[b.Id]));
    }
}
