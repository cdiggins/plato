// Lowers the loops over arrays and index ranges.
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Optimizer;

namespace Ara3D.Geometry.FlatIr.Lowering;

internal sealed partial class FunctionLowering
{
    /// <summary>A loop over 0 to <paramref name="count"/> - 1 that carries values from turn to turn. The test is at the end
    /// of a turn, after one test ahead of the first.</summary>
    /// <param name="before">Runs once before the first turn, if there is one.</param>
    /// <param name="turn">Emits a turn for an index and the values carried, and gives the values for the next.</param>
    /// <returns>The values carried after the last turn.</returns>
    private IReadOnlyList<DataValue> Count(FlatValue count, IReadOnlyList<DataValue> start, Action before,
        Func<FlatValue, IReadOnlyList<DataValue>, IReadOnlyList<DataValue>> turn)
    {
        var names = _names;
        var layouts = start.Select(s => s.Layout).ToList();
        var types = layouts.SelectMany(l => l.Leaves).ToArray();
        var body = _b.NewBlock(types.Prepend(FlatType.I32).ToArray());
        var end = _b.NewBlock(types);
        var first = _b.NewBlock();
        FlatValue[] Leaves(IEnumerable<DataValue> values) => values.SelectMany(_b.LeavesOf).ToArray();
        IReadOnlyList<DataValue> Carried(IEnumerable<FlatValue> leaves)
        {
            var rest = leaves.ToList();
            return layouts.Select(l =>
            {
                var value = ValueCode.FromLeaves(l, rest.Take(l.Leaves.Count).ToList());
                rest.RemoveRange(0, l.Leaves.Count);
                return value;
            }).ToList();
        }

        _b.Branch(_b.Binary(FlatBinaryOp.ILt, _b.Integer(0), count), new FlatEdge(first, Array.Empty<FlatValue>()), new(end, Leaves(start)));
        _b.Begin(first);
        before();
        _b.Jump(body, Leaves(start).Prepend(_b.Integer(0)).ToArray());

        _b.Begin(body);
        var index = _b.ParametersOf(body)[0];
        var next = Leaves(turn(index, Carried(_b.ParametersOf(body).Skip(1))).Select((v, i) => Converted(v, layouts[i])));
        var after = _b.Binary(FlatBinaryOp.IAdd, index, _b.Integer(1));
        _b.Branch(_b.Binary(FlatBinaryOp.ILt, after, count), new FlatEdge(body, next.Prepend(after).ToArray()), new(end, next));
        _b.Begin(end);
        _names = names;
        return Carried(_b.ParametersOf(end));
    }

    private FlatValue NotNegative(FlatValue n)
    {
        var end = _b.NewBlock(FlatType.I32);
        _b.Branch(_b.Binary(FlatBinaryOp.ILt, _b.Integer(0), n), new FlatEdge(end, new[] { n }), new(end, new[] { _b.Integer(0) }));
        _b.Begin(end);
        return _b.ParametersOf(end)[0];
    }

    /// <summary>What a loop goes through: its length, and its element at an index.</summary>
    private sealed record Sequence(FlatValue Count, Func<FlatValue, DataValue> At);

    private Sequence Of(ArrayValue array) => new(array.Count, i => ElementOf(array, i));

    private Sequence Indices(FlatValue n) => new(NotNegative(n), i => new ScalarValue(_layouts.Integer, i));

    private Sequence Source(PlatoValue value)
        => value is ArrayValue a ? Of(a) : throw Unsupported($"a loop over {Describe(value)}");

    private DataValue Mapped(Sequence source, Func<FlatValue, DataValue> element, PlatoLayout layout, Action before)
    {
        // The array has the length of the source, and each element is stored once, so nothing reads it before it is whole.
        var data = _b.Allocate(source.Count, layout.Size);
        Count(source.Count, Array.Empty<DataValue>(), before, (i, _) =>
        {
            _b.StoreValue(Converted(element(i), layout), _b.Element(data, i, layout.Size));
            return Array.Empty<DataValue>();
        });
        return new ArrayValue(_layouts.ArrayOf(layout), data, source.Count);
    }

    private DataValue Reduced(Sequence source, DataValue seed, FunctionValue step, Action before)
        => Count(source.Count, new[] { seed }, before, (i, sum) => new[] { Applied(step, new PlatoValue[] { sum[0], source.At(i) }) })[0];

    // Whether all elements pass, or any does. The first that settles it is the last that is tested.
    private DataValue Tested(bool all, Sequence source, Func<FunctionValue> test, Action before)
    {
        var names = _names;
        var (body, first) = (_b.NewBlock(FlatType.I32), _b.NewBlock());
        var (next, end) = (_b.NewBlock(), _b.NewBlock(FlatType.I1));
        FlatEdge To(int block, params FlatValue[] values) => new(block, values);
        _b.Branch(_b.Binary(FlatBinaryOp.ILt, _b.Integer(0), source.Count), To(first), To(end, _b.Boolean(all)));
        _b.Begin(first);
        before();
        _b.Jump(body, _b.Integer(0));
        _b.Begin(body);
        var index = _b.ParametersOf(body)[0];
        var passed = Scalar(Applied(test(), new[] { source.At(index) }), FlatType.I1);
        var settled = To(end, _b.Boolean(!all));
        _b.Branch(passed, all ? To(next) : settled, all ? settled : To(next));
        _b.Begin(next);
        var after = _b.Binary(FlatBinaryOp.IAdd, index, _b.Integer(1));
        _b.Branch(_b.Binary(FlatBinaryOp.ILt, after, source.Count), To(body, after), To(end, _b.Boolean(all)));
        _b.Begin(end);
        _names = names;
        return new ScalarValue(_layouts.Boolean, _b.ParametersOf(end)[0]);
    }

    private FunctionValue Function(TirNode node)
        => Expression(node) as FunctionValue ?? throw Unsupported("a loop whose function is not known here");

    private PlatoLayout ResultOf(FunctionValue f)
        => _layouts.TryGet(f.Type.TypeArgs.LastOrDefault()) ?? _layouts.TryGet(f.Lambda.Body.Type) ?? throw Unsupported("a loop whose element type is open");

    /// <summary>A loop that the optimizer made of a call. Its stages are the maps it merged into the source.</summary>
    private DataValue LoweredLoop(TirLoweredLoop loop)
    {
        var sources = loop.Sources.Select(Expression).ToList();
        void Before() => Statements(loop.Hoisted);
        // The functions are read in the turn, where the names hoisted out of it have values.
        FunctionValue Fn() => Function(loop.Fn);
        Sequence Main()
        {
            var source = loop.IndexSource ? Indices(Scalar(sources[0], FlatType.I32)) : Source(sources[0]);
            return loop.SourceStages.Count == 0 ? source
                : new(source.Count, i => loop.SourceStages.Aggregate(source.At(i), (x, stage) => Applied(Function(stage), new[] { x })));
        }
        PlatoLayout Element() => _layouts.TryGet(loop.ElemType) ?? _layouts.TryGet(loop.Type?.TypeArgs.LastOrDefault()) ?? ResultOf(Fn());

        switch (loop.Kind)
        {
            case "Map":
                var mapped = Main();
                return Mapped(mapped, i => Applied(Fn(), new[] { mapped.At(i) }), Element(), Before);
            case "MapIdx":
                var indexed = Main();
                return Mapped(indexed, i => Applied(Fn(), new[] { indexed.At(i), new ScalarValue(_layouts.Integer, i) }), Element(), Before);
            case "MapRange":
                var range = Indices(Scalar(sources[0], FlatType.I32));
                return Mapped(range, i => Applied(Fn(), new[] { range.At(i) }), Element(), Before);
            case "Zip2":
                var (left, right) = (Source(sources[0]), Source(sources[1]));
                var shorter = Shorter(left.Count, right.Count);
                return Mapped(new(shorter, left.At), i => Applied(Fn(), new[] { left.At(i), right.At(i) }), Element(), Before);
            case "Reduce":
                var seed = Data(Expression(loop.Seed));
                if (_layouts.TryGet(loop.Type) is { } total)
                    seed = Converted(seed, total);
                var reduced = Main();
                return Count(reduced.Count, new[] { seed }, Before, (i, sum) => new[] { Applied(Fn(), new PlatoValue[] { sum[0], reduced.At(i) }) })[0];
            case "All" or "Any":
                return Tested(loop.Kind == "All", Main(), Fn, Before);
            default:
                throw Unsupported($"a loop of the kind {loop.Kind}");
        }
    }

    private FlatValue Shorter(FlatValue a, FlatValue b)
    {
        var end = _b.NewBlock(FlatType.I32);
        _b.Branch(_b.Binary(FlatBinaryOp.ILt, a, b), new FlatEdge(end, new[] { a }), new(end, new[] { b }));
        _b.Begin(end);
        return _b.ParametersOf(end)[0];
    }

    // A call of a native array function that the optimizer left as it was.
    private DataValue LoopCall(string kind, TirCall call)
    {
        var source = Expression(call.Args[0]);
        switch (kind)
        {
            case "MapRange":
                var range = Indices(Scalar(source, FlatType.I32));
                var make = Function(call.Args[1]);
                return Mapped(range, i => Applied(make, new[] { range.At(i) }), ResultOf(make), () => { });
            default:
                var seed = Data(Expression(call.Args[1]));
                if (_layouts.TryGet(call.Type) is { } total)
                    seed = Converted(seed, total);
                return Reduced(Source(source), seed, Function(call.Args[2]), () => { });
        }
    }
}
