// Turns a foreach over n.Range into a loop that counts to n, without making the array of integers.
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>
    /// <see cref="SymbolFactory"/> resolves <c>foreach (var i in xs)</c> to
    /// <c>{ items = xs; count = items.Count; index = 0; while (index &lt; count) { i = items[index]; ... } }</c>. Where the checker chose for
    /// xs a function that is <c>Range(n: Integer) => MapRange(n, i => i)</c>, with the intrinsic MapRange, the count is n (a negative one
    /// gives no iterations) and the element is the index. The body of that function is therefore part of its <see cref="DeclarationShape"/>.
    /// </summary>
    public static class CountedForEach
    {
        public static TirBlock Rewrite(TirBlock block)
        {
            if (block.Statements.Count != 4
                || block.Statements[0] is not TirLet { Def: { IsForEachItems: true }, Value: TirCall { Args: { Count: 1 } args } range }
                || !CountsFromZero(range.Callee)
                || block.Statements[1] is not TirLet count
                || block.Statements[2] is not TirLet index
                || block.Statements[3] is not TirLoop { Body: TirBlock turn } loop
                || turn.Statements.FirstOrDefault() is not TirLet element)
                return block;
            var each = new TirLet(element.Def, new TirVariable(index.Def, index.Def.Type, element.Origin), element.Type, element.Origin);
            return new TirBlock(new TirNode[]
            {
                new TirLet(count.Def, args[0], count.Type, count.Origin),
                index,
                new TirLoop(loop.Condition, new TirBlock(turn.Statements.Skip(1).Prepend(each).ToList(), turn.Origin), loop.Origin),
            }, block.Origin);
        }

        private static bool CountsFromZero(FunctionDef f)
            => f is { Name: "Range", Parameters: { Count: 1 } }
               && f.Parameters[0].Type?.Name == "Integer"
               && f.Body is FunctionCall { Function: FunctionGroupRefSymbol { Name: "MapRange" } group, Args: { Count: 2 } args }
               && IsIntrinsic(group.Def)
               && Is(args[0], f.Parameters[0])
               && args[1] is Lambda { Function: { Parameters: { Count: 1 } } identity }
               && Is(identity.Body, identity.Parameters[0]);

        private static bool IsIntrinsic(FunctionGroupDef group)
            => group.Functions.All(f => f.Body == null);

        private static bool Is(Symbol s, ParameterDef p)
            => s is ParameterRefSymbol r && r.Def == p;
    }
}
