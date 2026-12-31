// Builds typed intermediate representation nodes from solved function constraints.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>
    /// The elaborate pass: walks a normalized function body plus the solver's recorded decisions
    /// (<see cref="TypeCheckResult.ResolvedCalls"/>) and produces a fully-typed, fully-resolved
    /// <see cref="TirFunction"/> (see <see cref="Tir"/>). This is where the emit-time heuristics
    /// start to die: a resolved call becomes a <see cref="TirCall"/> carrying its winning callee, its
    /// instantiated signature, and an <see cref="EmissionKind"/>; an argument that matched via an
    /// implicit conversion becomes an explicit <see cref="TirCoerce"/> node.
    ///
    /// It is TOTAL: a call the solver could not resolve becomes a <see cref="TirUnresolved"/> node
    /// plus an <c>ELB001</c> info diagnostic — the pass never throws. The resulting tree is what
    /// the interpreter and the writers consume.
    /// </summary>
    public class Elaborator
    {
        public Compilation Compilation { get; }
        public List<CheckDiagnostic> Diagnostics { get; } = new List<CheckDiagnostic>();

        private TypeCheckResult _result;

        public ElaborationOptions Options { get; }

        /// <summary>What the optimizing rewrites of <see cref="Options"/> changed so far.</summary>
        public ElaborationStats Stats { get; }

        // The match scrutinees worth binding once (TKT-1138), by identity: the node a match's tag
        // tests and field reads all hold.
        private readonly HashSet<TirNode> _scrutinees = new HashSet<TirNode>(ReferenceEqualityComparer.Instance);

        public Elaborator(Compilation compilation, ElaborationOptions options = null, ElaborationStats stats = null)
            => (Compilation, Options, Stats) = (compilation, options ?? new ElaborationOptions(), stats ?? new ElaborationStats());

        /// <summary>Elaborate one solved function into TIR. Reuses the normalized body the solver
        /// checked, so the recorded call decisions line up by identity. The function's declared
        /// signature is also recorded SOLVER-ZONKED: the body's residual type variables all appear
        /// in terminal (fully-chased) form, so the zonked signature is the form monomorphization
        /// can pair against a reified ground signature to bind them (see
        /// <see cref="TypeSubstitution.FromSignature"/>).</summary>
        public TirFunction Elaborate(TypeCheckResult result)
        {
            _result = result;
            var f = result.Normalized ?? result.Function;
            _scrutinees.Clear();
            var body = ElaborateStatement(f?.Body);
            if (Options.BindMatchScrutinees)
                body = new TirScrutineeBinding(_scrutinees, Stats).Body(body);
            if (Options.SinkBindings)
            {
                body = TirSinkBindings.Rewrite(body, new TirFacts(), out var sunk);
                Stats.SunkBindings += sunk;
            }
            var zonkedParams = f?.Parameters?.Select(p => result.Solver.Zonk(p.Type)).ToList();
            var zonkedReturn = f != null ? result.Solver.Zonk(f.ReturnType) : null;
            return new TirFunction(f, f?.Parameters, f?.ReturnType, body, zonkedParams, zonkedReturn);
        }

        private TypeExpression TypeOf(Expression e)
            => _result?.TypeOf(e);

        // A match binder → its field-projection TIR on the subject. Populated by ElaborateMatch
        // before an arm body is elaborated; consulted in the VariableRefSymbol case. Binder defs
        // are globally unique, so entries never collide across matches/functions.
        private readonly Dictionary<VariableDef, TirNode> _matchBinderProjections
            = new Dictionary<VariableDef, TirNode>();

        /// <summary>Lower a <c>match</c> (wave-2, plato-232) into a tag-conditional chain of
        /// EXISTING TIR nodes — no new node type. Each non-terminal case tests a per-case predicate
        /// (<c>subject.Is&lt;Case&gt;</c>, a struct method the writer emits), and the last case in
        /// declaration order is the unconditional <c>else</c> (exhaustiveness guarantees the subject
        /// is one of the cases). Binders lower to field projections (<c>subject.Case_Field</c>). The
        /// predicate/projection calls are SYNTACTIC (null callee) so they are ground even in the
        /// minimal self-contained fixtures whose primitives declare no operators.</summary>
        private TirNode ElaborateMatch(MatchExpression me, TypeExpression matchType)
        {
            if (me.SumType == null || !me.SumType.IsSum)
                return new TirUnresolved(me, "match subject is not a sum type");

            var subject = ElaborateExpr(me.Scrutinee);
            if (Options.BindMatchScrutinees && subject != null && !TirScrutineeBinding.IsTrivial(subject))
                _scrutinees.Add(subject);
            var sum = me.SumType;
            var boolType = Compilation?.GetTypeDef("Boolean")?.ToTypeExpression();

            // Case fields use declaration parameters. A match reads the payload of the
            // actual subject, including nested uses such as Array<T>.
            var payload = TypeSubstitution.Empty;
            if (sum.TypeParameters.Count > 0 && subject?.Type?.Def == sum
                && subject.Type.TypeArgs.Count == sum.TypeParameters.Count)
                payload = new TypeSubstitution(sum.TypeParameters
                    .Select((p, i) => (p.Name, Type: subject.Type.TypeArgs[i]))
                    .ToDictionary(p => p.Name, p => p.Type));

            // Register each arm's binders as field projections on the subject.
            foreach (var arm in me.Arms)
            {
                var caseDef = sum.Cases.FirstOrDefault(c => c.Name == arm.CaseName);
                if (caseDef == null)
                    continue;
                for (var i = 0; i < arm.Binders.Count && i < caseDef.Fields.Count; i++)
                {
                    var field = caseDef.Fields[i];
                    var fieldType = payload.IsEmpty ? field.Type : payload.Apply(field.Type);
                    _matchBinderProjections[arm.Binders[i]] = new TirCall(
                        null, EmissionKind.Property, null, fieldType,
                        new List<TirNode> { subject }, fieldType, me, field.FlatName);
                }
            }

            // Build the chain in DECLARATION order; the last declared case that has an arm is the
            // unconditional else. (Cases are mutually exclusive, so the order of the tag tests is
            // irrelevant to correctness; using declaration order keeps the output deterministic.)
            var ordered = sum.Cases
                .Select(c => (Case: c, Arm: me.Arms.FirstOrDefault(a => a.CaseName == c.Name)))
                .Where(p => p.Arm != null)
                .ToList();
            if (ordered.Count == 0)
                return new TirUnresolved(me, "match has no arms for the sum's cases");

            var last = ordered[ordered.Count - 1];
            TirNode node = ElaborateExpr(last.Arm.Body);
            var resultType = matchType ?? node?.Type;
            for (var i = ordered.Count - 2; i >= 0; i--)
            {
                var (caseDef, arm) = ordered[i];
                var cond = new TirCall(null, EmissionKind.Property, null, boolType,
                    new List<TirNode> { subject }, boolType, me, caseDef.PredicateName);
                node = new TirConditional(cond, ElaborateExpr(arm.Body), node, resultType, me);
            }
            return node;
        }

        // --- statements ----------------------------------------------------------

        public TirNode ElaborateStatement(Symbol s)
        {
            switch (s)
            {
                case null:
                    return null;

                case Expression e:
                    return ElaborateExpr(e);

                case ReturnStatement r:
                    return new TirReturn(ElaborateStatement(r.Expression), r);

                case ExpressionStatement es:
                    return ElaborateExpr(es.Expression);

                case BlockStatement b:
                    return CountedForEach.Rewrite(new TirBlock(b.Symbols.Select(ElaborateStatement).Where(n => n != null).ToList(), b));

                case MultiStatement m:
                    return new TirBlock(m.Symbols.Select(ElaborateStatement).Where(n => n != null).ToList(), m);

                case IfStatement iff:
                    return new TirIf(ElaborateStatement(iff.Condition), ElaborateStatement(iff.IfTrue),
                        ElaborateStatement(iff.IfFalse), iff);

                case LoopStatement l:
                    return new TirLoop(ElaborateStatement(l.Condition), ElaborateStatement(l.Body), l);

                case CommentStatement:
                    return null;

                case VariableDef vd:
                {
                    // A local variable declaration: `var x = value;`.
                    var value = vd.Value is Expression ve ? ElaborateExpr(ve) : ElaborateStatement(vd.Value);
                    return new TirLet(vd, value, value?.Type, vd);
                }

                default:
                    return new TirUnresolved(s, $"unhandled statement {s.GetType().Name}");
            }
        }

        // --- expressions ---------------------------------------------------------

        public TirNode ElaborateExpr(Expression e)
        {
            if (e == null)
                return null;

            var type = TypeOf(e);
            switch (e)
            {
                case Literal lit:
                    return new TirLiteral(lit.Value, lit.TypeEnum, type, lit);

                case ParameterRefSymbol p:
                    return new TirParameter(p.Def, type ?? p.Def?.Type, p);

                case VariableRefSymbol v:
                    // A match binder reference lowers to a field projection on the subject
                    // (`seg.Quadratic_Control`) registered by ElaborateMatch.
                    if (v.Def != null && _matchBinderProjections.TryGetValue(v.Def, out var proj))
                        return proj;
                    return new TirVariable(v.Def, type ?? v.Def?.Type, v);

                case TypeRefSymbol t:
                    return new TirTypeRef(t.Def, type, t);

                case FunctionCall fc:
                    return ElaborateCall(fc);

                case ConditionalExpression c:
                    return new TirConditional(ElaborateExpr(c.Condition), ElaborateExpr(c.IfTrue),
                        ElaborateExpr(c.IfFalse), type, c);

                case MatchExpression m:
                    return ElaborateMatch(m, type);

                case NewExpression n:
                    return ArgumentsByField(n) is { } byField
                        ? new TirNew(n.Type, byField.Select(ElaborateExpr).ToList(), type ?? n.Type, n)
                        : new TirUnresolved(n, "the named arguments do not fit the fields");

                case ArrayLiteral arr:
                    return new TirArray(arr.Expressions.Select(ElaborateExpr).ToList(), type, arr);

                case Assignment asg:
                    return new TirAssign(ElaborateExpr(asg.LValue), ElaborateExpr(asg.RValue), type, asg);

                case Lambda lam:
                    return new TirLambda(lam.Function?.Parameters, ElaborateStatement(lam.Function?.Body), type, lam);

                case KeywordRefSymbol k:
                    // `default` in value position; its type is contextual.
                    return new TirDefault(type, k);

                case TypeExpression te:
                    // A raw type expression in value position (`Number.MinValue`'s receiver): a
                    // namespace-qualified static access in the emitted C#.
                    return new TirTypeRef(te.Def, type ?? te, te, namespaceQualified: true);

                case FunctionGroupRefSymbol g
                    when g.Def?.Functions != null && g.Def.Functions.Count == 1
                         && g.Def.Functions[0].NumParameters == 0:
                    // A bare reference to a unique nullary function is a CONSTANT — the writer
                    // emits `Constants.<Name>`; a zero-argument TirCall renders identically.
                    return new TirCall(g.Def.Functions[0], EmissionKind.StaticMethod,
                        null, g.Def.Functions[0].ReturnType,
                        null, type ?? g.Def.Functions[0].ReturnType, g);

                case FunctionGroupRefSymbol g:
                    // A bare group reference left in value position (a mixed-arity group the
                    // normalizer does not eta-expand: `One`, `Zero`, `Epsilon`). The current
                    // writer emits the bare name and lets C# member lookup bind it; mirror that.
                    return new TirName(g.Name, type, g);

                default:
                    return new TirUnresolved(e, $"unhandled expression {e.GetType().Name}");
            }
        }

        /// <summary>The arguments of `new T(...)` in the order of T's fields; null when names do not fit them.</summary>
        private static IReadOnlyList<Expression> ArgumentsByField(NewExpression n)
            => n.ArgNames == null ? n.Args
                : ArgumentOrder.Of(ArgumentOrder.NamesOf(n.Type.Def), n.ArgNames).ArgumentOf?.Select(i => n.Args[i]).ToList();

        private TirNode UnmatchedNames(FunctionCall fc)
            => new TirUnresolved(fc, "the named arguments fit no function", fc.Args.Select(ElaborateExpr).ToList());

        private TirNode ElaborateCall(FunctionCall fc)
        {
            var type = TypeOf(fc);

            // The `default` keyword desugars to a nullary call on a KeywordRefSymbol.
            if (fc.Function is KeywordRefSymbol)
                return new TirDefault(type, fc);

            // `Axis3D.Y` — a nullary sum case. The writer emits every case as a static FACTORY
            // METHOD on the tagged struct, so this must render `Axis3D.Y()`. The syntactic path
            // would read the `a.b` shape as a property and emit `Axis3D.Y`, which does not compile.
            if (fc.Function is FunctionGroupRefSymbol sg && SumCaseAccess.Resolve(fc, sg.Name) is TypeDef sum)
            {
                var sumType = type ?? sum.ToTypeExpression();
                return new TirCall(null, EmissionKind.StaticMethod, null, sumType,
                    new List<TirNode> { ElaborateExpr(fc.Args[0]) }, sumType, fc, sg.Name);
            }

            // `BrepCurve.Line(seg)` — a qualified PAYLOAD case constructor (plato-332). Same static
            // factory as above, now with the payload as trailing arguments: renders
            // `BrepCurve.Line(seg)`. Handled ahead of the resolved-call branch because the solver
            // resolved it against the TRAILING arguments only (see ConstraintGenerator), so the
            // recorded signature's arity does not match fc.Args.
            if (fc.Function is FunctionGroupRefSymbol pg && SumCaseAccess.ResolvePayload(fc, pg.Name) is TypeDef psum)
            {
                var sumType = type ?? psum.ToTypeExpression();
                var made = _result != null && _result.ResolvedCalls.TryGetValue(fc, out var m) ? m : null;
                if (made == null && fc.ArgNames != null)
                    return UnmatchedNames(fc);
                var payload = made?.Arguments ?? fc.Args.Skip(1);
                return new TirCall(null, EmissionKind.StaticMethod, null, sumType,
                    payload.Prepend(fc.Args[0]).Select(ElaborateExpr).ToList(), sumType, fc, pg.Name);
            }

            // Applying a function VALUE (function-typed parameter/variable, a lambda, or another
            // call's result) — not a named overload, so there is no callee/EmissionKind.
            if (!(fc.Function is FunctionGroupRefSymbol))
            {
                var target = ElaborateExpr(fc.Function);
                var invokeArgs = fc.Args.Select(ElaborateExpr).ToList();
                return new TirInvoke(target, invokeArgs, type, fc);
            }

            // A resolved named overload: emit a typed call, wrapping any conversion argument.
            // The recorded signature is re-zonked LIVE: CommitCandidate snapshots it at commit
            // time, and unifications that landed later (a forced overload, a return coercion) may
            // have ground its variables further.
            if (_result != null && _result.ResolvedCalls.TryGetValue(fc, out var rc) && rc.Callee != null)
            {
                var kind = DeriveEmissionKind(rc.Callee, fc);
                var paramTypes = rc.ParameterTypes?.Select(t => _result.Solver.Zonk(t)).ToList();
                var returnType = _result.Solver.Zonk(rc.ReturnType);
                var args = new List<TirNode>(rc.Arguments.Count);
                for (var i = 0; i < rc.Arguments.Count; i++)
                {
                    var inner = ElaborateExpr(rc.Arguments[i]);
                    if (inner != null && rc.ArgKinds != null && i < rc.ArgKinds.Count
                        && rc.ArgKinds[i] == ArgMatchKind.Conversion)
                    {
                        var toType = paramTypes != null && i < paramTypes.Count ? paramTypes[i] : null;
                        var conv = rc.ArgConversions != null && i < rc.ArgConversions.Count ? rc.ArgConversions[i] : null;
                        inner = new TirCoerce(inner, inner.Type, toType, conv, rc.Arguments[i]);
                    }
                    args.Add(inner);
                }
                return ShortCircuit(new TirCall(rc.Callee, kind, paramTypes, returnType ?? type, args, type ?? returnType, fc));
            }

            // The order of named arguments is that of the function chosen, and none was; an error says why.
            if (fc.ArgNames != null)
                return UnmatchedNames(fc);

            // Unresolved call by name: emit a SYNTACTIC TirCall (null callee). Emission needs only
            // name + shape — exactly what the current writer uses — so an unresolvable call (a
            // handwritten intrinsic member the compiler cannot see, an ambiguous group) is still
            // rendered faithfully. Whether the body counts as ground is decided by its TYPES: an
            // un-typed result leaves the node non-ground and the body on the fallback path.
            Diagnostics.Add(new CheckDiagnostic(DiagnosticSeverity.Info, "ELB001",
                $"Call to '{fc.Function?.Name}' was not resolved by the solver; emitting a syntactic TIR call", fc));
            var syntacticArgs = fc.Args.Select(ElaborateExpr).ToList();
            return ShortCircuit(new TirCall(null, DeriveSyntacticEmissionKind(fc), null, null,
                syntacticArgs, type, fc, fc.Function?.Name));
        }

        /// <summary>Boolean <c>a &amp;&amp; b</c> and <c>a || b</c> become the conditionals of
        /// <see cref="TirShortCircuit"/>. Only the Boolean overloads short-circuit: an <c>And</c>
        /// or <c>Or</c> a library defines for its own type stays an ordinary call that evaluates
        /// both arguments.</summary>
        private TirNode ShortCircuit(TirCall call)
        {
            var isAnd = call.Name == "And";
            if (!isAnd && call.Name != "Or")
                return call;
            if (call.Args.Count != 2 || !call.Args.All(a => IsBoolean(a?.Type)) || !IsBoolean(call.Type))
                return call;
            return TirShortCircuit.Build(isAnd, call.Args[0], call.Args[1], call.Type, call.Origin);
        }

        private static bool IsBoolean(TypeExpression t)
            => (t?.Def?.Name ?? t?.Name) == "Boolean";

        /// <summary>Shape-only <see cref="EmissionKind"/> for a syntactic (unresolved) call —
        /// the same rules as <see cref="DeriveEmissionKind"/> minus the callee-driven cases.</summary>
        private EmissionKind DeriveSyntacticEmissionKind(FunctionCall call)
        {
            var name = call.Function?.Name;
            if (call.Args.Count == 1 && call.HasArgList && IsTypeName(name))
                return EmissionKind.Conversion;
            // A type-named call with an ARG LIST and more than one argument is a CONSTRUCTION
            // (`Vector2D(a.Cos, a.Sin)`). Without this it falls through to InstanceMethod and the
            // writer reads argument 0 as the receiver — `a.Cos().Vector2D(a.Sin())`. The resolved
            // path gets this from FunctionType.Constructor; a call inside a lambda body whose
            // argument types the solver could not ground arrives here instead.
            if (call.Args.Count > 1 && call.HasArgList && IsTypeName(name))
                return EmissionKind.Constructor;
            if (call.Args.Count == 1 && !call.HasArgList)
                return EmissionKind.Property;
            if (IsOperatorName(name))
                return EmissionKind.Operator;
            return call.Args.Count == 0 ? EmissionKind.StaticMethod : EmissionKind.InstanceMethod;
        }

        // --- emission-kind derivation -------------------------------------------

        /// <summary>
        /// Classify how a resolved call should be emitted, from the callee's <see cref="FunctionType"/>
        /// and the call's shape. First match wins:
        ///   Constructor; Cast/type-named-1-arg → Conversion; Field → Property; operator-named →
        ///   Operator; Intrinsic; no-arg member access → Property; else 0-param → StaticMethod,
        ///   ≥1-param → InstanceMethod.
        /// </summary>
        private EmissionKind DeriveEmissionKind(FunctionDef f, FunctionCall call)
        {
            switch (f.FunctionType)
            {
                case FunctionType.Constructor:
                    return EmissionKind.Constructor;
                case FunctionType.Cast:
                    return EmissionKind.Conversion;
                case FunctionType.Field:
                    return EmissionKind.Property;
            }

            // A type-named single-argument call is a conversion (Vector3(0.0), Point3D(v)) — the
            // callee's name is a generated type. Mirrors the writer's isConversionProperty rule.
            if (call != null && call.Args.Count == 1 && IsTypeName(f.Name))
                return EmissionKind.Conversion;

            // A receiver-only member access written as `a.b` (no arg list) reads as a PROPERTY, and
            // this shape must be decided BEFORE the Operator/Intrinsic classification. The writer
            // keys property-vs-method purely on the member-access shape (HasArgList), so a no-arg
            // intrinsic/operator member (`v.Sqrt`, `v.Negative` from `-v`) is emitted with property
            // syntax, not a `()` call. Deciding Operator/Intrinsic first loses that distinction and
            // makes the TIR writer emit `v.Sqrt()`. Also catches computed no-arg library/interface
            // members (`v.Magnitude`) that are not Field getters.
            if (call != null && f.NumParameters == 1 && !call.HasArgList)
                return EmissionKind.Property;

            if (IsOperatorName(f.Name))
                return EmissionKind.Operator;

            if (f.FunctionType == FunctionType.Intrinsic)
                return EmissionKind.Intrinsic;

            return f.NumParameters == 0 ? EmissionKind.StaticMethod : EmissionKind.InstanceMethod;
        }

        private bool IsTypeName(string name)
            => name != null && Compilation?.GetTypeDef(name) != null;

        private static bool IsOperatorName(string name)
            => name != null
               && (Operators.NamesToBinaryOperators.ContainsKey(name)
                   || Operators.NamesToUnaryOperators.ContainsKey(name));
    }
}
