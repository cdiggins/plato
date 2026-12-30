// Finds what is malformed in flat functions.
namespace Ara3D.Geometry.FlatIr;

/// <summary>Checks that every value is defined once and before its uses on every path, that types and argument counts
/// agree, that calls name functions of the module, and that a function writes only to its own memory and its outputs.</summary>
public static class FlatVerifier
{
    /// <exception cref="InvalidOperationException">The module is malformed. The message lists why.</exception>
    public static FlatModule Verified(this FlatModule module)
    {
        var errors = module.Errors();
        return errors.Count == 0 ? module : throw new InvalidOperationException("Malformed flat IR:\n" + string.Join("\n", errors.Take(20)));
    }

    public static IReadOnlyList<string> Errors(this FlatModule module)
        => module.Functions.SelectMany(f => new FunctionCheck(module, f).Run()).ToList();

    private sealed class FunctionCheck
    {
        private readonly FlatModule _module;
        private readonly FlatFunction _f;
        private readonly List<string> _errors = new();
        private readonly Dictionary<int, (FlatType Type, int Block, int Position)> _definitions = new();
        private readonly Dictionary<int, FlatBlock> _blocks = new();
        private FlatDominators? _dominators;
        private IReadOnlyDictionary<int, FlatPointerRoot> _roots = new Dictionary<int, FlatPointerRoot>();

        public FunctionCheck(FlatModule module, FlatFunction f) => (_module, _f) = (module, f);

        private void Require(bool condition, string where, string message)
        {
            if (!condition)
                _errors.Add($"{_f.Name}: {where}: {message}");
        }

        public IReadOnlyList<string> Run()
        {
            if (_f.Blocks.Count == 0)
                return new[] { $"{_f.Name}: there is no block" };
            foreach (var b in _f.Blocks)
                Require(_blocks.TryAdd(b.Id, b), $"b{b.Id}", "two blocks have this number");
            CheckSignature();
            CollectDefinitions();
            foreach (var b in _f.Blocks)
                foreach (var edge in b.Terminator.Edges)
                    CheckEdge(b, edge);
            // Dominance has no meaning on a graph with edges to nowhere.
            if (_errors.Count > 0)
                return _errors;
            _dominators = new FlatDominators(_f);
            _roots = FlatPointers.Roots(_f);
            foreach (var b in _f.Blocks)
                if (_dominators.IsReachable(b.Id))
                    CheckBlock(b);
                else
                    Require(false, $"b{b.Id}", "nothing reaches it");
            return _errors;
        }

        private void CheckSignature()
        {
            Require(!_f.Name.Any(c => c is '"' or '\\' || char.IsControl(c)), "name", "it has a quote, a backslash or a control character");
            Require(_f.Blocks[0].Parameters.Count == 0, "the first block", "nothing gives its parameters values");
            foreach (var p in _f.Parameters)
                Require(p.Kind == FlatParameterKind.Value ? p.Bytes == 0 : p.Value.Type == FlatType.Pointer && p.Bytes >= 0, p.Value.ToString(), "only a pointer parameter describes memory");
            if (_f.IsEntry)
                Require(_f.Results.Count == 0 && _f.Parameters.All(p => p.Value.Type == FlatType.Pointer), "signature", "an entry takes pointers and returns nothing");
        }

        private void Define(FlatValue v, int block, int position)
            => Require(_definitions.TryAdd(v.Id, (v.Type, block, position)), v.ToString(), "it is defined twice");

        private void CollectDefinitions()
        {
            foreach (var p in _f.Parameters)
                Define(p.Value, _f.Blocks[0].Id, -1);
            foreach (var b in _f.Blocks)
            {
                foreach (var p in b.Parameters)
                    Define(p, b.Id, -1);
                for (var i = 0; i < b.Instructions.Count; i++)
                    foreach (var r in b.Instructions[i].Results)
                        Define(r, b.Id, i);
            }
        }

        private void CheckEdge(FlatBlock from, FlatEdge edge)
        {
            var where = $"the end of b{from.Id}";
            if (!_blocks.TryGetValue(edge.Block, out var target))
            {
                Require(false, where, $"there is no b{edge.Block}");
                return;
            }
            Require(target != _f.Blocks[0], where, "nothing may jump to the first block");
            CheckTypes(where, target.Parameters.Select(p => p.Type), edge.Arguments);
        }

        private void CheckTypes(string where, IEnumerable<FlatType> expected, IReadOnlyList<FlatValue> actual)
        {
            var types = expected.ToList();
            Require(types.SequenceEqual(actual.Select(a => a.Type)), where,
                $"it takes ({string.Join(", ", types)}) and is given ({string.Join(", ", actual.Select(a => a.Type))})");
        }

        private void CheckUse(FlatValue v, int block, int position)
        {
            var where = $"b{block}";
            if (!_definitions.TryGetValue(v.Id, out var d))
            {
                Require(false, where, $"{v} is not defined");
                return;
            }
            Require(d.Type == v.Type, where, $"{v} is {d.Type} and is used as {v.Type}");
            Require(d.Block == block ? d.Position < position : _dominators!.IsReachable(d.Block) && _dominators.Dominates(d.Block, block), where, $"{v} is used where it may not be defined");
        }

        private void CheckBlock(FlatBlock b)
        {
            for (var i = 0; i < b.Instructions.Count; i++)
            {
                foreach (var operand in b.Instructions[i].Operands)
                    CheckUse(operand, b.Id, i);
                CheckInstruction(b.Instructions[i], $"b{b.Id}, instruction {i}");
            }
            var end = b.Instructions.Count;
            foreach (var v in b.Terminator.Operands)
            {
                CheckUse(v, b.Id, end);
                CheckLeaves(v, $"the end of b{b.Id}");
            }
            if (b.Terminator is FlatBranch branch)
                Require(branch.Condition.Type == FlatType.I1, $"b{b.Id}", "a branch needs a Boolean");
            if (b.Terminator is FlatReturn r)
                CheckTypes($"the return of b{b.Id}", _f.Results, r.Values);
        }

        private void CheckWritable(FlatValue pointer, string where)
            => Require(_roots.TryGetValue(pointer.Id, out var root) && root.Memory != FlatMemory.Finished, where, $"it writes to memory that is read only, through {pointer}");

        // The address of memory that ends with the call, or that is still being filled, may only be given to a call.
        private void CheckLeaves(FlatValue v, string where)
            => Require(!_roots.TryGetValue(v.Id, out var root) || root.Memory is FlatMemory.Allocation or FlatMemory.Finished, where, $"the address {v} of a slot or an output leaves the function");

        private void CheckOutputs(FlatFunction callee, IReadOnlyList<FlatValue> arguments, string where)
        {
            for (var i = 0; i < Math.Min(callee.Parameters.Count, arguments.Count); i++)
            {
                if (callee.Parameters[i].Kind != FlatParameterKind.Output)
                    continue;
                CheckWritable(arguments[i], where);
                for (var j = 0; j < arguments.Count; j++)
                    Require(i == j || !_roots.TryGetValue(arguments[j].Id, out var other) || other != _roots.GetValueOrDefault(arguments[i].Id), where,
                        $"{arguments[i]} is an output, and {arguments[j]} points to the same memory");
            }
        }

        private void CheckInstruction(FlatInstruction instruction, string where)
        {
            void Types(FlatType result, params FlatType[] operands)
            {
                CheckTypes(where, operands, instruction.Operands);
                Require(instruction.Results[0].Type == result, where, $"the result is {result}, not {instruction.Results[0].Type}");
            }
            switch (instruction)
            {
                case FlatConstant c:
                    Require(c.Result.Type switch
                    {
                        FlatType.F64 => true,
                        FlatType.I32 => c.Bits == (int)c.Bits,
                        FlatType.I1 => c.Bits is 0 or 1,
                        _ => c.Bits == 0,
                    }, where, $"{c.Bits} is no {c.Result.Type}");
                    break;
                case FlatUnary u:
                    Types(u.Op.Result(), u.Op.Operand());
                    break;
                case FlatBinary b:
                    Types(b.Op.Result(), b.Op.Operand(), b.Op.Operand());
                    break;
                case FlatMath m:
                    Types(FlatType.F64, Enumerable.Repeat(FlatType.F64, m.Function.Arity()).ToArray());
                    break;
                case FlatLoad l:
                    Require(l.Pointer.Type == FlatType.Pointer && l.Offset >= 0, where, "a load needs a pointer and an offset that is not negative");
                    break;
                case FlatStore s:
                    Require(s.Pointer.Type == FlatType.Pointer && s.Offset >= 0, where, "a store needs a pointer and an offset that is not negative");
                    CheckWritable(s.Pointer, where);
                    CheckLeaves(s.Value, where);
                    break;
                case FlatOffset:
                    Types(FlatType.Pointer, FlatType.Pointer);
                    break;
                case FlatElement e:
                    Types(FlatType.Pointer, FlatType.Pointer, FlatType.I32);
                    Require(e.Stride > 0, where, "the stride must be positive");
                    break;
                case FlatStackSlot s:
                    Types(FlatType.Pointer);
                    Require(s.Bytes > 0, where, "the size must be positive");
                    break;
                case FlatAllocate a:
                    Types(FlatType.Pointer, FlatType.I32);
                    Require(a.Stride > 0, where, "the stride must be positive");
                    break;
                case FlatCall c:
                    var callee = _module.Find(c.Callee);
                    Require(callee != null, where, $"there is no function {c.Callee}");
                    if (callee == null)
                        break;
                    Require(!callee.IsEntry, where, "only a host calls an entry");
                    CheckTypes(where, callee.Parameters.Select(p => p.Value.Type), c.Arguments);
                    CheckOutputs(callee, c.Arguments, where);
                    Require(callee.Results.SequenceEqual(c.Returned.Select(r => r.Type)), where, $"the results of {c.Callee} have other types");
                    break;
                default:
                    Require(false, where, $"unknown instruction {instruction.GetType().Name}");
                    break;
            }
        }
    }
}
