// Builds one flat function, block by block.
namespace Ara3D.Geometry.FlatIr;

/// <summary>A cursor over a function under construction. Instructions go to the current block. When a block has ended,
/// <see cref="IsReachable"/> is false until <see cref="Begin"/> starts another.</summary>
public sealed class FlatFunctionBuilder
{
    private sealed class Draft
    {
        public required IReadOnlyList<FlatValue> Parameters;
        public readonly List<FlatInstruction> Instructions = new();
        public FlatTerminator? Terminator;
    }

    private readonly List<Draft> _blocks = new();
    private readonly List<FlatParameter> _parameters = new();
    private readonly List<FlatInstruction> _slots = new();
    private readonly Dictionary<(FlatType, long), FlatValue> _constants = new();
    private readonly List<FlatInstruction> _constantCode = new();
    private int _nextValue;
    private int _current;

    public FlatFunctionBuilder() => _current = NewBlock();

    /// <summary>The block that instructions go to, for a later <see cref="Begin"/>.</summary>
    public int Current => _current;

    public bool IsReachable => _blocks[_current].Terminator == null;

    private FlatValue New(FlatType type) => new(_nextValue++, type);

    public FlatValue Parameter(FlatType type, FlatParameterKind kind = FlatParameterKind.Value, int bytes = 0)
    {
        var value = New(type);
        _parameters.Add(new(value, kind, bytes));
        return value;
    }

    // --- blocks ---

    public int NewBlock(params FlatType[] parameters)
    {
        _blocks.Add(new Draft { Parameters = parameters.Select(New).ToList() });
        return _blocks.Count - 1;
    }

    public IReadOnlyList<FlatValue> ParametersOf(int block) => _blocks[block].Parameters;

    public void Begin(int block) => _current = block;

    private void End(FlatTerminator terminator)
    {
        if (!IsReachable)
            throw new InvalidOperationException($"Block {_current} has already ended.");
        _blocks[_current].Terminator = terminator;
    }

    public void Jump(int block, params FlatValue[] arguments) => End(new FlatJump(new(block, arguments)));

    public void Branch(FlatValue condition, int ifTrue, int ifFalse)
        => Branch(condition, new(ifTrue, Array.Empty<FlatValue>()), new FlatEdge(ifFalse, Array.Empty<FlatValue>()));

    public void Branch(FlatValue condition, FlatEdge ifTrue, FlatEdge ifFalse)
        => End(new FlatBranch(condition, ifTrue, ifFalse));

    public void Return(params FlatValue[] values) => End(new FlatReturn(values));

    // --- instructions ---

    private void Append(FlatInstruction instruction)
    {
        if (!IsReachable)
            throw new InvalidOperationException($"Block {_current} has already ended.");
        _blocks[_current].Instructions.Add(instruction);
    }

    private FlatValue Define(FlatType type, Func<FlatValue, FlatInstruction> make)
    {
        var result = New(type);
        Append(make(result));
        return result;
    }

    /// <summary>A constant, defined once at the start of the function however often it is asked for.</summary>
    private FlatValue Constant(FlatType type, long bits)
    {
        if (_constants.TryGetValue((type, bits), out var known))
            return known;
        var result = New(type);
        _constantCode.Add(new FlatConstant(result, bits));
        return _constants[(type, bits)] = result;
    }

    public FlatValue Number(double value) => Constant(FlatType.F64, BitConverter.DoubleToInt64Bits(value));
    public FlatValue Integer(int value) => Constant(FlatType.I32, value);
    public FlatValue Boolean(bool value) => Constant(FlatType.I1, value ? 1 : 0);
    public FlatValue Null() => Constant(FlatType.Pointer, 0);

    public FlatValue Unary(FlatUnaryOp op, FlatValue x) => Define(op.Result(), r => new FlatUnary(r, op, x));
    public FlatValue Binary(FlatBinaryOp op, FlatValue a, FlatValue b) => Define(op.Result(), r => new FlatBinary(r, op, a, b));
    public FlatValue Math(FlatMathFunction f, params FlatValue[] xs) => Define(FlatType.F64, r => new FlatMath(r, f, xs));
    public FlatValue Load(FlatType type, FlatValue pointer, int offset = 0) => Define(type, r => new FlatLoad(r, pointer, offset));
    public void Store(FlatValue value, FlatValue pointer, int offset = 0) => Append(new FlatStore(value, pointer, offset));
    public FlatValue Offset(FlatValue pointer, int bytes) => bytes == 0 ? pointer : Define(FlatType.Pointer, r => new FlatOffset(r, pointer, bytes));
    public FlatValue Element(FlatValue pointer, FlatValue index, int stride) => Define(FlatType.Pointer, r => new FlatElement(r, pointer, index, stride));
    public FlatValue Allocate(FlatValue count, int stride) => Define(FlatType.Pointer, r => new FlatAllocate(r, count, stride));

    /// <summary>A stack slot at the start of the function, so that a loop around the caller does not take more.</summary>
    public FlatValue StackSlot(int bytes)
    {
        var result = New(FlatType.Pointer);
        _slots.Add(new FlatStackSlot(result, bytes));
        return result;
    }

    public IReadOnlyList<FlatValue> Call(string callee, IReadOnlyList<FlatType> results, IReadOnlyList<FlatValue> arguments)
    {
        var returned = results.Select(New).ToList();
        Append(new FlatCall(returned, callee, arguments));
        return returned;
    }

    // --- the finished function ---

    /// <summary>The function, without the blocks that nothing reaches and what only they use, and numbered in the order of its text, so that how it
    /// was built leaves no trace.</summary>
    /// <exception cref="InvalidOperationException">A block that can be reached has no end.</exception>
    public FlatFunction Build(string name, IReadOnlyList<FlatType> results, bool isEntry = false)
    {
        var order = new List<int>();
        var pending = new Stack<int>(new[] { 0 });
        var seen = new HashSet<int> { 0 };
        while (pending.TryPop(out var block))
        {
            order.Add(block);
            var end = _blocks[block].Terminator ?? throw new InvalidOperationException($"{name}: block {block} has no end.");
            foreach (var edge in end.Edges.Reverse())
                if (seen.Add(edge.Block))
                    pending.Push(edge.Block);
        }
        // The constants and slots that are used, in the order of their first use.
        var shared = _constantCode.Concat(_slots).ToDictionary(i => i.Results[0].Id);
        var start = order.SelectMany(id => _blocks[id].Instructions.SelectMany(i => i.Operands).Concat(_blocks[id].Terminator!.Operands))
            .Select(v => v.Id).Where(shared.ContainsKey).Distinct().Select(id => shared[id]);
        var blocks = order.Select(id => new FlatBlock(id, _blocks[id].Parameters,
            id == 0 ? start.Concat(_blocks[0].Instructions).ToList() : _blocks[id].Instructions, _blocks[id].Terminator!)).ToList();
        return new FlatFunction(name, _parameters.ToList(), results, blocks) { IsEntry = isEntry }.Renumbered();
    }
}
