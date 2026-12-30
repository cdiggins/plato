// Lowers the statements of a body.
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Optimizer;

namespace Ara3D.Geometry.FlatIr.Lowering;

internal sealed partial class FunctionLowering
{
    private static bool IsStatement(TirNode n)
        => n is TirBlock or TirReturn or TirIf or TirLoop or TirLet or TirInlineRegion or TirInlineExit or TirInlineBinding
            or TirGuardedLoop or TirLoweredLoop;

    private void Statements(IEnumerable<TirNode> statements)
    {
        foreach (var s in statements)
            Statement(s);
    }

    private void Statement(TirNode? statement)
    {
        // What follows a return is never run.
        if (statement == null || !_b.IsReachable)
            return;
        switch (statement)
        {
            case TirBlock block:
                Statements(block.Statements);
                return;
            case TirReturn r:
                if (_returnsTo == null)
                    _return(Expression(r.Value));
                else
                    GoTo(_returnsTo, Expression(r.Value));
                return;
            case TirLet let:
                _names = _names.SetItem(let.Def, Expression(let.Value));
                return;
            case TirInlineBinding binding:
                var bound = Expression(binding.Value);
                _names = _names.SetItem(binding.Def, bound is DataValue && _layouts.TryGet(binding.Def.Type) is { } layout ? Converted(bound, layout) : bound);
                return;
            case TirIf branch:
                If(branch);
                return;
            case TirLoop { Condition: TirLiteral { Value: true } } loop:
                Forever(loop.Body);
                return;
            case TirLoop loop:
                While(() => Expression(loop.Condition), loop.Body, loop.Condition, loop.Body);
                return;
            case TirGuardedLoop loop:
                While(() =>
                {
                    Statements(loop.Test.Statements);
                    return Expression(loop.Test.Value);
                }, loop.Body, loop.Children.ToArray());
                return;
            case TirInlineRegion region:
                Region(region);
                return;
            case TirInlineExit exit:
                GoTo(_regions.TryGetValue(exit.Result, out var end) ? end : throw Unsupported($"an exit from {exit.Result.Name}, which is not open"), Expression(exit.Value));
                return;
            case TirLoweredLoop loop:
                _names = _names.SetItem(loop.TempName, LoweredLoop(loop));
                return;
            default:
                Expression(statement);
                return;
        }
    }

    private void If(TirIf branch)
    {
        var (yes, no) = Split(Expression(branch.Condition));
        // After the condition, which may assign to names itself.
        var end = NewMeeting(null, branch.IfTrue, branch.IfFalse);
        var names = _names;
        _b.Begin(yes);
        Statement(branch.IfTrue);
        GoTo(end);
        _b.Begin(no);
        _names = names;
        Statement(branch.IfFalse);
        GoTo(end);
        // If both sides returned, nothing follows.
        if (_reached.Contains(end.Block))
            Arrive(end);
    }

    // Two new blocks, for the condition true and false.
    private (int Yes, int No) Split(PlatoValue condition)
    {
        var (yes, no) = (_b.NewBlock(), _b.NewBlock());
        _b.Branch(Scalar(condition, FlatType.I1), yes, no);
        return (yes, no);
    }

    private void While(Func<PlatoValue> condition, TirNode body, params TirNode[] parts)
    {
        var head = NewMeeting(null, parts);
        GoTo(head);
        Arrive(head);
        var (inside, after) = Split(condition());
        var names = _names;
        _b.Begin(inside);
        Statement(body);
        GoTo(head);
        _b.Begin(after);
        _names = names;
    }

    // Only a return leaves the loop, so nothing follows it.
    private void Forever(TirNode body)
    {
        var head = NewMeeting(null, body);
        GoTo(head);
        Arrive(head);
        Statement(body);
        GoTo(head);
    }

    private void Region(TirInlineRegion region)
    {
        var end = NewMeeting(_layouts[region.Result.Type], region.Body);
        // The same region can be open further out, when a function that takes a function is used within its own argument.
        var outer = _regions;
        _regions = _regions.SetItem(region.Result, end);
        Statement(region.Body);
        _regions = outer;
        // A path that ends without an exit leaves the result as C++ declares it.
        if (_b.IsReachable)
            GoTo(end, _b.Default(end.Result!));
        if (!_reached.Contains(end.Block))
            return;
        var result = Arrive(end)!;
        _names = _names.SetItem(region.Result, result);
    }
}
