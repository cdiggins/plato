// Translates normalized function bodies into type and overload constraints.
using System;
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>
    /// The constrain pass. Walks a *normalized* function body and produces a
    /// <see cref="ConstraintSystem"/> — a type (often a fresh variable) for every expression,
    /// plus the equality/overload constraints relating them.
    ///
    /// It is bidirectional: <see cref="Synthesize"/> infers a type upward from an expression,
    /// while <see cref="Check"/> pushes an expected type downward (into conditional branches,
    /// return positions, and — crucially — the <c>default</c> keyword, whose type is entirely
    /// determined by context). Overloaded calls become <see cref="OverloadConstraint"/>s that
    /// the solver resolves once the argument types are known.
    /// </summary>
    public class ConstraintGenerator
    {
        public Compilation Compilation { get; }
        public TypeVarFactory Vars { get; }
        public ConstraintSystem System { get; } = new ConstraintSystem();

        public ConstraintGenerator(Compilation compilation, TypeVarFactory vars = null)
        {
            Compilation = compilation;
            Vars = vars ?? new TypeVarFactory();
        }

        public ConstraintSystem Generate(FunctionDef f)
        {
            // The body's result must be the declared return type.
            CheckBody(f.Body, f.ReturnType);
            return System;
        }

        // --- named-type helpers --------------------------------------------------

        private TypeExpression Named(string name)
        {
            var td = Compilation?.GetTypeDef(name);
            return td != null ? td.ToTypeExpression() : Vars.Fresh(name);
        }

        private TypeExpression Named(string name, params TypeExpression[] args)
        {
            var td = Compilation?.GetTypeDef(name);
            return td != null ? new TypeExpression(td, args) : Vars.Fresh(name);
        }

        private TypeExpression Bool() => Named("Boolean");

        private TypeExpression LiteralType(LiteralTypesEnum e)
        {
            switch (e)
            {
                case LiteralTypesEnum.Integer: return Named("Integer");
                case LiteralTypesEnum.Number: return Named("Number");
                case LiteralTypesEnum.Boolean: return Named("Boolean");
                case LiteralTypesEnum.String: return Named("String");
                default: return Vars.Fresh("Lit");
            }
        }

        private static bool IsDefaultCall(Expression e)
            => e is FunctionCall fc && fc.Function is KeywordRefSymbol k && k.Keyword == "default";

        // --- statements ----------------------------------------------------------

        private void CheckBody(Symbol body, TypeExpression returnType)
        {
            switch (body)
            {
                case null:
                    break;
                case Expression e: // expression-bodied function
                    CheckConverts(e, returnType);
                    break;
                default:
                    CheckStatement(body, returnType);
                    break;
            }
        }

        /// <summary>Check an expression in RETURN position, or as a field of a construction. Unlike
        /// <see cref="Check"/> this emits a coercion constraint rather than a hard equality: Plato (like the
        /// generated C#) admits an implicit conversion at that boundary — a tuple result for a same-shape struct
        /// (<c>(a, b)</c> for a <c>Line2D</c>), a cast relation (<c>Vector3</c> for <c>Point3D</c>),
        /// or a value for an interface it implements.</summary>
        private void CheckConverts(Expression e, TypeExpression expected)
        {
            if (IsDefaultCall(e))
            {
                System.ExprTypes[e] = expected;
                return;
            }
            var t = Synthesize(e);
            if (t != null && expected != null)
                System.Add(new CoercionConstraint(t, expected, e));
        }

        private void CheckStatement(Symbol s, TypeExpression returnType)
        {
            switch (s)
            {
                case ReturnStatement r when r.Expression is Expression e:
                    CheckConverts(e, returnType);
                    break;
                case ReturnStatement r:
                    CheckBody(r.Expression, returnType);
                    break;
                case ExpressionStatement es:
                    Synthesize(es.Expression);
                    break;
                case BlockStatement b:
                    foreach (var x in b.Symbols) CheckStatement(x, returnType);
                    break;
                case MultiStatement m:
                    foreach (var x in m.Symbols) CheckStatement(x, returnType);
                    break;
                case IfStatement iff:
                    if (iff.Condition is Expression ce) Check(ce, Bool());
                    CheckStatement(iff.IfTrue, returnType);
                    CheckStatement(iff.IfFalse, returnType);
                    break;
                case LoopStatement l:
                    if (l.Condition is Expression lc) Check(lc, Bool());
                    CheckStatement(l.Body, returnType);
                    break;
                case VariableDef v when v.Value != null:
                    var vt = Synthesize(v.Value);
                    if (v.IsForEachItems)
                        System.Equate(vt, Named("Array", Vars.Fresh("Element")), v);
                    if (v.Type != null && !IsUnannotated(v.Type))
                        System.Equate(vt, v.Type, v);
                    else
                        // `var q = ...`: the declared type is the "Any" placeholder (or absent).
                        // Record the initializer's type so references to q synthesize it, not Any.
                        _localVarTypes[v] = vt;
                    break;
                case Expression expr:
                    Synthesize(expr);
                    break;
            }
        }

        // --- expressions ---------------------------------------------------------

        /// <summary>Push an expected type into an expression (checking mode).</summary>
        private void Check(Expression e, TypeExpression expected)
        {
            // `default` takes its type entirely from context; nothing else to infer.
            if (IsDefaultCall(e))
            {
                System.ExprTypes[e] = expected;
                return;
            }

            var t = Synthesize(e);
            System.Equate(t, expected, e);
        }

        /// <summary>Infer a type upward from an expression (synthesis mode).</summary>
        public TypeExpression Synthesize(Expression e)
        {
            if (e == null)
                return Vars.Fresh("Null");
            if (System.ExprTypes.TryGetValue(e, out var cached))
                return cached;

            TypeExpression r;
            switch (e)
            {
                case Literal lit:
                    r = LiteralType(lit.TypeEnum);
                    break;

                case ParameterRefSymbol p:
                    r = (p.Def != null && _lambdaParamTypes.TryGetValue(p.Def, out var hole) ? hole : null)
                        ?? p.Def?.Type ?? Vars.Fresh("Param");
                    break;

                case VariableRefSymbol v:
                    r = (v.Def != null && _localVarTypes.TryGetValue(v.Def, out var localType) ? localType : null)
                        ?? (v.Def?.Type != null && !IsUnannotated(v.Def.Type) ? v.Def.Type : null)
                        ?? Vars.Fresh("Var");
                    break;

                case FunctionCall fc:
                    r = SynthesizeCall(fc);
                    break;

                case ConditionalExpression c:
                {
                    if (c.Condition != null) Check(c.Condition, Bool());
                    var result = Vars.Fresh("Cond");
                    if (c.IfTrue != null) Check(c.IfTrue, result);
                    if (c.IfFalse != null) Check(c.IfFalse, result);
                    r = result;
                    break;
                }

                case MatchExpression me:
                {
                    BindMatchPayloads(me, Synthesize(me.Scrutinee));
                    var result = Vars.Fresh("Match");
                    foreach (var arm in me.Arms)
                        if (arm.Body != null)
                            Check(arm.Body, result);
                    r = result;
                    break;
                }

                case NewExpression n:
                    CheckConstruction(n);
                    r = n.Type;
                    break;

                case ArrayLiteral arr:
                {
                    var elem = Vars.Fresh("Elem");
                    foreach (var x in arr.Expressions) Check(x, elem);
                    r = Named("Array", elem);
                    break;
                }

                case Lambda lam:
                    r = LambdaType(lam);
                    break;

                case Assignment asg:
                {
                    var rv = Synthesize(asg.RValue);
                    var lv = Synthesize(asg.LValue);
                    System.Equate(lv, rv, asg);
                    r = rv;
                    break;
                }

                case Parenthesized par: // defensive; normalization removes these
                    r = Synthesize(par.Expression);
                    break;

                // A type used as a value (`Self.CreateFromComponents(...)`, `Number.MinValue`) is a
                // static-access receiver: its "type" is the referenced type itself, so an interface
                // parameter can bind through it (Self satisfies any interface — the reifier decides
                // what Self is) and the member resolves against it.
                case TypeRefSymbol tr:
                    r = tr.Def?.ToTypeExpression() ?? Vars.Fresh("Type");
                    break;

                case TypeExpression te:
                    r = te;
                    break;

                // A bare reference to a unique nullary function is a CONSTANT (the writer emits
                // `Constants.<Name>`): its type is that function's declared return type. This is
                // exactly the current writer's constants rule, mirrored.
                case FunctionGroupRefSymbol g when IsUniqueNullary(g):
                    r = g.Def.Functions[0].ReturnType ?? Vars.Fresh("Const");
                    break;

                // Any other bare group reference should have been eta-expanded; a bare keyword ref
                // is only well-typed in checking position. Fall back to a fresh variable.
                case FunctionGroupRefSymbol _:
                case KeywordRefSymbol _:
                default:
                    r = Vars.Fresh("Expr");
                    break;
            }

            System.ExprTypes[e] = r;
            return r;
        }

        // The subject has the type its match was resolved to, which may have been told only by the arms' cases.
        // A case field refers to the sum's declaration parameters. When the subject is
        // a call, its type is still a solver variable. Tie each binder to the same type
        // arguments as the subject before resolving overloads inside the arms.
        private void BindMatchPayloads(MatchExpression match, TypeExpression subject)
        {
            var sum = match.SumType;
            if (sum == null || !sum.IsSum)
                return;

            var args = sum.TypeParameters.Select(_ => Vars.Fresh("G")).ToArray();
            System.Equate(subject, new TypeExpression(sum, args), match);
            var payload = new TypeSubstitution(sum.TypeParameters
                .Select((p, i) => (p.Name, Type: args[i]))
                .ToDictionary(p => p.Name, p => p.Type));
            foreach (var arm in match.Arms)
                foreach (var binder in arm.Binders)
                    _localVarTypes[binder] = payload.Apply(binder.Type);
        }

        /// <summary>Check the arguments of `new T(...)` or `T&lt;A&gt;(...)` against what T is built from. A
        /// wrong number of them is a call no constructor accepts, reported as any other such call (CHK201).</summary>
        private void CheckConstruction(NewExpression n)
        {
            // `Box<Number, Number>(x)` for a one-parameter Box: say so (CHK102) by matching the declaration.
            if (n.Type?.Def != null && n.Type.TypeArgs.Count > 0)
                System.Equate(n.Type, new TypeExpression(n.Type.Def, n.Type.Def.TypeParameters.Select(_ => Vars.Fresh("G")).ToArray()), n);

            if (n.ArgNames != null)
            {
                CheckNamedConstruction(n);
                return;
            }

            var expected = ConstructionTypes(n.Type, n.Args.Count);
            if (expected != null && expected.Count == n.Args.Count)
            {
                for (var i = 0; i < expected.Count; i++)
                    CheckConverts(n.Args[i], expected[i]);
                return;
            }

            var argTypes = n.Args.Select(Synthesize).ToList();
            if (expected != null)
                System.Add(new OverloadConstraint(null, n.Type.Name, Vars.Fresh("New"), argTypes,
                    Array.Empty<FunctionDef>(), n));
        }

        private void CheckNamedConstruction(NewExpression n)
        {
            var types = ConstructionTypes(n.Type, n.Args.Count);
            var fields = types != null && !n.Type.Def.IsUnique ? ArgumentOrder.NamesOf(n.Type.Def) : Array.Empty<string>();
            var order = ArgumentOrder.Of(fields, n.ArgNames);
            if (!ReportNameBeforePosition(n.ArgNames, n) && !order.Fits)
                Solver.ReportMisfit(n.Type?.Name, order, fields, System.Diagnostics, n);
            for (var i = 0; order.Fits && i < types.Count; i++)
                CheckConverts(n.Args[order.ArgumentOf[i]], types[i]);
            if (!order.Fits)
                foreach (var a in n.Args)
                    Synthesize(a);
        }

        private bool ReportNameBeforePosition(IReadOnlyList<string> argNames, Symbol origin)
        {
            if (!(ArgumentOrder.NameBeforePosition(argNames) is { } name))
                return false;
            System.Diagnostics.Add(new CheckDiagnostic(DiagnosticSeverity.Error, "CHK209",
                $"An argument by position follows the named argument '{name}'; name it too, or move it first", origin));
            return true;
        }

        /// <summary>The types a construction of <paramref name="type"/> takes: its fields, with the written type
        /// arguments in place of its parameters; for the two builders, which have no fields, a capacity that may be
        /// left out (List) or a size (Buffer). Null where they are not known: `Self`, a type variable, a sum, a host type.</summary>
        private IReadOnlyList<TypeExpression> ConstructionTypes(TypeExpression type, int count)
        {
            var def = type?.Def;
            if (def == null || !def.IsConcrete() || def.IsSum)
                return null;
            if (def.IsUnique)
                return def.Name == "List" && count == 0 ? Array.Empty<TypeExpression>() : new[] { Named("Integer") };
            if (def.Fields.Count == 0)
                return null;

            var parameters = new TypeSubstitution(def.TypeParameters
                .Select((p, i) => (p.Name, Type: i < type.TypeArgs.Count ? type.TypeArgs[i] : Vars.Fresh("G")))
                .ToDictionary(p => p.Name, p => p.Type));
            return def.Fields.Select(f => parameters.Apply(f.Type)).ToList();
        }

        private TypeExpression SynthesizeCall(FunctionCall fc)
        {
            var argTypes = fc.Args.Select(Synthesize).ToList();
            if (fc.ArgNames != null)
            {
                if (ReportNameBeforePosition(fc.ArgNames, fc))
                    return Vars.Fresh("Ret");
                if (!(fc.Function is FunctionGroupRefSymbol))
                {
                    System.Diagnostics.Add(new CheckDiagnostic(DiagnosticSeverity.Error, "CHK207",
                        $"'{fc.ArgNames.First(x => x != null)}' cannot be named: a function held in a value has no parameter names", fc));
                    return Vars.Fresh("Ret");
                }
            }

            switch (fc.Function)
            {
                case FunctionGroupRefSymbol g:
                {
                    // `Axis3D.Y` — a qualified nullary sum-case reference. Tried BEFORE ordinary
                    // member resolution because a case name may collide with a real member of the
                    // same name; see SumCaseAccess for why the type-reference gating makes that safe.
                    var sumCase = SumCaseAccess.Resolve(fc, g.Name);
                    // A generic sum's case is instantiated afresh at each use (`Maybe.Nothing` is
                    // a `Maybe<$G>` the context grounds), as a payload case is through its factory
                    // (TKT-443); the declaration's own `Maybe<T>` would leave T free.
                    if (sumCase != null)
                        return new TypeExpression(sumCase,
                            sumCase.TypeParameters.Select(_ => Vars.Fresh("G")).ToArray());

                    // `BrepCurve.Line(seg)` — a qualified PAYLOAD case constructor (plato-332).
                    // Desugared receiver-first to `Line(BrepCurve, seg)`, the ordinary path would
                    // seek a receiver-taking overload and raise CHK201. Resolve the TRAILING
                    // arguments against the sum's own synthesized factory only, so the qualified
                    // form means exactly the named case even when the bare name collides.
                    var payloadSum = SumCaseAccess.ResolvePayload(fc, g.Name);
                    // With names, a case that is not given all its fields is reported as itself, unless a function takes the call.
                    if (payloadSum == null && fc.ArgNames != null && SumCaseAccess.PayloadCase(fc, g.Name) != null
                        && g.Def?.Functions.Any(f => ArgumentOrder.Of(ArgumentOrder.NamesOf(f), fc.ArgNames).Fits) != true)
                        payloadSum = SumCaseAccess.ReceiverTypeName(fc.Args[0]);
                    if (payloadSum != null)
                    {
                        var factories = (g.Def?.Functions ?? Enumerable.Empty<FunctionDef>())
                            .Where(f => f.FunctionType == FunctionType.SumFactory && f.OwnerType == payloadSum)
                            .ToList();
                        var payloadResult = Vars.Fresh("Ret");
                        System.Add(new OverloadConstraint(fc, g.Name, payloadResult, argTypes.Skip(1).ToList(), factories, fc,
                            fc.ArgNames?.Skip(1).ToList()));
                        return payloadResult;
                    }

                    var candidates = g.Def?.Functions?.ToList() ?? new List<FunctionDef>();
                    var result = Vars.Fresh("Ret");
                    System.Add(new OverloadConstraint(fc, g.Name, result, argTypes, candidates, fc, fc.ArgNames));
                    return result;
                }

                case KeywordRefSymbol _: // `default` in call position; type comes from context
                    return Vars.Fresh("Default");

                case Lambda lam:
                    return ApplyFunctionType(LambdaType(lam), argTypes, fc);

                case ParameterRefSymbol p:
                    return ApplyFunctionType(p.Def?.Type, argTypes, fc);

                case VariableRefSymbol v:
                    return ApplyFunctionType(Synthesize(v), argTypes, fc);

                default:
                    return Vars.Fresh("Call");
            }
        }

        /// <summary>Apply a value of function type to arguments, yielding the return type.</summary>
        private TypeExpression ApplyFunctionType(TypeExpression funcType, IReadOnlyList<TypeExpression> argTypes, Symbol origin)
        {
            var n = argTypes.Count;
            var ret = Vars.Fresh("Apply");
            var expected = Named($"Function{n}", argTypes.Append(ret).ToArray());
            if (funcType != null)
                System.Equate(funcType, expected, origin);
            return ret;
        }

        private TypeExpression LambdaType(Lambda lam)
        {
            var f = lam.Function;
            // Unannotated lambda parameters carry the placeholder type "Any" from binding — they
            // are inference HOLES, not a concrete type. A fresh variable per parameter lets the
            // enclosing HOF's signature (Function1<$T,$T>) determine them.
            var ps = f.Parameters.Select(p =>
            {
                var t = p.Type != null && !IsUnannotated(p.Type) ? p.Type : Vars.Fresh("LP");
                if (!ReferenceEquals(t, p.Type))
                    _lambdaParamTypes[p] = t;
                return t;
            }).ToList();
            var result = f.Body is Expression be ? Synthesize(be) : Vars.Fresh("LBody");
            if (f.Body is not (null or Expression))
                CheckStatement(f.Body, result);
            return Named($"Function{ps.Count}", ps.Append(result).ToArray());
        }

        /// <summary>The placeholder type given to unannotated parameters/locals during binding.</summary>
        private static bool IsUnannotated(TypeExpression t)
            => t?.Def?.Name == "Any";

        /// <summary>A function group with exactly one nullary overload — the writer's constants rule.</summary>
        private static bool IsUniqueNullary(FunctionGroupRefSymbol g)
            => g?.Def?.Functions != null
               && g.Def.Functions.Count == 1
               && g.Def.Functions[0].NumParameters == 0;

        // The fresh hole minted for each unannotated lambda parameter, so a reference to the
        // parameter inside the lambda body synthesizes the SAME hole (p.Def.Type would give "Any").
        private readonly Dictionary<ParameterDef, TypeExpression> _lambdaParamTypes
            = new Dictionary<ParameterDef, TypeExpression>();

        // The initializer type of each unannotated local (`var q = ...`), so references to the
        // local share the initializer's type instead of the "Any" placeholder.
        private readonly Dictionary<VariableDef, TypeExpression> _localVarTypes
            = new Dictionary<VariableDef, TypeExpression>();
    }
}
