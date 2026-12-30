// Orders the functions of a module so that callees come first.
namespace Ara3D.Geometry.FlatIr;

/// <summary>Functions that call one another in a circle, or one function alone. <see cref="IsRecursive"/> says whether a
/// call can come back to where it started.</summary>
public sealed record FlatCallGroup(IReadOnlyList<FlatFunction> Functions, bool IsRecursive);

public static class FlatCallGraph
{
    /// <summary>The functions of a module in groups, each after the groups it calls (Tarjan's strongly connected
    /// components). The members of a group are in order of name.</summary>
    public static IReadOnlyList<FlatCallGroup> Groups(FlatModule module)
    {
        var groups = new List<FlatCallGroup>();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        var low = new Dictionary<string, int>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        var onStack = new HashSet<string>(StringComparer.Ordinal);

        void Visit(string name)
        {
            index[name] = low[name] = index.Count;
            stack.Push(name);
            onStack.Add(name);
            foreach (var callee in module[name].Callees)
                if (!index.ContainsKey(callee))
                {
                    Visit(callee);
                    low[name] = Math.Min(low[name], low[callee]);
                }
                else if (onStack.Contains(callee))
                    low[name] = Math.Min(low[name], index[callee]);
            if (low[name] != index[name])
                return;
            var members = new List<string>();
            do
            {
                members.Add(stack.Pop());
                onStack.Remove(members[^1]);
            } while (members[^1] != name);
            members.Sort(StringComparer.Ordinal);
            groups.Add(new(members.Select(m => module[m]).ToList(), members.Count > 1 || module[name].Callees.Contains(name)));
        }

        foreach (var f in module.Functions)
            if (!index.ContainsKey(f.Name))
                Visit(f.Name);
        return groups;
    }
}
