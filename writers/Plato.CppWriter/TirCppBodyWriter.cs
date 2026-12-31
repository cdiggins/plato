// Renders monomorphized typed-IR function bodies as Cpp code.
using System;
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.CppWriter.Policies;
using Ara3D.Utils;

namespace Ara3D.Geometry.CppWriter;

/// <summary>
/// Renders a C++ / CUDA function <em>body</em> from a <see cref="TirFunction"/>. Every call
/// becomes a free-function call (there are no methods in the output); operator-named calls on
/// native scalars and vectors are inlined to native operators; anything the target cannot
/// express (residual lambdas / function values, Array2D, …) throws
/// <see cref="CppUnsupportedException"/>, which makes the caller skip the whole function.
///
/// The text produced here is dialect independent — see <see cref="CppPrelude"/>.
/// </summary>
public partial class TirCppBodyWriter : CodeBuilder<TirCppBodyWriter>
{
    private readonly CppWriter _w;
    private readonly TirFunction _tir;

    /// <summary>
    /// The Plato-level free functions this body calls, with their argument types. The writer
    /// uses them to drop any function whose callees were themselves skipped (which would not
    /// compile). Calls onto the preamble — operators, plato:: helpers, struct construction —
    /// are not recorded: they always exist.
    /// </summary>
    public List<CppWriter.CallSite> Callees { get; } = new List<CppWriter.CallSite>();

    private void RecordCall(string name, IEnumerable<TirNode> args)
    {
        // A componentwise helper is a template that exists only for some receivers, so the default dialects
        // check its receiver; the others take a function value, which has no C++ type to check.
        if (CppWriter.UntrackedHofNames.Contains(name) && (_w.IsCpu || !CppWriter.ComponentwiseHofNames.Contains(name)))
            return;
        Callees.Add(_w.CallTo(name, args.ToList()));
    }

    private readonly string _retCpp;
    private readonly string _retPlato;

    private int _nextFunctorId;
    private readonly Dictionary<TirLambda, FunctorInfo> _functors = new Dictionary<TirLambda, FunctorInfo>();
    private readonly HashSet<ParameterDef> _lambdaParamScope = new HashSet<ParameterDef>();

    private class FunctorInfo
    {
        public string TypeName;
        public List<(string Name, string CppType)> Captures = new List<(string, string)>();
    }

    public TirCppBodyWriter(CppWriter w, TirFunction tir, string retCpp = null, string retPlato = null)
    {
        IndentLevel = w.IndentLevel;
        _w = w;
        _tir = tir;
        _retCpp = retCpp;
        _retPlato = retPlato;
        WriteFunctionBody();
    }

    private void WriteFunctionBody()
    {
        var body = _tir.Body;
        if (!UsesCpuLambdas)
            PrepareFunctors(body);

        if (IsStatementNode(body))
        {
            WriteLine();
            WriteStartBlock();
            WriteFunctorStructs();
            WriteStatementContents(body);
            WriteEndBlock();
        }
        else if (SwitchChainOf(body) is { } chain)
        {
            WriteLine();
            WriteStartBlock();
            WriteFunctorStructs();
            WriteSwitchReturn(chain);
            WriteEndBlock();
        }
        else if (_functors.Count > 0)
        {
            WriteLine();
            WriteStartBlock();
            WriteFunctorStructs();
            Write("return ");
            WriteReturnValue(body);
            WriteLine(";");
            WriteEndBlock();
        }
        else
        {
            Write(" { return ");
            WriteReturnValue(body);
            WriteLine("; }");
        }
    }

    private void WriteStatementContents(TirNode n)
    {
        // Like WriteStatement but assumes we are already inside a block (no extra braces for TirBlock root).
        if (n is TirBlock b)
        {
            foreach (var s in b.Statements)
            {
                if (s == null) continue;
                if (IsStatementNode(s))
                    WriteStatement(s);
                else
                {
                    WriteNode(s);
                    WriteLine(";");
                }
            }
            return;
        }
        WriteStatement(n);
    }

    private void PrepareFunctors(TirNode root)
    {
        if (root == null) return;
        var list = new List<TirNode> { root };
        list.AddRange(root.Descendants());
        foreach (var n in list)
        {
            if (n is TirLambda lam && !_functors.ContainsKey(lam))
                _functors[lam] = BuildFunctorInfo(lam);
        }
    }

    // A functor holds a copy of each parameter and local its body reads from outside the lambda.
    private FunctorInfo BuildFunctorInfo(TirLambda lam)
    {
        var info = new FunctorInfo { TypeName = $"__plato_f{_nextFunctorId++}" };
        if (lam.Body == null)
            return info;
        var nodes = new[] { lam.Body }.Concat(lam.Body.Descendants()).ToList();
        var bound = new HashSet<object>(lam.Parameters.Where(p => p != null));
        foreach (var n in nodes)
            switch (n)
            {
                case TirLambda nested: bound.UnionWith(nested.Parameters.Where(p => p != null)); break;
                case TirLet { Def: not null } let: bound.Add(let.Def); break;
            }

        void Capture(object def, string name, params TypeExpression[] types)
        {
            if (!bound.Add(def) || info.Captures.Any(c => c.Name == CppWriter.EscapeName(name)))
                return;
            var cpp = types.Select(_w.CppTypeNameOrNull).FirstOrDefault(t => t != null)
                ?? throw new CppUnsupportedException($"lambda capture '{name}' has unrepresentable type");
            info.Captures.Add((CppWriter.EscapeName(name), cpp));
        }
        foreach (var n in nodes)
            switch (n)
            {
                case TirParameter { Def: not null } p: Capture(p.Def, p.Def.Name, p.Type, p.Def.Type); break;
                case TirVariable { Def: not null } v: Capture(v.Def, v.Def.Name, v.Type, v.Def.Type); break;
            }
        return info;
    }

    /// <summary>Each lambda after the lambdas inside it, whose structs its body makes: C++ needs those declared first.
    /// Lambdas that are not nested keep the order they were found in.</summary>
    private List<KeyValuePair<TirLambda, FunctorInfo>> FunctorsInnermostFirst()
    {
        var ordered = new List<KeyValuePair<TirLambda, FunctorInfo>>();
        var seen = new HashSet<TirLambda>();
        void Visit(TirLambda lam)
        {
            if (!seen.Add(lam))
                return;
            foreach (var inner in lam.Body?.Descendants().OfType<TirLambda>() ?? Enumerable.Empty<TirLambda>())
                if (_functors.ContainsKey(inner))
                    Visit(inner);
            ordered.Add(new KeyValuePair<TirLambda, FunctorInfo>(lam, _functors[lam]));
        }
        foreach (var lam in _functors.Keys)
            Visit(lam);
        return ordered;
    }

    private void WriteFunctorStructs()
    {
        foreach (var kv in FunctorsInnermostFirst())
        {
            var lam = kv.Key;
            var info = kv.Value;
            WriteLine($"struct {info.TypeName}");
            WriteStartBlock();
            foreach (var c in info.Captures)
                WriteLine($"{c.CppType} {c.Name};");

            var paramList = new List<string>();
            foreach (var p in lam.Parameters)
            {
                var cpp = ResolveLambdaParamCpp(lam, p);
                if (cpp == null)
                    throw new CppUnsupportedException($"lambda parameter '{p.Name}' has unrepresentable type");
                paramList.Add($"{cpp} {CppWriter.EscapeName(p.Name)}");
            }
            var ret = InferLambdaReturnCpp(lam);
            Write($"PLATO_FN {ret} operator()({paramList.JoinStringsWithComma()}) const");
            if (IsStatementNode(lam.Body))
            {
                WriteLine();
                var saved = new HashSet<ParameterDef>(_lambdaParamScope);
                foreach (var p in lam.Parameters)
                    if (p != null) _lambdaParamScope.Add(p);
                WriteStatement(lam.Body);
                _lambdaParamScope.Clear();
                foreach (var p in saved) _lambdaParamScope.Add(p);
            }
            else
            {
                Write(" { return ");
                var saved = new HashSet<ParameterDef>(_lambdaParamScope);
                foreach (var p in lam.Parameters)
                    if (p != null) _lambdaParamScope.Add(p);
                WriteNode(lam.Body);
                _lambdaParamScope.Clear();
                foreach (var p in saved) _lambdaParamScope.Add(p);
                WriteLine("; }");
            }
            WriteEndBlock();
            WriteLine(";");
        }
    }

    private string ResolveLambdaParamCpp(TirLambda lam, ParameterDef p)
    {
        if (p == null) return null;
        var cpp = _w.CppTypeNameOrNull(p.Type);
        if (cpp != null) return cpp;
        // ParameterDef often still has a type variable; TirParameter nodes are zonked.
        if (lam.Body is TirParameter bp && bp.Def == p)
            return _w.CppTypeNameOrNull(bp.Type);
        foreach (var n in lam.Body?.Descendants() ?? Enumerable.Empty<TirNode>())
        {
            if (n is TirParameter tp && tp.Def == p)
            {
                cpp = _w.CppTypeNameOrNull(tp.Type);
                if (cpp != null) return cpp;
            }
        }
        // Function1<A,R> / Function2<A,B,R> — args are parameter types then return.
        var fn = lam.Type;
        if (fn?.Def?.Name != null && fn.Def.Name.StartsWith("Function") && fn.TypeArgs != null)
        {
            var idx = lam.Parameters.ToList().IndexOf(p);
            if (idx >= 0 && idx < fn.TypeArgs.Count - 1)
                return _w.CppTypeNameOrNull(fn.TypeArgs[idx]);
        }
        return null;
    }

    private string InferLambdaReturnCpp(TirLambda lam)
    {
        var fromBody = _w.CppTypeNameOrNull(lam.Body?.Type);
        if (fromBody != null && !fromBody.StartsWith("Function") && !fromBody.StartsWith("Tuple"))
            return fromBody;
        if (lam.Body is TirParameter bp)
        {
            var t = _w.CppTypeNameOrNull(bp.Type);
            if (t != null) return t;
        }
        var fn = lam.Type;
        if (fn?.Def?.Name != null && fn.Def.Name.StartsWith("Function") && fn.TypeArgs != null && fn.TypeArgs.Count > 0)
        {
            var last = _w.CppTypeNameOrNull(fn.TypeArgs[fn.TypeArgs.Count - 1]);
            if (last != null) return last;
        }
        if (lam.Body is TirCall c && (c.Type?.Name == "Boolean" || c.Name == "LessThanOrEquals" || c.Name == "Equals"))
            return "bool";
        throw new CppUnsupportedException($"cannot infer C++ return type for lambda {lam}");
    }

    // --- statements ----------------------------------------------------------

    private bool IsStatementNode(TirNode n)
        => UsesCpuLambdas ? TirRewrite.IsStatementNode(n) : n is TirBlock || n is TirReturn || n is TirIf || n is TirLoop;

    private void WriteStatement(TirNode n)
    {
        switch (n)
        {
            case TirBlock b:
                WriteStartBlock();
                foreach (var s in b.Statements)
                {
                    if (s == null) continue;
                    if (IsStatementNode(s))
                    {
                        WriteStatement(s);
                    }
                    else
                    {
                        WriteNode(s);
                        WriteLine(";");
                    }
                }
                WriteEndBlock();
                return;

            case TirReturn r when SwitchChainOf(r.Value) is { } chain:
                WriteSwitchReturn(chain);
                return;

            case TirReturn r:
                Write("return ");
                WriteReturnValue(r.Value);
                WriteLine(";");
                return;

            case TirIf iff:
                Write("if (");
                WriteNode(iff.Condition);
                WriteLine(")");
                WriteStatement(Blockify(iff.IfTrue));
                if (iff.IfFalse != null)
                {
                    WriteLine("else");
                    WriteStatement(Blockify(iff.IfFalse));
                }
                return;

            case TirInlineRegion or TirInlineExit or TirInlineBinding or TirGuardedLoop or TirLoweredLoop or TirMultiReduction when UsesCpuLambdas:
                WriteCpuStatement(n);
                return;

            case TirLoop l:
                if (!TryWritePassLoop(l))
                    WriteLoop(l);
                return;

            default:
                WriteNode(n);
                WriteLine(";");
                return;
        }
    }

    private void WriteLoop(TirLoop loop)
    {
        Write("while (");
        if (_w.IsSegmentPipeline)
            Write("!arena.status.error && ");
        WriteInLoop(() =>
        {
            WriteNode(loop.Condition);
            WriteLine(")");
            WriteStatement(Blockify(loop.Body));
        });
    }

    // if/while bodies are single statements; wrap in a block for safety.
    private static TirNode Blockify(TirNode n)
        => n is TirBlock ? n : new TirBlock(new[] { n }, n?.Origin);

    // --- expressions ---------------------------------------------------------

    private void WriteArgs(IEnumerable<TirNode> args)
    {
        var first = true;
        foreach (var a in args)
        {
            if (!first)
                Write(", ");
            first = false;
            if (StripCoerce(a) is TirLambda lam)
                _argumentLambdas.Add(lam);
            WriteNode(a);
        }
    }

    private static TirNode StripCoerce(TirNode n)
        => n is TirCoerce c ? StripCoerce(c.Inner) : n;

    /// <summary>
    /// Writes <paramref name="inner"/> as a value of <paramref name="toType"/>. C++ has no
    /// implicit user-defined conversions, so a change of type — whether the checker marked it
    /// with a TirCoerce or it only shows up as a return value whose type differs from the
    /// declared one — becomes an explicit cast (scalars) or a call to the library's own
    /// conversion function (Point3D -> Vector3D(p)). If that function was not emitted, the
    /// enclosing function is pruned rather than miscompiled.
    /// </summary>
    private void WriteConverted(TirNode inner, TypeExpression toType)
        => WriteConvertedTo(inner, _w.CppTypeNameOrNull(toType), CppWriter.PlatoTypeName(toType));

    private void WriteConvertedTo(TirNode inner, string to, string toPlato)
    {
        // A tuple literal (a, b, c) used where a record is expected: C# converts it implicitly,
        // C++ writes the record's braced initializer.
        if (to != null && _w.StructNames.Contains(BaseTypeName(to)) && IsTupleLiteral(inner, out var tupleArgs))
        {
            WriteConstruction(to, tupleArgs);
            return;
        }
        var from = InferExprCppType(inner);
        if (inner == null || to == null || from == to)
        {
            WriteNode(inner);
            return;
        }
        if (from == null)
        {
            WriteNode(inner);
            return;
        }
        // Angle → float: unwrap Radians (C-style cast on a struct is invalid).
        if (from == "Angle" && to == _w.NumberCpp)
        {
            Write("(");
            WriteNode(inner);
            Write(").Radians");
            return;
        }
        if (IsScalarT(to))
        {
            Write(to);
            Write("(");
            WriteNode(inner);
            Write(")");
            return;
        }
        // Single-field wrappers (Translation3D{Vector3D}, Transform3D{Matrix4x4}, …).
        if (_w.TrySingleFieldOfType(to, from))
        {
            Write($"{to}{{ ");
            WriteNode(inner);
            Write(" }");
            return;
        }
        // Matching float-arity struct ↔ floatN: swizzle fields rather than a missing conversion fn.
        if (_w.TryFloatComponents(from, out var fromFields)
            && _w.TryFloatComponents(to, out var toFields)
            && fromFields.Count == toFields.Count
            && fromFields.Count >= 2 && fromFields.Count <= 4)
        {
            if (CppWriter.IsVector(to))
            {
                Write($"make_{to}(");
                for (var i = 0; i < fromFields.Count; i++)
                {
                    if (i > 0) Write(", ");
                    WriteFieldReceiver(inner);
                    Write($".{fromFields[i]}");
                }
                Write(")");
                return;
            }
            if (CppWriter.IsVector(from))
            {
                var sw = new[] { "x", "y", "z", "w" };
                Write($"{to}{{ ");
                for (var i = 0; i < toFields.Count; i++)
                {
                    if (i > 0) Write(", ");
                    WriteFieldReceiver(inner);
                    Write($".{sw[i]}");
                }
                Write(" }");
                return;
            }
        }
        RecordCall(toPlato, new[] { inner });
        Write($"{_w.FunctionName(toPlato)}(");
        WriteNode(inner);
        Write(")");
    }

    /// <summary>The name of a C++ type without its template arguments: Array2D&lt;TV0&gt; is Array2D.</summary>
    private static string BaseTypeName(string cppType)
    {
        var lt = cppType.IndexOf('<');
        return lt < 0 ? cppType : cppType.Substring(0, lt);
    }

    private static bool IsTupleLiteral(TirNode n, out IReadOnlyList<TirNode> args)
    {
        args = null;
        if (n is TirCall c && c.Name != null && c.Name.StartsWith("Tuple") && c.Name.Length > 5
            && char.IsDigit(c.Name[c.Name.Length - 1]) && c.Args.Count > 0)
        {
            args = c.Args;
            return true;
        }
        return false;
    }

    private string InferExprCppType(TirNode n)
    {
        if (n == null)
            return null;
        // Arithmetic on a native vector gives one, also where inlining left the call typed as the point it computes.
        if (n is TirCall call && OperatorOf(call) is ("+" or "-" or "*" or "/"))
        {
            var operands = call.Args.Select(a => _w.CppTypeNameOrNull(a.Type)).ToList();
            if (IsVectorArithmetic(operands))
                return operands.First(CppWriter.IsVector);
        }
        var typed = _w.CppTypeNameOrNull(n.Type);
        if (typed != null)
            return typed;
        switch (n)
        {
            case TirConstructorCall cc:
                return ResolveConstructorCppType(cc);
            case TirNew nw:
                return _w.CppTypeNameOrNull(nw.NewType);
            case TirCoerce c:
                return _w.CppTypeNameOrNull(c.ToType);
            default:
                return null;
        }
    }

    private void WriteFieldReceiver(TirNode inner)
    {
        if (inner is TirLiteral || inner is TirConditional || inner is TirAssign || inner is TirCall || inner is TirNew || inner is TirConstructorCall)
        {
            Write("(");
            WriteNode(inner);
            Write(")");
        }
        else
            WriteNode(inner);
    }

    /// <summary>The chain of case predicates <paramref name="value"/> spells when the sum layout dispatches by switch; else null.</summary>
    private SumSwitchChain SwitchChainOf(TirNode value)
        => value == null || _w.Sums.SwitchOn == null ? null
            : SumSwitchChain.TryRead(value, _w.SumCasesOf, n => CppWriter.PlatoTypeName(n.Type), StripCoerce);

    /// <summary>Returns the arm of <paramref name="chain"/> that matches the value's tag.</summary>
    private void WriteSwitchReturn(SumSwitchChain chain)
    {
        Write("switch (");
        WriteNode(chain.Subject);
        WriteLine($"{_w.Sums.SwitchOn})");
        WriteStartBlock();
        foreach (var arm in chain.Arms)
        {
            Write($"case {chain.TypeName}::{arm.Case.TagConstName}: return ");
            WriteReturnValue(arm.Value);
            WriteLine(";");
        }
        Write("default: return ");
        WriteReturnValue(chain.Default);
        WriteLine(";");
        WriteEndBlock();
    }

    /// <summary>Writes a returned value, converted to the signature's return type.</summary>
    private void WriteReturnValue(TirNode value)
    {
        if (_lambdaReturns.Count > 0)
            WriteLambdaReturnValue(value);
        else if (_retCpp == null)
            WriteConverted(value, _tir.ZonkedReturnType);
        else
            WriteConvertedTo(value, _retCpp, _retPlato);
    }

    /// <summary>Writes a constructor call for a type: braced init for structs, make_floatN for vectors.</summary>
    private void WriteConstruction(string cppType, IReadOnlyList<TirNode> args)
    {
        if (CppWriter.IsVector(cppType))
        {
            // A one-argument vector construction is the broadcast form (every component).
            var arity = cppType == "float2" ? 2 : cppType == "float3" ? 3 : 4;
            Write($"make_{cppType}(");
            if (args.Count == 1)
            {
                for (var i = 0; i < arity; i++)
                {
                    if (i > 0) Write(", ");
                    WriteNode(args[0]);
                }
            }
            else
            {
                WriteArgs(args);
            }
            Write(")");
            return;
        }

        if (UsesCpuLambdas && cppType.StartsWith("Buffer<") && args.Count == 1)
        {
            // new Buffer<T>(n) is the prelude factory: the aggregate PlatoBuffer has no size constructor.
            Write("make_buffer<" + cppType.Substring(7, cppType.Length - 8) + ">(");
            WriteNode(args[0]);
            Write(")");
            return;
        }

        if (IsScalarT(cppType))
        {
            // "new Number(x)" on a native scalar is a cast.
            Write($"{cppType}(");
            WriteArgs(args);
            Write(")");
            return;
        }

        // Braced initialization takes no user-defined conversion, so each argument is written as its field's type.
        // A generic record's fields name its type parameters, which are not types to convert to.
        var record = _w.StructType(cppType)?.TypeDef;
        var fields = record?.TypeParameters.Count == 0 ? record.Fields : null;
        Write($"{cppType}{{ ");
        if (fields == null || fields.Count != args.Count)
            WriteArgs(args);
        else
            for (var i = 0; i < args.Count; i++)
            {
                if (i > 0) Write(", ");
                WriteConverted(args[i], fields[i].Type);
            }
        Write(" }");
    }

    private string ResolveConstructorCppType(TirConstructorCall cc)
    {
        if (cc.Type != null)
        {
            var fromType = _w.CppTypeNameOrNull(cc.Type);
            if (fromType != null)
                return fromType;
        }
        if (TryNativePrimitive(cc.TypeName, out var prim))
            return prim;
        if (!UsesCpuLambdas && CppWriter.NativeVectors.TryGetValue(cc.TypeName, out var vec))
            return vec;
        if (_w.StructNames.Contains(cc.TypeName))
            return cc.TypeName;
        throw new CppUnsupportedException($"constructor type '{cc.TypeName}' is not representable in {_w.Dialect.DisplayName()}");
    }

    private void WriteNode(TirNode n)
    {
        switch (n)
        {
            case null:
                return;

            case TirLiteral lit:
                WriteLiteral(lit);
                return;

            case TirParameter p:
                Write(NameOf(p));
                return;

            case TirTempRef tr when UsesCpuLambdas:
                Write(tr.Name);
                return;

            case TirVariable v:
                Write(CppWriter.EscapeName(v.Def?.Name ?? "?"));
                return;

            case TirTypeRef t:
                // A type that stands for a value is that type's default value, as it is for the receiver of a static call.
                Write(_w.DefaultValueExpr(_w.CppTypeName(t.Type)));
                return;

            case TirLet let:
            {
                var type = UsesCpuLambdas
                    ? (let.Value is TirLambda ? null : _w.CppTypeNameOrNull(let.Value?.Type ?? let.Type)) ?? "auto"
                    : _w.CppTypeName(let.Value?.Type ?? let.Type);
                if (type != "auto")
                    type = BorrowedLocalType(type, let.Def, let.Value);
                Write($"{type} {CppWriter.EscapeName(let.Def?.Name ?? "?")} = ");
                WriteNode(let.Value);
                return;
            }

            case TirDefault d:
                WriteDefault(d);
                return;

            case TirName nm:
                // Constants emit as zero-argument functions, so a bare reference must call one.
                // Any other bare name would emit as an undeclared identifier.
                if (!_w.ConstantNames.Contains(nm.Name))
                    throw new CppUnsupportedException($"bare name '{nm.Name}' (not an emitted constant)");
                Callees.Add(new CppWriter.CallSite { Name = nm.Name, Types = new List<string>() });
                Write($"{_w.FunctionName(nm.Name)}()");
                return;

            case TirCall call:
                WriteCall(call);
                return;

            case TirCoerce c:
                WriteConverted(c.Inner, c.ToType);
                return;

            case TirConditional cond:
                Write("(");
                WriteNode(cond.Condition);
                Write(" ? ");
                WriteConditionalBranch(cond, cond.IfTrue, cond.IfFalse);
                Write(" : ");
                WriteConditionalBranch(cond, cond.IfFalse, cond.IfTrue);
                Write(")");
                return;

            case TirNew nw:
                WriteConstruction(_w.CppTypeName(nw.NewType), nw.Args);
                return;

            case TirConstructorCall cc:
            {
                // Inliner / unroller emission marker: new TypeName(args...) → braced / make_floatN.
                var cpp = ResolveConstructorCppType(cc);
                WriteConstruction(cpp, cc.Args);
                return;
            }

            case TirAssign asg:
                if (TryWriteRevision(asg))
                    return;
                WriteNode(asg.LValue);
                Write(" = ");
                WriteNode(asg.RValue);
                return;

            case TirLambda lam when UsesCpuLambdas:
                if (_cellLambdas.TryGetValue(lam, out var cells))
                    Write(cells.Construction);
                else
                    WriteCpuLambda(lam);
                return;

            case TirLambda lam:
            {
                if (!_functors.TryGetValue(lam, out var info))
                    throw new CppUnsupportedException("lambdas / function values (POC: not lowered)");
                Write($"{info.TypeName}{{ ");
                Write(info.Captures.Select(c => c.Name).JoinStringsWithComma());
                Write(" }");
                return;
            }

            case TirInvoke inv:
            {
                Write("(");
                WriteNode(inv.Target);
                Write(")(");
                WriteArgs(inv.Args);
                Write(")");
                return;
            }

            case TirArray arr when UsesCpuLambdas:
                WriteCpuArray(arr);
                return;

            case TirArray arr:
            {
                if (arr.Elements.Count == 0)
                {
                    var emptyCpp = arr.Type != null ? _w.CppTypeNameOrNull(arr.Type) : null;
                    if (emptyCpp == null || !emptyCpp.StartsWith("Array<"))
                        throw new CppUnsupportedException("empty array literal without Array element type");
                    Write(_w.DefaultValueExpr(emptyCpp));
                    return;
                }
                if (arr.Elements.Count > 64) // PLATO_ARRAY_CAP default
                    throw new CppUnsupportedException($"array literal length {arr.Elements.Count} exceeds PLATO_ARRAY_CAP");
                Write("make_array(");
                WriteArgs(arr.Elements);
                Write(")");
                return;
            }

            // Marker nodes the shared literal/component unrollers produce; rendered the way the C# writer does.
            case TirBooleanChain bc:
                // The chain is one operand: without the outer parentheses a ! or == around it binds to its first term (TKT-1203).
                Write("(");
                for (var bi = 0; bi < bc.Terms.Count; bi++)
                {
                    if (bi > 0)
                        Write($" {bc.Op} ");
                    Write("(");
                    WriteNode(bc.Terms[bi]);
                    Write(")");
                }
                Write(")");
                return;

            case TirComponentAccess ca when ca.CastTo == null:
                WriteNode(ca.Receiver);
                Write($".{ca.FieldName}");
                return;

            case TirUnresolved u:
                throw new CppUnsupportedException($"unresolved call '{u.Original?.Name}'");

            default:
                throw new CppUnsupportedException($"TIR node {n.GetType().Name}");
        }
    }

    private void WriteLiteral(TirLiteral lit)
    {
        var value = lit.Value.ToLiteralString();
        switch (lit.LiteralType)
        {
            case LiteralTypesEnum.Number:
                Write(UsesCpuLambdas ? _w.CpuNumberLiteral(value) : FloatLiteral(value));
                return;
            case LiteralTypesEnum.Integer:
                Write(value);
                return;
            case LiteralTypesEnum.String:
            {
                var raw = lit.Value?.ToString() ?? "";
                Write(_w.Policies.Strings.Literal(raw, UsesCpuLambdas ? System.Text.Encoding.UTF8.GetByteCount(raw) : raw.Length));
                return;
            }
            default:
                // Booleans are native literals.
                Write(value);
                return;
        }
    }

    /// <summary>
    /// Numbers are float32 in both dialects: the 'f' suffix keeps the literal single
    /// precision instead of forcing a double round trip (and silences MSVC C4305).
    /// </summary>
    public static string FloatLiteral(string s)
    {
        if (s.EndsWith("f") || s.EndsWith("F"))
            return s;
        if (!s.Contains(".") && !s.Contains("e") && !s.Contains("E"))
            s += ".0";
        return s + "f";
    }

    public static string DoubleLiteral(string s)
        => s.Contains(".") || s.Contains("e") || s.Contains("E") || s.Contains("N") || s.Contains("I") ? s : s + ".0";

    private void WriteDefault(TirDefault d)
    {
        var type = _w.CppTypeName(d.Type);
        if (UsesCpuLambdas)
        {
            Write(type == _w.NumberCpp ? _w.CpuNumberLiteral("0.0") : type == "bool" ? "false" : type == "char" ? "'\\0'" : _w.IsScalarCpp(type) ? "0" : type + "{}");
            return;
        }
        if (type.StartsWith("Array<") && type.EndsWith(">"))
        {
            Write(_w.DefaultValueExpr(type));
            return;
        }
        switch (type)
        {
            case "float": Write("0.0f"); return;
            case "int": Write("0"); return;
            case "bool": Write("false"); return;
            case "char": Write("'\\0'"); return;
            case "String": Write(_w.Policies.Strings.Literal("", 0)); return;
            case "float2": Write("make_float2(0.0f, 0.0f)"); return;
            case "float3": Write("make_float3(0.0f, 0.0f, 0.0f)"); return;
            case "float4": Write("make_float4(0.0f, 0.0f, 0.0f, 0.0f)"); return;
            default:
                Write($"{type}{{}}");
                return;
        }
    }

    /// <summary>The elaborator's case test (no callee, as C#'s TagTest reads it) is a tag comparison, never a call: a user
    /// function may have the case predicate's name and signature and answer differently (TKT-1204).</summary>
    private bool TryWriteCaseTest(TirCall call, TirNode receiver)
    {
        if (!UsesCpuLambdas || call.Callee != null || call.EmissionKind != EmissionKind.Property || call.Args.Count != 1)
            return false;
        var sum = receiver.Type?.Def;
        var tested = sum != null && sum.IsSum ? sum.Cases.FirstOrDefault(c => c.PredicateName == call.Name) : null;
        var typeName = tested != null ? _w.CppTypeNameOrNull(receiver.Type) : null;
        if (typeName == null)
            return false;
        Write("(");
        if (receiver is TirLiteral || receiver is TirConditional || receiver is TirAssign)
        {
            Write("(");
            WriteNode(call.Args[0]);
            Write(")");
        }
        else
            WriteNode(call.Args[0]);
        Write(_w.Sums.CaseTest(typeName, tested));
        Write(")");
        return true;
    }

    private void WriteCall(TirCall call)
    {
        var name = call.Name;
        if (name == null)
            throw new CppUnsupportedException("unnamed call");
        var args = call.Args;

        // Zero-argument call: constants are zero-argument functions.
        if (args.Count == 0)
        {
            RecordCall(name, args);
            Write($"{_w.FunctionName(name)}()");
            return;
        }

        var receiver = StripCoerce(args[0]);

        if (TryWriteCaseTest(call, receiver))
            return;

        // Field access stays a field read; X/Y/Z/W map to .x/.y/.z/.w on native vectors.
        if (args.Count == 1
            && (call.EmissionKind == EmissionKind.Property || call.EmissionKind == EmissionKind.Conversion)
            && _w.IsFieldOf(CppWriter.PlatoTypeName(args[0].Type), name))
        {
            if (receiver is TirLiteral || receiver is TirConditional || receiver is TirAssign)
            {
                Write("(");
                WriteNode(args[0]);
                Write(")");
            }
            else
            {
                WriteNode(args[0]);
            }
            Write(".");
            Write(_w.MapFieldName(CppWriter.PlatoTypeName(args[0].Type), name));
            return;
        }

        // Operator-named calls on native scalars/vectors (and float-field structs) inline.
        if (TryWriteOperator(call))
            return;

        // A type as the receiver is a static call: Type.F(x) → F(Type{}, x). The default
        // tag keeps overloads distinct (UnitX(float2) vs UnitX(float3)) under free functions.
        if (receiver is TirTypeRef ttr && ttr.Type != null)
        {
            var sum = ttr.TypeDef;
            if (UsesCpuLambdas && sum != null && sum.IsSum && sum.TypeParameters.Count > 0
                && sum.Cases.Any(c => c.Name == name))
            {
                Write($"{_w.CppTypeName(call.Type)}::make_{name}(");
                WriteArgs(args.Skip(1).ToList());
                Write(")");
                return;
            }
            var tagType = _w.CppTypeNameOrNull(ttr.Type);
            if (tagType == null)
                throw new CppUnsupportedException($"static call on unrepresentable type '{ttr.TypeDef?.Name}'");
            if (!CppWriter.UntrackedHofNames.Contains(name))
                Callees.Add(_w.CallTo(name, args, tagType));
            WriteInRegion(call, () =>
            {
                Write($"{_w.FunctionName(name)}(");
                Write(_w.DefaultValueExpr(tagType));
                foreach (var arg in args.Skip(1))
                {
                    Write(", ");
                    WriteNode(arg);
                }
                Write(")");
            });
            return;
        }

        // A call named after a type is a construction only when its arguments are components
        // (scalars). A type-named call taking some OTHER type is a conversion function —
        // Vector3D(Point3D), Matrix4x4(Transform3D) — and stays a call.
        var allArgsScalar = args.All(a => IsScalarT(_w.CppTypeNameOrNull(a.Type) ?? ""));
        string vec = null;
        if (!UsesCpuLambdas && CppWriter.NativeVectors.TryGetValue(name, out vec) && allArgsScalar)
        {
            WriteConstruction(vec, args);
            return;
        }
        if (TryNativePrimitive(name, out var prim) && args.Count == 1 && allArgsScalar)
        {
            WriteConstruction(prim, args);
            return;
        }
        if (_w.StructNames.Contains(name) && call.EmissionKind == EmissionKind.Constructor)
        {
            WriteConstruction(name, args);
            return;
        }

        // Generated locals, lambda returns and function returns are values. A
        // readonly array read therefore stays borrowed only through an immediate
        // borrowed call argument; value contexts still copy before the region ends.
        if (BorrowReads && name == "At"
            && args.Count == 2 && _w.CppTypeNameOrNull(args[0].Type)?.StartsWith("Array<") == true)
        {
            RecordCall(name, args);
            Write("plato::array_at_readonly(");
            WriteArgs(args);
            Write(")");
            return;
        }

        if (TryWritePass(call))
            return;

        // Everything else: a free-function call.
        RecordCall(name, args);
        WriteInRegion(call, () =>
        {
            Write($"{_w.FunctionName(name)}{ExplicitTemplateArguments(call)}(");
            WriteArgs(args);
            Write(")");
        });
    }

    /// <summary>
    /// The explicit template arguments a call to a generic library function needs: a type variable that only
    /// the return type or a function-typed parameter names cannot be deduced by C++ (MakeArray2D&lt;$T&gt;). The
    /// generated template lists its type variables in order of first appearance, parameters before the
    /// return type, so every variable is bound from the call's instantiated types and written in that order.
    /// A call on an Array2D or Array3D receiver (Map) writes the grid's element type first, then the
    /// variables the receiver does not name. Empty when every variable is deducible or a binding is missing.
    /// </summary>
    private string ExplicitTemplateArguments(TirCall call)
    {
        var callee = call.Callee;
        if (!UsesCpuLambdas || callee == null || callee.Body == null || callee.OwnerType == null || callee.Parameters.Count != call.Args.Count)
            return "";
        var recvCpp = call.Args.Count > 0 ? _w.CppTypeNameOrNull(call.Args[0].Type) : null;
        var grid = recvCpp != null && (recvCpp.StartsWith("Array2D<") || recvCpp.StartsWith("Array3D<"));
        // A call on another generic receiver (Map on an Array) may resolve to the prelude's overload, whose
        // template parameters differ, and an interface member has no template of its own to name.
        if (!grid && callee.FunctionType == FunctionType.Interface)
            return "";

        var order = new List<string>();
        var deducible = new HashSet<string>();
        var receiverVars = new HashSet<string>();
        void Collect(TypeExpression t, bool deduces, ISet<string> into)
        {
            if (t == null)
                return;
            if (t.Def.Kind == TypeKind.TypeVariable || t.Name.StartsWith("$"))
            {
                if (!order.Contains(t.Name))
                    order.Add(t.Name);
                if (deduces)
                    deducible.Add(t.Name);
                into?.Add(t.Name);
                return;
            }
            foreach (var a in t.TypeArgs)
                Collect(a, deduces, into);
        }
        for (var i = 0; i < callee.Parameters.Count; i++)
        {
            var p = callee.Parameters[i];
            if (!p.Type.Name.StartsWith("Function"))
                Collect(p.Type, true, i == 0 ? receiverVars : null);
        }
        Collect(callee.ReturnType, false, null);
        if (!grid && receiverVars.Count > 0)
            return "";
        var extra = order.Where(v => !receiverVars.Contains(v)).ToList();
        if (extra.Count == 0 || extra.All(deducible.Contains))
            return "";

        var bound = new Dictionary<string, TypeExpression>();
        void Bind(TypeExpression g, TypeExpression c)
        {
            if (g == null || c == null)
                return;
            if (g.Def.Kind == TypeKind.TypeVariable || g.Name.StartsWith("$"))
            {
                if (!bound.ContainsKey(g.Name))
                    bound[g.Name] = c;
                return;
            }
            if (g.Def.Name != c.Def.Name || g.TypeArgs.Count != c.TypeArgs.Count)
                return;
            for (var i = 0; i < g.TypeArgs.Count; i++)
                Bind(g.TypeArgs[i], c.TypeArgs[i]);
        }
        for (var i = 0; i < callee.Parameters.Count; i++)
            Bind(callee.Parameters[i].Type, call.Args[i].Type);
        Bind(callee.ReturnType, call.Type);
        // A function-typed argument's own return type binds the variables the lambda produces.
        for (var i = 0; i < callee.Parameters.Count; i++)
        {
            var pt = callee.Parameters[i].Type;
            var at = call.Args[i].Type;
            if (pt.Name.StartsWith("Function") && at != null && at.Name.StartsWith("Function") && pt.TypeArgs.Count == at.TypeArgs.Count)
                for (var k = 0; k < pt.TypeArgs.Count; k++)
                    Bind(pt.TypeArgs[k], at.TypeArgs[k]);
        }

        var names = new List<string>();
        if (grid)
            names.Add(recvCpp.Substring(recvCpp.IndexOf('<') + 1, recvCpp.Length - recvCpp.IndexOf('<') - 2));
        foreach (var v in extra)
        {
            if (!bound.TryGetValue(v, out var te))
                return "";
            var cpp = _w.CppTypeNameOrNull(te);
            if (cpp == null)
                return "";
            names.Add(cpp);
        }
        return "<" + string.Join(", ", names) + ">";
    }

    private static string OperatorOf(TirCall call)
        => call.Args.Count == 1 ? Operators.NameToUnaryOperator(call.Name)
            : call.Args.Count == 2 ? Operators.NameToBinaryOperator(call.Name) : null;

    /// <summary>Whether the preamble defines arithmetic for these operands: one float2/3/4 type, alone or with numbers.</summary>
    private bool IsVectorArithmetic(IReadOnlyList<string> types)
        => types.Any(CppWriter.IsVector)
            && types.All(t => CppWriter.IsVector(t) || t == _w.NumberCpp)
            && types.Where(CppWriter.IsVector).Distinct().Count() == 1;

    private bool TryWriteOperator(TirCall call)
    {
        var args = call.Args;
        var op = OperatorOf(call);
        if (op == null)
            return false;

        var types = args.Select(a => _w.CppTypeNameOrNull(a.Type)).ToList();
        if (types.Any(t => t == null))
            return false;

        var allScalarNumeric = types.All(t => t == _w.NumberCpp || t == _w.IntegerCpp);
        var allBool = types.All(t => t == "bool");
        var vectorish = IsVectorArithmetic(types);
        var sameType = types.Distinct().Count() == 1;
        IReadOnlyList<string> sFields = null;
        // A record that is not a native vector has only the arithmetic and equality the program gives it. Where the
        // program declares the operator with a body, that body is its meaning: the product of two intervals is not
        // the product of their ends (compiler-693).
        var isDeclared = call.Callee?.Body != null;
        var structOps = types.Count > 0
                        && !isDeclared
                        && _w.TryFloatComponents(types[0], out sFields)
                        && sFields.Count >= 2 && sFields.Count <= 4
                        && !CppWriter.IsVector(types[0])
                        && types.All(t => t == types[0] || t == _w.NumberCpp);

        bool ok;
        switch (op)
        {
            case "+": case "-": case "*": case "/":
                ok = allScalarNumeric || vectorish || structOps;
                break;
            case "%":
                ok = allScalarNumeric || structOps;
                break;
            case "<": case ">": case "<=": case ">=":
                ok = allScalarNumeric;
                break;
            case "==": case "!=":
                // Defined for scalars, for the vector types and for every emitted struct.
                ok = sameType && (!isDeclared || UsesCpuLambdas || _w.IsScalarCpp(types[0]) || CppWriter.IsVector(types[0]));
                if (ok && !_w.IsScalarCpp(types[0]) && !_w.HoldsNoArenaMemory(args[0].Type))
                    HostReason ??= $"it compares {types[0]} values";
                break;
            case "&&": case "||": case "!":
                ok = allBool;
                break;
            default:
                ok = false; // bitwise ops: rarely used, keep the POC simple
                break;
        }
        if (!ok)
            return false;

        if (structOps && (op == "+" || op == "-" || op == "*" || op == "/" || op == "%"))
        {
            var resultCpp = _w.CppTypeNameOrNull(call.Type) ?? types[0];
            WriteStructComponentOp(op, args, types, sFields, resultCpp);
            return true;
        }

        if (args.Count == 1)
        {
            Write($"({op}");
            WriteNode(args[0]);
            Write(")");
            return true;
        }

        // C++ % is integer only; float modulo is fmodf.
        if (op == "%" && types.Any(t => t == _w.NumberCpp))
        {
            Write("fmodf(");
            WriteNode(args[0]);
            Write(", ");
            WriteNode(args[1]);
            Write(")");
            return true;
        }

        // 0.0 / 0.0 is how the library spells NaN; C++ rejects a constant division by zero (C2124).
        // The Cpu dialect names the limits of its number type; the others use the float constants of <cmath>,
        // which device code accepts.
        if (op == "/" && TryNumberLiteral(args[1], out var divisor) && divisor == 0.0
            && TryNumberLiteral(args[0], out var dividend))
        {
            var (nan, infinity) = UsesCpuLambdas
                ? ($"std::numeric_limits<{_w.NumberCpp}>::quiet_NaN()", $"std::numeric_limits<{_w.NumberCpp}>::infinity()")
                : ("NAN", "INFINITY");
            // A divisor of -0.0 turns the sign of the quotient.
            Write(dividend == 0.0 ? nan : dividend > 0 != double.IsNegative(divisor) ? infinity : $"(-{infinity})");
            return true;
        }

        Write("(");
        WriteNode(args[0]);
        Write($" {op} ");
        WriteNode(args[1]);
        Write(")");
        return true;
    }

    // The value of a Number literal, looking through a coercion and a unary minus.
    private static bool TryNumberLiteral(TirNode n, out double value)
    {
        n = TirRewrite.StripCoerce(n);
        if (n is TirCall { Args.Count: 1 } neg && Operators.NameToUnaryOperator(neg.Name) == "-"
            && TryNumberLiteral(neg.Args[0], out var inner))
        {
            value = -inner;
            return true;
        }
        value = 0.0;
        return n is TirLiteral { LiteralType: LiteralTypesEnum.Number } lit
               && double.TryParse(lit.Value.ToLiteralString().TrimEnd('f', 'F'), System.Globalization.NumberStyles.Float,
                   System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    private void WriteStructComponentOp(string op, IReadOnlyList<TirNode> args,
        IReadOnlyList<string> types, IReadOnlyList<string> fields, string resultCpp)
    {
        // Point2D - Point2D may be typed as Vector2 (float2) via IDifference — honor the
        // call's result type, not the operand struct.
        var asVector = CppWriter.IsVector(resultCpp);
        var ret = asVector ? resultCpp
            : (types[0] == _w.NumberCpp ? types[1] : (resultCpp ?? types[0]));
        if (asVector)
            Write($"make_{ret}(");
        else
            Write($"{ret}{{ ");
        // An operand may be typed as the point it stands for and still be written as a native vector, whose fields differ.
        var fieldsOf = args.Select(a => InferExprCppType(a) is { } cpp && CppWriter.IsVector(cpp) ? CppWriter.VectorFieldNames(cpp) : fields).ToList();
        void WriteOperand(int operand, int component)
        {
            WriteNode(args[operand]);
            if (types[operand] != _w.NumberCpp)
                Write($".{fieldsOf[operand][component]}");
        }
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0) Write(", ");
            if (args.Count == 1)
            {
                Write($"({op}");
                WriteOperand(0, i);
                Write(")");
                continue;
            }
            var modulo = op == "%";
            Write(modulo ? "fmodf(" : "(");
            WriteOperand(0, i);
            Write(modulo ? ", " : $" {op} ");
            WriteOperand(1, i);
            Write(")");
        }
        Write(asVector ? ")" : " }");
    }
}
