// Defines the typed intermediate representation shared by checking, execution, and code generation.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>
    /// The Typed IR (TIR): a small, fully-typed, fully-resolved node model produced by the
    /// <see cref="Elaborator"/> from a solved function. Every node carries its solved (zonked)
    /// <see cref="TypeExpression"/> — null only on the pure-statement nodes — and the originating
    /// <see cref="Symbol"/> for diagnostics.
    ///
    /// The point of the TIR is to record, once, everything the writers currently re-derive at emit
    /// time: which overload a call resolved to (<see cref="TirCall.Callee"/>), its instantiated
    /// signature, how it should be emitted (<see cref="EmissionKind"/>), and — crucially — every
    /// implicit conversion, made explicit as a <see cref="TirCoerce"/> node instead of an emit-time
    /// guess. The interpreter executes this tree, and <c>TirEmitSource</c> is what the writers emit.
    /// C# optimization markers are added later, in the C# writer, and are not part of this vocabulary.
    /// </summary>
    public abstract class TirNode
    {
        /// <summary>The solved (zonked) type of this node; null on statement nodes that have no value.</summary>
        public TypeExpression Type { get; }

        /// <summary>The symbol this node was elaborated from (for diagnostics / source location).</summary>
        public Symbol Origin { get; }

        protected TirNode(TypeExpression type, Symbol origin)
            => (Type, Origin) = (type, origin);

        /// <summary>The immediate TIR children, for tree walks. Default: none.</summary>
        public virtual IEnumerable<TirNode> Children => Enumerable.Empty<TirNode>();

        /// <summary>This node rebuilt with <paramref name="children"/> substituted positionally for
        /// <see cref="Children"/> (same order, same count, nulls preserved). Childless nodes — and
        /// nodes whose children are not rewritable — return themselves. Overriding this alongside
        /// <see cref="Children"/> is what lets a generic rewrite reach every node kind, including
        /// the emission-only markers a writer defines outside this assembly.</summary>
        public virtual TirNode WithChildren(IReadOnlyList<TirNode> children) => this;

        /// <summary>This node and every transitive child, pre-order.</summary>
        /// <summary>This node and everything below it, parents first. One explicit stack: nested iterators
        /// pass every node up through each of its ancestors, which is a real cost on deep inlined bodies.</summary>
        public IEnumerable<TirNode> Descendants()
        {
            yield return this;
            var pending = new Stack<IEnumerator<TirNode>>();
            pending.Push(Children.GetEnumerator());
            while (pending.Count > 0)
            {
                var children = pending.Peek();
                if (!children.MoveNext())
                {
                    pending.Pop().Dispose();
                    continue;
                }
                if (children.Current == null)
                    continue;
                yield return children.Current;
                pending.Push(children.Current.Children.GetEnumerator());
            }
        }
    }

    /// <summary>How a resolved <see cref="TirCall"/> is meant to be emitted. Derived from the callee's
    /// <see cref="FunctionType"/> plus call shape by the elaborator; a classification for future
    /// writers, not yet consumed.</summary>
    public enum EmissionKind
    {
        InstanceMethod, // receiver.Method(args)
        Property,       // receiver.Member          (field getter / no-arg member)
        StaticMethod,   // Lib.Method(args)         (0-parameter / non-receiver)
        Operator,       // a + b, -x                (operator-named)
        Constructor,    // new T(args)
        Conversion,     // implicit/explicit cast   (Cast fn or type-named 1-arg)
        Intrinsic,      // handwritten runtime call
    }

    // --- leaves --------------------------------------------------------------

    public class TirLiteral : TirNode
    {
        public object Value { get; }
        public LiteralTypesEnum LiteralType { get; }
        public TirLiteral(object value, LiteralTypesEnum literalType, TypeExpression type, Symbol origin)
            : base(type, origin) => (Value, LiteralType) = (value, literalType);
        public override string ToString() => $"{Value}";
    }

    public class TirParameter : TirNode
    {
        public ParameterDef Def { get; }
        public TirParameter(ParameterDef def, TypeExpression type, Symbol origin)
            : base(type, origin) => Def = def;
        public override string ToString() => Def?.Name ?? "<param>";
    }

    public class TirVariable : TirNode
    {
        public VariableDef Def { get; }
        public TirVariable(VariableDef def, TypeExpression type, Symbol origin)
            : base(type, origin) => Def = def;
        public override string ToString() => Def?.Name ?? "<var>";
    }

    /// <summary>A bare type reference used as a value (e.g. a static qualifier). A reference bound
    /// through a <c>TypeRefSymbol</c> emits as the bare type name (<c>Self</c> → <c>Time</c>); one
    /// that reached the body as a raw <c>TypeExpression</c> emits namespace-qualified
    /// (<c>Ara3D.Geometry.Number</c>) — mirroring the two paths in the current writer.</summary>
    public class TirTypeRef : TirNode
    {
        public TypeDef TypeDef { get; }
        public bool NamespaceQualified { get; }
        public TirTypeRef(TypeDef typeDef, TypeExpression type, Symbol origin, bool namespaceQualified = false)
            : base(type, origin) => (TypeDef, NamespaceQualified) = (typeDef, namespaceQualified);
        public override string ToString() => TypeDef?.Name ?? "<type>";
    }

    /// <summary>A local variable declaration statement (<c>var x = value;</c>). Also synthesized by
    /// the emit-side lambda-capture hoist, mirroring the current writer's
    /// <c>RewriteLambdasCapturingVars</c>.</summary>
    public class TirLet : TirNode
    {
        public VariableDef Def { get; }
        public TirNode Value { get; }
        public TirLet(VariableDef def, TirNode value, TypeExpression type, Symbol origin)
            : base(type, origin) => (Def, Value) = (def, value);
        public override IEnumerable<TirNode> Children => new[] { Value };
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirLet(Def, children[0], Type, Origin);
        public override string ToString() => $"var {Def?.Name} = {Value};";
    }

    /// <summary>The <c>default</c> keyword. Its type is entirely contextual (carried in Type).</summary>
    public class TirDefault : TirNode
    {
        public TirDefault(TypeExpression type, Symbol origin) : base(type, origin) { }
        public override string ToString() => $"default({Type})";
    }

    /// <summary>A bare name in value position — a reference to a function group with several
    /// overloads (mixed arity, or multiple nullary constants like <c>One</c>/<c>Zero</c>), which
    /// the current writer emits as the bare name and lets C# member lookup bind (typically to a
    /// handwritten static on the enclosing struct). Purely syntactic; the type is a best-effort
    /// context annotation.</summary>
    public class TirName : TirNode
    {
        public string Name { get; }
        public TirName(string name, TypeExpression type, Symbol origin) : base(type, origin) => Name = name;
        public override string ToString() => Name;
    }

    // --- calls & coercions ---------------------------------------------------

    /// <summary>A call to a named overload. Usually resolved (a winning callee plus its
    /// instantiated signature); a SYNTACTIC call carries a null <see cref="Callee"/> and just the
    /// name — the call's target is invisible to the compiler (a handwritten intrinsic member like
    /// <c>Matrix4x4.CreateTranslation</c>) or was not resolved, but its emission is still fully
    /// determined by name + shape, exactly as the current writer emits it. Arguments have
    /// conversions already wrapped in <see cref="TirCoerce"/>.</summary>
    public class TirCall : TirNode
    {
        public FunctionDef Callee { get; }
        public EmissionKind EmissionKind { get; }
        public IReadOnlyList<TypeExpression> ParameterTypes { get; }
        public TypeExpression ReturnType { get; }
        public IReadOnlyList<TirNode> Args { get; }
        public string Name { get; }

        public TirCall(FunctionDef callee, EmissionKind emissionKind,
            IReadOnlyList<TypeExpression> parameterTypes, TypeExpression returnType,
            IReadOnlyList<TirNode> args, TypeExpression type, Symbol origin, string name = null)
            : base(type, origin)
        {
            Callee = callee;
            EmissionKind = emissionKind;
            ParameterTypes = parameterTypes ?? new List<TypeExpression>();
            ReturnType = returnType;
            Args = args ?? new List<TirNode>();
            Name = name ?? callee?.Name;
        }

        public override IEnumerable<TirNode> Children => Args;
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirCall(Callee, EmissionKind, ParameterTypes, ReturnType, children, Type, Origin, Name);
        public override string ToString() => $"{Name}[{EmissionKind}]({string.Join(", ", Args)})";
    }

    /// <summary>An explicit implicit-conversion: <see cref="Inner"/> (of <see cref="FromType"/>) is
    /// coerced to <see cref="ToType"/> via <see cref="ConversionFn"/>. THE point of this phase — the
    /// conversion class (Vector3(0.0), Number → Angle) is a deliberate IR node, not an emit-time
    /// guess.</summary>
    public class TirCoerce : TirNode
    {
        public TirNode Inner { get; }
        public TypeExpression FromType { get; }
        public TypeExpression ToType { get; }
        public IFunction ConversionFn { get; }

        public TirCoerce(TirNode inner, TypeExpression fromType, TypeExpression toType, IFunction conversionFn, Symbol origin)
            : base(toType, origin)
        {
            Inner = inner;
            FromType = fromType;
            ToType = toType;
            ConversionFn = conversionFn;
        }

        public override IEnumerable<TirNode> Children => new[] { Inner };
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirCoerce(children[0], FromType, ToType, ConversionFn, Origin);
        public override string ToString() => $"coerce<{FromType}→{ToType}>({Inner})";
    }

    /// <summary>Applying a function *value* (a function-typed parameter/variable, a lambda, or the
    /// result of another call). Distinct from resolving a named overload — there is no callee
    /// FunctionDef and no EmissionKind; a writer emits it as an invocation.</summary>
    public class TirInvoke : TirNode
    {
        public TirNode Target { get; }
        public IReadOnlyList<TirNode> Args { get; }

        public TirInvoke(TirNode target, IReadOnlyList<TirNode> args, TypeExpression type, Symbol origin)
            : base(type, origin)
        {
            Target = target;
            Args = args ?? new List<TirNode>();
        }

        public override IEnumerable<TirNode> Children => new[] { Target }.Concat(Args);
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirInvoke(children[0], children.Skip(1).ToList(), Type, Origin);
        public override string ToString() => $"{Target}.invoke({string.Join(", ", Args)})";
    }

    // --- compound expressions ------------------------------------------------

    public class TirConditional : TirNode
    {
        public TirNode Condition { get; }
        public TirNode IfTrue { get; }
        public TirNode IfFalse { get; }

        public TirConditional(TirNode condition, TirNode ifTrue, TirNode ifFalse, TypeExpression type, Symbol origin)
            : base(type, origin) => (Condition, IfTrue, IfFalse) = (condition, ifTrue, ifFalse);

        public override IEnumerable<TirNode> Children => new[] { Condition, IfTrue, IfFalse };
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirConditional(children[0], children[1], children[2], Type, Origin);
        public override string ToString() => $"({Condition} ? {IfTrue} : {IfFalse})";
    }

    public class TirNew : TirNode
    {
        public TypeExpression NewType { get; }
        public IReadOnlyList<TirNode> Args { get; }

        public TirNew(TypeExpression newType, IReadOnlyList<TirNode> args, TypeExpression type, Symbol origin)
            : base(type, origin)
        {
            NewType = newType;
            Args = args ?? new List<TirNode>();
        }

        public override IEnumerable<TirNode> Children => Args;
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirNew(NewType, children, Type, Origin);
        public override string ToString() => $"new {NewType}({string.Join(", ", Args)})";
    }

    public class TirArray : TirNode
    {
        public IReadOnlyList<TirNode> Elements { get; }

        public TirArray(IReadOnlyList<TirNode> elements, TypeExpression type, Symbol origin)
            : base(type, origin) => Elements = elements ?? new List<TirNode>();

        public override IEnumerable<TirNode> Children => Elements;
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirArray(children, Type, Origin);
        public override string ToString() => $"[{string.Join(", ", Elements)}]";
    }

    public class TirAssign : TirNode
    {
        public TirNode LValue { get; }
        public TirNode RValue { get; }

        public TirAssign(TirNode lvalue, TirNode rvalue, TypeExpression type, Symbol origin)
            : base(type, origin) => (LValue, RValue) = (lvalue, rvalue);

        public override IEnumerable<TirNode> Children => new[] { LValue, RValue };
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirAssign(children[0], children[1], Type, Origin);
        public override string ToString() => $"({LValue} = {RValue})";
    }

    public class TirLambda : TirNode
    {
        public IReadOnlyList<ParameterDef> Parameters { get; }
        public TirNode Body { get; }

        public TirLambda(IReadOnlyList<ParameterDef> parameters, TirNode body, TypeExpression type, Symbol origin)
            : base(type, origin)
        {
            Parameters = parameters ?? new List<ParameterDef>();
            Body = body;
        }

        public override IEnumerable<TirNode> Children => new[] { Body };
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirLambda(Parameters, children[0], Type, Origin);
        public override string ToString()
            => $"({string.Join(", ", Parameters.Select(p => p.Name))}) => {Body}";
    }

    /// <summary>Total-elaboration fallback: a call (or other symbol) the solver could not resolve
    /// cleanly. Keeps the pass total and the tree walkable (any child args are still elaborated).</summary>
    public class TirUnresolved : TirNode
    {
        public Symbol Original { get; }
        public string Reason { get; }
        public IReadOnlyList<TirNode> ChildNodes { get; }

        public TirUnresolved(Symbol original, string reason, IReadOnlyList<TirNode> children = null)
            : base(null, original)
        {
            Original = original;
            Reason = reason;
            ChildNodes = children ?? new List<TirNode>();
        }

        public override IEnumerable<TirNode> Children => ChildNodes;
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirUnresolved(Original, Reason, children);
        public override string ToString() => $"<unresolved {Original?.Name}: {Reason}>";
    }

    // --- statements ----------------------------------------------------------

    public class TirBlock : TirNode
    {
        public IReadOnlyList<TirNode> Statements { get; }
        public TirBlock(IReadOnlyList<TirNode> statements, Symbol origin)
            : base(null, origin) => Statements = statements ?? new List<TirNode>();
        public override IEnumerable<TirNode> Children => Statements;
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirBlock(children, Origin);
        public override string ToString() => $"{{ {string.Join("; ", Statements)} }}";
    }

    public class TirReturn : TirNode
    {
        public TirNode Value { get; }
        public TirReturn(TirNode value, Symbol origin) : base(value?.Type, origin) => Value = value;
        public override IEnumerable<TirNode> Children => new[] { Value };
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirReturn(children[0], Origin);
        public override string ToString() => $"return {Value};";
    }

    public class TirIf : TirNode
    {
        public TirNode Condition { get; }
        public TirNode IfTrue { get; }
        public TirNode IfFalse { get; }
        public TirIf(TirNode condition, TirNode ifTrue, TirNode ifFalse, Symbol origin)
            : base(null, origin) => (Condition, IfTrue, IfFalse) = (condition, ifTrue, ifFalse);
        public override IEnumerable<TirNode> Children => new[] { Condition, IfTrue, IfFalse };
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirIf(children[0], children[1], children[2], Origin);
        public override string ToString() => $"if ({Condition}) {IfTrue} else {IfFalse}";
    }

    public class TirLoop : TirNode
    {
        public TirNode Condition { get; }
        public TirNode Body { get; }
        public TirLoop(TirNode condition, TirNode body, Symbol origin)
            : base(null, origin) => (Condition, Body) = (condition, body);
        public override IEnumerable<TirNode> Children => new[] { Condition, Body };
        public override TirNode WithChildren(IReadOnlyList<TirNode> children)
            => new TirLoop(children[0], children[1], Origin);
        public override string ToString() => $"while ({Condition}) {Body}";
    }

    // --- top level -----------------------------------------------------------

    /// <summary>A fully elaborated function: the original definition plus its TIR body. The
    /// solver-ZONKED signature (when the elaborator had a solver) carries the declared signature
    /// with every type variable chased to its terminal form — the same form the body's residual
    /// variables appear in, so monomorphization can pair it against a reified ground signature to
    /// bind them.</summary>
    public class TirFunction
    {
        public FunctionDef Original { get; }
        public IReadOnlyList<ParameterDef> Parameters { get; }
        public TypeExpression ReturnType { get; }
        public TirNode Body { get; }
        public IReadOnlyList<TypeExpression> ZonkedParameterTypes { get; }
        public TypeExpression ZonkedReturnType { get; }

        public TirFunction(FunctionDef original, IReadOnlyList<ParameterDef> parameters, TypeExpression returnType, TirNode body,
            IReadOnlyList<TypeExpression> zonkedParameterTypes = null, TypeExpression zonkedReturnType = null)
        {
            Original = original;
            Parameters = parameters ?? new List<ParameterDef>();
            ReturnType = returnType;
            Body = body;
            ZonkedParameterTypes = zonkedParameterTypes;
            ZonkedReturnType = zonkedReturnType;
        }

        /// <summary>Every TIR node in the body, pre-order (empty when there is no body).</summary>
        public IEnumerable<TirNode> AllNodes => Body?.Descendants() ?? Enumerable.Empty<TirNode>();
    }
}
