// Prints flat functions as LLVM IR text.
using System.Text;
using Ara3D.Geometry.FlatIr;

namespace Ara3D.Geometry.LlvmWriter;

/// <summary>Whether a module defines a function for others, or only holds a copy of its body for the inliner.</summary>
public enum LlvmLinkage { External, Copy }

/// <summary>
/// Prints the functions of one flat module, whose effects decide the attributes: an attribute is printed only when the
/// verifier or <see cref="FlatEffects"/> establishes it. No operation has a fast-math flag, and none may be contracted.
/// </summary>
/// <param name="symbol">The symbol of a function, given its name.</param>
public sealed class LlvmPrinter(FlatModule module, Func<string, string> symbol)
{
    private readonly IReadOnlyDictionary<string, FlatEffects> _effects = FlatEffects.Of(module);

    /// <summary>The module text of some functions, with declarations of what they call.</summary>
    public string Module(string triple, IReadOnlyList<(string Name, LlvmLinkage Linkage)> functions)
    {
        var sb = new StringBuilder();
        sb.Append($"target triple = \"{triple}\"\n\n").Append(LlvmRuntime.Declarations(functions.Select(f => module[f.Name])));
        // Functions with one body may have one symbol.
        var defined = functions.Select(f => symbol(f.Name)).ToHashSet(StringComparer.Ordinal);
        foreach (var callee in functions.SelectMany(f => module[f.Name].Callees).DistinctBy(symbol).Where(c => !defined.Contains(symbol(c))))
            sb.Append("declare ").Append(Head(module[callee], false)).Append('\n');
        foreach (var (name, linkage) in functions)
            sb.Append('\n').Append(Definition(module[name], linkage));
        return sb.ToString();
    }

    private static string Type(FlatType t)
        => t switch { FlatType.F64 => "double", FlatType.I32 => "i32", FlatType.I1 => "i1", _ => "ptr" };

    private static string ReturnType(IReadOnlyList<FlatType> types)
        => types.Count switch { 0 => "void", 1 => Type(types[0]), _ => $"{{ {string.Join(", ", types.Select(Type))} }}" };

    // Functions of a program call each other with the convention that has the most registers for floats. A host uses its own.
    private static string Convention(FlatFunction f) => f.IsEntry ? "" : "x86_64_sysvcc ";

    // An entry always takes the arena, so that a host can call each in the same way.
    private bool TakesArena(FlatFunction f) => f.IsEntry || _effects[f.Name].Allocates;

    private string Head(FlatFunction f, bool named)
    {
        string Parameter(FlatParameter p)
        {
            // Nothing writes to memory that is read only, and an output is reached in no other way, so neither has an alias
            // that matters.
            var promise = p.Kind switch { FlatParameterKind.ReadOnlyMemory => " noalias readonly", FlatParameterKind.Output => " noalias", _ => "" };
            return Type(p.Value.Type) + promise + (p.Bytes > 0 ? $" dereferenceable({p.Bytes})" : "") + (named ? $" {p.Value}" : "");
        }
        var parameters = f.Parameters.Select(Parameter);
        if (TakesArena(f))
            parameters = parameters.Append(named ? "ptr noalias %arena" : "ptr noalias");
        return $"{Convention(f)}{ReturnType(f.Results)} @\"{symbol(f.Name)}\"({string.Join(", ", parameters)}) {Attributes(f)}";
    }

    private string Attributes(FlatFunction f)
    {
        var e = _effects[f.Name];
        // The arena may call the host, about which nothing is known.
        if (e.Allocates)
            return "nounwind";
        var memory = e.Writes ? "memory(read, argmem: readwrite)" : e.Reads ? "memory(read)" : "memory(none)";
        return $"nounwind nofree nosync {(e.MayRunForever ? "" : "willreturn ")}{memory}";
    }

    private string Definition(FlatFunction f, LlvmLinkage linkage)
    {
        var word = linkage == LlvmLinkage.Copy ? "available_externally " : "";
        return $"define {word}{Head(f, true)}\n{{\n{new Body(this, f).Text()}}}\n";
    }

    private sealed class Body
    {
        private readonly LlvmPrinter _printer;
        private readonly FlatFunction _f;
        private readonly StringBuilder _text = new();
        private readonly Dictionary<int, string> _constants;
        private int _temporaries;

        public Body(LlvmPrinter printer, FlatFunction f)
        {
            (_printer, _f) = (printer, f);
            _constants = f.Instructions.OfType<FlatConstant>().ToDictionary(c => c.Result.Id, Literal);
        }

        private static string Literal(FlatConstant c)
            => c.Result.Type switch
            {
                FlatType.F64 => $"0x{c.Bits:X16}",
                FlatType.I32 => c.Bits.ToString(System.Globalization.CultureInfo.InvariantCulture),
                FlatType.I1 => c.Bits == 1 ? "true" : "false",
                _ => "null",
            };

        private string V(FlatValue v) => _constants.TryGetValue(v.Id, out var literal) ? literal : v.ToString();
        private string Typed(FlatValue v) => $"{Type(v.Type)} {V(v)}";
        private string Temporary() => $"%t{_temporaries++}";
        private void Line(string line) => _text.Append("  ").Append(line).Append('\n');

        // A branch whose two edges lead to one block chooses values, which LLVM writes as selects before a plain jump.
        private static bool IsChoice(FlatTerminator t) => t is FlatBranch b && b.IfTrue.Block == b.IfFalse.Block;

        private static string Chosen(int block, int parameter) => $"%c{block}.{parameter}";

        public string Text()
        {
            var incoming = _f.Blocks.ToDictionary(b => b.Id, _ => new List<(int From, IReadOnlyList<string> Values)>());
            foreach (var b in _f.Blocks)
                if (IsChoice(b.Terminator))
                    incoming[b.Terminator.Edges[0].Block].Add((b.Id, b.Terminator.Edges[0].Arguments.Select((_, i) => Chosen(b.Id, i)).ToList()));
                else
                    foreach (var e in b.Terminator.Edges)
                        incoming[e.Block].Add((b.Id, e.Arguments.Select(V).ToList()));
            foreach (var b in _f.Blocks)
            {
                _text.Append($"b{b.Id}:\n");
                for (var i = 0; i < b.Parameters.Count; i++)
                    Line($"{b.Parameters[i]} = phi {Type(b.Parameters[i].Type)} {string.Join(", ", incoming[b.Id].Select(e => $"[ {e.Values[i]}, %b{e.From} ]"))}");
                foreach (var instruction in b.Instructions)
                    Instruction(instruction);
                End(b);
            }
            return _text.ToString();
        }

        private void End(FlatBlock block)
        {
            switch (block.Terminator)
            {
                case FlatJump j:
                    Line($"br label %b{j.Target.Block}");
                    return;
                case FlatBranch b when IsChoice(b):
                    for (var i = 0; i < b.IfTrue.Arguments.Count; i++)
                        Line($"{Chosen(block.Id, i)} = select i1 {V(b.Condition)}, {Typed(b.IfTrue.Arguments[i])}, {Typed(b.IfFalse.Arguments[i])}");
                    Line($"br label %b{b.IfTrue.Block}");
                    return;
                case FlatBranch b:
                    Line($"br i1 {V(b.Condition)}, label %b{b.IfTrue.Block}, label %b{b.IfFalse.Block}");
                    return;
                case FlatReturn { Values.Count: 0 }:
                    Line("ret void");
                    return;
                case FlatReturn { Values.Count: 1 } r:
                    Line($"ret {Typed(r.Values[0])}");
                    return;
                case FlatReturn r:
                    var (type, all) = (ReturnType(_f.Results), "poison");
                    for (var i = 0; i < r.Values.Count; i++)
                    {
                        var next = Temporary();
                        Line($"{next} = insertvalue {type} {all}, {Typed(r.Values[i])}, {i}");
                        all = next;
                    }
                    Line($"ret {type} {all}");
                    return;
            }
        }

        private void Instruction(FlatInstruction instruction)
        {
            switch (instruction)
            {
                case FlatConstant:
                    return;
                case FlatUnary u:
                    Line($"{u.Result} = {Unary(u)}");
                    return;
                case FlatBinary { Op: FlatBinaryOp.IShl or FlatBinaryOp.IShr } s:
                    var count = Temporary();
                    Line($"{count} = and i32 {V(s.Right)}, 31");
                    Line($"{s.Result} = {(s.Op == FlatBinaryOp.IShl ? "shl" : "ashr")} i32 {V(s.Left)}, {count}");
                    return;
                case FlatBinary b:
                    Line($"{b.Result} = {Operation(b.Op)} {Typed(b.Left)}, {V(b.Right)}");
                    return;
                case FlatMath m:
                    Line($"{m.Result} = call double @{LlvmRuntime.Name(m.Function)}({string.Join(", ", m.Arguments.Select(Typed))}) nobuiltin");
                    return;
                case FlatLoad l when l.Result.Type == FlatType.I1:
                    var stored = Temporary();
                    Line($"{stored} = load i8, ptr {Address(l.Pointer, l.Offset)}, align 1");
                    Line($"{l.Result} = icmp ne i8 {stored}, 0");
                    return;
                case FlatLoad l:
                    Line($"{l.Result} = load {Type(l.Result.Type)}, ptr {Address(l.Pointer, l.Offset)}, align {l.Result.Type.Bytes()}");
                    return;
                case FlatStore s when s.Value.Type == FlatType.I1:
                    var wide = Temporary();
                    Line($"{wide} = zext i1 {V(s.Value)} to i8");
                    Line($"store i8 {wide}, ptr {Address(s.Pointer, s.Offset)}, align 1");
                    return;
                case FlatStore s:
                    Line($"store {Typed(s.Value)}, ptr {Address(s.Pointer, s.Offset)}, align {s.Value.Type.Bytes()}");
                    return;
                case FlatOffset o:
                    Line($"{o.Result} = getelementptr inbounds i8, ptr {V(o.Pointer)}, i64 {o.Bytes}");
                    return;
                case FlatElement e:
                    var index = Temporary();
                    Line($"{index} = sext i32 {V(e.Index)} to i64");
                    Line($"{e.Result} = getelementptr inbounds [{e.Stride} x i8], ptr {V(e.Pointer)}, i64 {index}");
                    return;
                case FlatStackSlot s:
                    Line($"{s.Result} = alloca [{s.Bytes} x i8], align 8");
                    return;
                case FlatAllocate a:
                    var (number, bytes) = (Temporary(), Temporary());
                    Line($"{number} = sext i32 {V(a.Count)} to i64");
                    Line($"{bytes} = mul nsw i64 {number}, {a.Stride}");
                    Line($"{a.Result} = call ptr @{LlvmRuntime.Allocate}(ptr %arena, i64 {bytes})");
                    return;
                case FlatCall c:
                    Call(c);
                    return;
                default:
                    throw new ArgumentException($"Unknown instruction {instruction.GetType().Name}.");
            }
        }

        private string Address(FlatValue pointer, int offset)
        {
            if (offset == 0)
                return V(pointer);
            var address = Temporary();
            Line($"{address} = getelementptr inbounds i8, ptr {V(pointer)}, i64 {offset}");
            return address;
        }

        private void Call(FlatCall c)
        {
            var callee = _printer.Module(c.Callee);
            var arguments = c.Arguments.Select(Typed);
            if (_printer.TakesArena(callee))
                arguments = arguments.Append("ptr %arena");
            var type = ReturnType(callee.Results);
            var call = $"call {Convention(callee)}{type} @\"{_printer.Symbol(c.Callee)}\"({string.Join(", ", arguments)})";
            if (c.Returned.Count < 2)
            {
                Line(c.Returned.Count == 0 ? call : $"{c.Returned[0]} = {call}");
                return;
            }
            var all = Temporary();
            Line($"{all} = {call}");
            for (var i = 0; i < c.Returned.Count; i++)
                Line($"{c.Returned[i]} = extractvalue {type} {all}, {i}");
        }

        private string Unary(FlatUnary u)
            => u.Op switch
            {
                FlatUnaryOp.FNeg => $"fneg double {V(u.Operand)}",
                FlatUnaryOp.FSqrt => $"call double @llvm.sqrt.f64(double {V(u.Operand)})",
                FlatUnaryOp.FFloor => $"call double @llvm.floor.f64(double {V(u.Operand)})",
                FlatUnaryOp.INot => $"xor i32 {V(u.Operand)}, -1",
                FlatUnaryOp.BNot => $"xor i1 {V(u.Operand)}, true",
                FlatUnaryOp.IntToFloat => $"sitofp i32 {V(u.Operand)} to double",
                FlatUnaryOp.FloatToInt => $"call i32 @llvm.fptosi.sat.i32.f64(double {V(u.Operand)})",
                _ => throw new ArgumentException($"Unknown operation {u.Op}."),
            };

        private static string Operation(FlatBinaryOp op)
            => op switch
            {
                FlatBinaryOp.FAdd => "fadd", FlatBinaryOp.FSub => "fsub", FlatBinaryOp.FMul => "fmul", FlatBinaryOp.FDiv => "fdiv",
                FlatBinaryOp.FEq => "fcmp oeq", FlatBinaryOp.FLe => "fcmp ole",
                FlatBinaryOp.IAdd => "add", FlatBinaryOp.ISub => "sub", FlatBinaryOp.IMul => "mul",
                FlatBinaryOp.IAnd => "and", FlatBinaryOp.IOr => "or", FlatBinaryOp.IXor => "xor",
                FlatBinaryOp.IEq or FlatBinaryOp.BEq => "icmp eq", FlatBinaryOp.ILt => "icmp slt", FlatBinaryOp.ILe => "icmp sle",
                _ => throw new ArgumentException($"Unknown operation {op}."),
            };
    }

    private FlatFunction Module(string name) => module[name];
    private string Symbol(string name) => symbol(name);
}
