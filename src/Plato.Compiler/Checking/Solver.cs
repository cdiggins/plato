// Solves body constraints and selects overloads before typed body elaboration.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>
    /// The solve pass. Consumes a <see cref="ConstraintSystem"/> and produces a substitution
    /// (a binding for each unification variable) plus located diagnostics. It is:
    ///
    ///   * total — never throws; a clash / no-match / ambiguity / recursive type is a diagnostic;
    ///   * occurs-checked — a variable is never bound to a type that contains it (no infinite types);
    ///   * deferred-commitment — an overloaded call is resolved only once its argument types are
    ///     ground; the most-specific surviving candidate is committed, 0 is a no-match error, and an
    ///     unresolved tie with differing return types is reported rather than silently picked.
    ///
    /// Argument matching is tiered, mirroring Plato's own resolution primitives
    /// (<see cref="TypeExtensions.IsImplementing"/> and <see cref="Compilation.GetRelation"/>):
    ///
    ///   exact (unify) &lt; generic (bind a type variable) &lt; interface (arg implements an interface
    ///   parameter, with the return refined to the concrete arg — "Self") &lt; conversion (an implicit
    ///   cast relation exists). Lower cost wins, so a concrete overload beats a generic one and an
    ///   exact match beats a conversion.
    /// </summary>
    public partial class Solver
    {
        public Compilation Compilation { get; }
        public TypeBindings Substitution { get; } = new TypeBindings();
        public List<CheckDiagnostic> Diagnostics { get; } = new List<CheckDiagnostic>();

        /// <summary>The candidate the solver committed for each cleanly-resolved call. This is the
        /// bridge to elaboration: it remembers *which* overload won, its instantiated signature, and
        /// how each argument matched (so a conversion becomes an explicit IR node). Populated in
        /// <see cref="CommitCandidate"/>; ambiguous / no-match calls are absent.</summary>
        public Dictionary<FunctionCall, ResolvedCall> ResolvedCalls { get; } = new Dictionary<FunctionCall, ResolvedCall>();

        /// <summary>Names of the checked function's own signature type variables ($T, $D). These are
        /// universally quantified in the body and must not absorb a concrete type during trial
        /// matching (see the rigidity handling in <see cref="Unify"/>). Set per function by the
        /// <see cref="TypeChecker"/>; empty (nothing rigid) by default.</summary>
        public HashSet<string> RigidVars { get; set; } = new HashSet<string>();

        private bool IsRigid(TypeExpression t)
            => t?.Def != null && t.Def.Kind == TypeKind.TypeVariable && RigidVars.Contains(t.Name);

        /// <summary>The bounds each of the checked function's signature type variables INHERITS from
        /// the constructed types in its signature — `Sample(x: Tween&lt;$T&gt;, ...)` with
        /// `type Tween&lt;T&gt; where T: Interpolatable` gives `$T: Interpolatable` (plato-382).
        /// This is what LICENSES a member call on a bare `$T`: see <see cref="BoundsPermit"/>.
        /// Set per function by the <see cref="TypeChecker"/>; empty (nothing known) by default.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<TypeExpression>> VarBounds { get; set; }
            = new Dictionary<string, IReadOnlyList<TypeExpression>>();

        /// <summary>Every bound a bare parameter/variable is known to carry: those declared on the
        /// declaration that introduced it, plus those inherited through the signature under check.</summary>
        private IReadOnlyList<TypeExpression> BoundsOf(TypeExpression t)
            => TypeConstraints.KnownBounds(t, VarBounds);

        private readonly TypeVarFactory _vars;
        private const int MaxDepth = 512;

        // Argument-match cost tiers (lower is more specific).
        private const int ExactCost = 0;
        private const int GenericCost = 2;
        private const int ConceptCost = 3;
        private const int ConversionCost = 5;

        public Solver(Compilation compilation, TypeVarFactory vars = null)
        {
            Compilation = compilation;
            _vars = vars ?? new TypeVarFactory();
        }

        public void Solve(ConstraintSystem system)
        {
            Diagnostics.AddRange(system.Diagnostics);

            // Phase 1: equalities are unconditional.
            foreach (var eq in system.Equalities)
                Unify(eq.A, eq.B, Substitution, eq.Origin, record: true);

            // Phase 2: overloads and return-coercions to a joint fixpoint. A call is resolved when
            // its argument types are ground (a function-shaped argument may keep holes — the chosen
            // candidate's signature determines a lambda's parameter types); resolving one may
            // ground another (its result feeds an outer call, a coercion target grounds a tuple).
            var pending = system.Overloads.ToList();
            var coercions = system.Coercions.ToList();
            ResolveToFixpoint(pending, coercions);

            // No call can be settled from its arguments alone. A declared type is certain, so it fills what holes it can, and
            // so is a call that the declared type waits for and that means one function whatever its holes become; only then is the first call left resolved on a
            // best-effort basis and reported. Each may unblock others.
            while (pending.Count > 0)
            {
                if (!FillHolesFromDeclaredType(coercions) && !ResolveCertainCall(pending, coercions))
                {
                    ResolveOverload(pending[0], force: true);
                    pending.RemoveAt(0);
                }
                ResolveToFixpoint(pending, coercions);
            }

            foreach (var cc in coercions)
                ResolveCoercion(cc, force: true);
        }

        /// <summary>Resolves, and removes from the lists, every call and coercion that needs no guess, until a pass over
        /// both settles nothing.</summary>
        private void ResolveToFixpoint(List<OverloadConstraint> pending, List<CoercionConstraint> coercions)
        {
            bool progress;
            do
            {
                var resolvedCalls = pending.RemoveAll(oc => ResolveOverload(oc, force: false));
                var resolvedCoercions = coercions.RemoveAll(cc => ResolveCoercion(cc, force: false));
                progress = resolvedCalls + resolvedCoercions > 0;
            } while (progress);
        }

        // --- overload resolution -------------------------------------------------

        /// <summary>An instantiated candidate: fresh generic holes, interface params replaced by
        /// fresh "interface" variables (recorded in <see cref="ConceptOf"/>), and a return type
        /// refined to share an interface variable when it names the same interface as a parameter.</summary>
        private class Candidate
        {
            public FunctionDef Function;
            public TypeExpression[] Ps;

            /// <summary>For each parameter, the index of its argument; null when the call names none and they are the same.</summary>
            public IReadOnlyList<int> ArgumentOf;
            public int ArgumentAt(int parameter) => ArgumentOf == null ? parameter : ArgumentOf[parameter];
            public int ParameterOf(int argument) => Enumerable.Range(0, Ps.Length).First(p => ArgumentAt(p) == argument);
            public TypeExpression Ret;
            public Dictionary<string, TypeExpression> ConceptOf = new Dictionary<string, TypeExpression>();

            /// <summary>The callee's DECLARED bounds (plato-393), restated over this call's fresh
            /// instantiation variables: `where $T: Interpolatable` on the declaration becomes
            /// `$G12: Interpolatable` here, so it can be judged against whatever the arguments bind
            /// $G12 to. Empty for every function that declares no `where` clause.</summary>
            public List<(TypeExpression Var, TypeExpression Bound)> Bounds
                = new List<(TypeExpression, TypeExpression)>();
        }

        /// <summary>Whether a bare type parameter's DECLARED BOUNDS gate its use as an interface
        /// (plato-382). True everywhere except the deliberate relaxed retry in
        /// <see cref="ResolveOverloadCore"/>, which reproduces the pre-bounds behavior; the wrapper
        /// restores it so no other constraint sees the relaxation.</summary>
        private bool _licenseBounds = true;

        private bool ResolveOverload(OverloadConstraint oc, bool force)
        {
            try
            {
                return ResolveOverloadCore(oc, force);
            }
            finally
            {
                _licenseBounds = true;
            }
        }

        /// <summary>Trial every candidate of the right arity on a scratch substitution; the viable
        /// ones with their cost.</summary>
        private List<(Candidate cand, int cost)> TrialCandidates(OverloadConstraint oc,
            IReadOnlyList<TypeExpression> args, bool licensed = true)
        {
            _licenseBounds = licensed;
            _boundFailures.Clear();
            var viable = new List<(Candidate cand, int cost)>();
            foreach (var f in oc.Candidates)
            {
                if (f.Parameters.Count != args.Count)
                    continue;
                IReadOnlyList<int> argumentOf = null;
                if (oc.ArgNames != null)
                {
                    argumentOf = ArgumentOrder.Of(ArgumentOrder.NamesOf(f), oc.ArgNames).ArgumentOf;
                    if (argumentOf == null)
                        continue;
                }
                var cand = InstantiateCandidate(f);
                cand.ArgumentOf = argumentOf;
                var scratch = new TypeBindings(Substitution);
                var cost = 0;
                var ok = true;
                // In parameter order, so that a call means the same in whatever order its names are written.
                for (var i = 0; i < args.Count; i++)
                {
                    var m = MatchArg(args[cand.ArgumentAt(i)], cand.Ps[i], cand, scratch);
                    if (!m.ok) { ok = false; break; }
                    cost += m.cost;
                }
                if (ok && !BoundsSatisfied(cand, scratch))
                    ok = false;
                if (ok)
                    viable.Add((cand, cost));
            }
            return viable;
        }

        /// <summary>Why a candidate that MATCHED its arguments was rejected anyway: the type its
        /// arguments bound a bounded signature variable to does not satisfy the declared bound.
        /// Collected per trial so an all-candidates-failed call can say so instead of reporting the
        /// misleading "no overload matches these argument types".</summary>
        private readonly List<(TypeExpression Arg, TypeExpression Bound)> _boundFailures
            = new List<(TypeExpression, TypeExpression)>();

        /// <summary>
        /// ARGUMENT SATISFACTION FOR A DECLARED FUNCTION BOUND (plato-393). A `where` clause on a
        /// library function is a precondition on inference: whatever the arguments bind
        /// <c>$T</c> to at THIS call must satisfy the bound, or this candidate is not viable.
        /// `DeCasteljau(xs: Array&lt;$T&gt;, t: Number): $T where $T: Interpolatable` applied to an
        /// <c>Array&lt;String&gt;</c> binds <c>$T := String</c>, which implements nothing the bound
        /// asks for, and the call is rejected here rather than resolving to a promise the body
        /// cannot keep.
        ///
        /// Satisfaction is <see cref="TypeConstraints.Satisfies"/> — the same reading CHK309 uses at
        /// a construction site — so a still-unbound variable stays permissive and a bare parameter
        /// is judged by the bounds IT carries (which is what lets the recursive call inside the
        /// bounded function's own body resolve).
        /// </summary>
        private bool BoundsSatisfied(Candidate cand, TypeBindings sub)
        {
            if (cand.Bounds.Count == 0)
                return true;
            var ok = true;
            foreach (var (v, bound) in cand.Bounds)
            {
                var arg = Zonk(v, sub);
                if (TypeConstraints.Satisfies(arg, Zonk(bound, sub), BoundsOf(arg)))
                    continue;
                _boundFailures.Add((arg, bound));
                ok = false;
            }
            return ok;
        }

        /// <summary>The first argument that is a bare type parameter/variable CARRYING declared
        /// bounds — the one whose bounds could be what made every candidate unviable.</summary>
        private TypeExpression BoundedArgument(IReadOnlyList<TypeExpression> args)
            => args.FirstOrDefault(a => a?.Def != null
                && (IsVar(a) || a.Def.Kind == TypeKind.TypeParameter)
                && BoundsOf(a).Count > 0);

        private static bool IsSumFactory(Candidate c) => c.Function.FunctionType == FunctionType.SumFactory;

        private bool ResolveOverloadCore(OverloadConstraint oc, bool force)
        {
            var args = oc.ArgTypes.Select(a => Zonk(a, Substitution)).ToList();

            // Defer until the argument types are ground — EXCEPT function-shaped arguments
            // (Function{N}), whose holes are lambda parameter/result types that the chosen
            // candidate's signature is supposed to determine (checking-mode inference for HOFs).
            // A signature variable of the function under check ($T) is a constant here, not a
            // hole: an argument typed `Array<LocatedDifference<$T>>` is as ground as the body will
            // ever see it. Treating it as unsolved sent every call over it to the forced phase,
            // where the lambda body's member accesses, generated first, decided the lambda's
            // parameter type before the HOF call could (GenericSignatureVariableTests).
            if (!force && args.Any(a => HasFlexibleVar(a) && !IsFunctionShaped(a)))
                return false; // not ground yet — defer

            // Trial each candidate on a scratch substitution; keep the viable ones with their cost.
            // BOUND-LICENSED first (plato-382): a bare bounded type parameter stands in for an interface
            // only where a declared bound supplies it.
            var viable = TrialCandidates(oc, args);

            if (viable.Count == 0)
            {
                // Nothing is licensed. Retry with bound-licensing OFF, which is exactly how the
                // solver behaved before bounds were read at all. A call that only resolves this way
                // is using an operation the declaration never promised, so it is an ERROR naming the
                // bound to add — a declaration may not promise what the type system cannot check
                // (plato-382). It still RESOLVES (elaboration and emission are unchanged), because a
                // diagnostic is more useful than a cascade of "no overload matches" below it. The
                // severity was a warning only while the forward stdlib still had an undeclared bound
                // of its own; that was fixed by declaring `TPoint: Interpolatable` on BoundsLike.
                var bounded = BoundedArgument(args);
                if (bounded != null)
                {
                    var relaxed = TrialCandidates(oc, args, licensed: false);
                    if (relaxed.Count > 0)
                    {
                        Report(DiagnosticSeverity.Error, "CHK205",
                            $"Call to '{oc.Name}' on '{bounded}' is not licensed by its declared bounds "
                            + $"({string.Join(", ", BoundsOf(bounded))}): the call resolves, but no bound "
                            + $"promises '{oc.Name}' — add the interface that supplies it to the `where` clause",
                            oc.Origin);
                        viable = relaxed;
                    }
                }
            }

            if (viable.Count == 0)
            {
                // Last resort: the "callee" may name a FIELD whose value is itself a function. Its parameters have no names.
                if (oc.ArgNames == null && TryResolveFieldInvocation(oc, args))
                    return true;

                // Every candidate matched its arguments and was rejected by its own declared bound
                // (plato-393). "No overload matches (Array<String>, Number)" would be a lie — the
                // signature does match; the bound is what the argument fails. Say that instead.
                if (_boundFailures.Count > 0)
                {
                    var f = _boundFailures[0];
                    Report(DiagnosticSeverity.Error, "CHK206",
                        $"Call to '{oc.Name}' with argument types ({string.Join(", ", args)}) does not "
                        + $"satisfy the bound declared on it: '{f.Arg}' does not implement '{f.Bound}'",
                        oc.Origin);
                    return true;
                }

                // `==` / `!=` between two values of one record or array type (TKT-1168). The
                // interpreter (ShapeDerived) and the C# and C++ writers compare these structurally,
                // as they do a sum (SumEquality); the checker declared no overload for them.
                if (oc.ArgNames == null && TryResolveStructuralEquality(oc, args))
                    return true;

                if (oc.ArgNames != null)
                {
                    ReportNamedMismatch(oc, args);
                    return true;
                }

                Report(DiagnosticSeverity.Error, "CHK201",
                    $"No overload of '{oc.Name}' matches argument types ({string.Join(", ", args)})", oc.Origin);
                return true;
            }

            // A bare name means a function before it means a sum's case, which is built as `Sum.Case(...)`: a case is a
            // candidate only where no function fits, and CaseConstruction then reports it.
            if (viable.Any(v => !IsSumFactory(v.cand)))
                viable = viable.Where(v => !IsSumFactory(v.cand)).ToList();

            // "Most specific wins": keep only the lowest-cost candidates.
            var best = viable.Min(v => v.cost);
            var winners = viable.Where(v => v.cost == best).Select(v => v.cand).ToList();

            // Specificity tie-break (C#-style): among equal-cost winners, prefer the MOST-DERIVED
            // parameter types. A candidate whose every parameter is a subtype-or-equal of another's
            // — strictly so at some position — is more specific and eliminates the other. Resolves
            // `IArray2D`-vs-`IArray` style ties (`x.PointGrid.Map(f)`, where the 2D overload is the
            // intended, more specific one). No effect unless it narrows a genuine tie.
            if (winners.Count > 1)
            {
                var mostSpecific = winners
                    .Where(w => !winners.Any(o => !ReferenceEquals(o, w) && MoreSpecific(o, w, Substitution)))
                    .ToList();
                if (mostSpecific.Count >= 1 && mostSpecific.Count < winners.Count)
                    winners = mostSpecific;
            }

            if (winners.Count == 1)
            {
                CommitCandidate(winners[0], args, oc);
                return true;
            }

            // A tie at the best cost: well-defined iff all winners agree on the return type — OR
            // every winner's return is still an unbound type VARIABLE. The latter is the
            // interface-method case: each candidate returns its own fresh Self var (the winning trials'
            // scratch bindings were discarded, so the shared var is unbound here). These carry no
            // genuine disagreement — monomorphization grounds every one of them to the SAME concrete
            // argument type, and re-dispatch there selects the right concrete overload by type. So
            // committing the first is an identity hint, not a semantic choice (type-checker handoff:
            // "re-dispatch is only an identity refinement").
            var zonkedRets = winners
                .Select(w => Zonk(w.Ret, new TypeBindings(Substitution)))
                .ToList();
            var rets = zonkedRets.Select(r => r?.ToString() ?? "?").Distinct().ToList();
            var allVarReturns = zonkedRets.All(r => r != null && IsVar(r));

            // Several functions are left for the types to tell apart later, and by then the names are gone.
            var agreeOnNames = oc.ArgNames == null || winners.All(w => w.ArgumentOf.SequenceEqual(winners[0].ArgumentOf));
            if (oc.ArgNames != null && !(agreeOnNames && (rets.Count == 1 || allVarReturns))
                && (!agreeOnNames || args.Any(HasVar)))
            {
                Report(DiagnosticSeverity.Error, "CHK211",
                    $"The named arguments of '{oc.Name}' fit {winners.Count} functions equally well, such as "
                    + $"{Signature(winners[0].Function)} and {Signature(winners[1].Function)}; give the arguments by position", oc.Origin);
            }
            else if (rets.Count == 1 || allVarReturns)
            {
                CommitCandidate(winners[0], args, oc);
                Report(DiagnosticSeverity.Info, "CHK202",
                    $"Call to '{oc.Name}' has {winners.Count} equally-specific overloads with a common return type", oc.Origin);
            }
            else if (args.Any(HasVar) && !winners.All(IsSumFactory))
            {
                // A BOUNDED-POLYMORPHIC call: an argument is still an unbound (constraint-bounded)
                // type variable — e.g. `x.Max - x.Min` in `IBounds.Size`, whose receiver has the
                // interface's own parameter type (`$TValue : IVectorLike, IDifference<$TDelta>`). The
                // concrete overloads only "tie" by binding that abstract variable to each concrete
                // type, which is illegitimate: at the generic level the body genuinely cannot choose,
                // but monomorphization dispatches the call by the GROUNDED argument type, where it is
                // unambiguous. So this is not a real ambiguity — defer it (name+shape emission,
                // exactly as an unresolved generic call) rather than reporting a false CHK203. A
                // genuine ambiguity has ground arguments and so does not reach this branch.
                Report(DiagnosticSeverity.Info, "CHK204",
                    $"Bounded-polymorphic call to '{oc.Name}': {winners.Count} concrete overloads tie on an unbound type variable; deferred to monomorphization", oc.Origin);
            }
            else
            {
                Report(DiagnosticSeverity.Error, "CHK203",
                    $"Ambiguous call to '{oc.Name}': {winners.Count} equally-specific overloads with return types {string.Join(" | ", rets)}", oc.Origin);
            }
            return true;
        }

        /// <summary>
        /// Structural <c>Equals</c>/<c>NotEquals</c> on a record or an array (TKT-1168): the call
        /// types as Boolean when both arguments are the same ground record or array type. Reached only
        /// after every declared overload failed, so a declared <c>Equals</c> always wins; records nothing
        /// in <see cref="ResolvedCalls"/>, as the writers emit the comparison from the syntax. Sums
        /// have their own synthesized overload; functions and bare type parameters get nothing here.
        /// </summary>
        private bool TryResolveStructuralEquality(OverloadConstraint oc, IReadOnlyList<TypeExpression> args)
        {
            if ((oc.Name != "Equals" && oc.Name != "NotEquals") || args.Count != 2)
                return false;
            var left = args[0];
            var def = left?.Def;
            if (def == null || HasVar(left) || HasVar(args[1]))
                return false;
            var isArray = def.Name == "Array";
            var isRecord = def.Kind == TypeKind.ConcreteType && !def.IsSum && !def.Name.StartsWith("Function");
            if (!isArray && !isRecord)
                return false;
            if (!Unify(left, args[1], new TypeBindings(Substitution), null, record: false))
                return false;
            var boolean = Compilation?.GetTypeDef("Boolean")?.ToTypeExpression();
            if (boolean == null)
                return false;
            Unify(oc.Result, boolean, Substitution, oc.Origin, record: true);
            return true;
        }

        /// <summary>
        /// Fallback for a UFCS call whose "callee" names a FIELD (or any single-receiver accessor)
        /// whose stored value is itself a function. Member access is desugared receiver-first, so
        /// <c>self.Function(point)</c> normalizes to the call <c>Function(self, point)</c>. No overload
        /// of <c>Function</c> takes <c>(receiver, point)</c> — but the field accessor <c>Function(self)</c>
        /// returns a <c>Function{N}</c> value that IS applied to the trailing arguments. This types the
        /// call by INVOKING that function value: the accessor consumes the leading argument(s), its
        /// <c>Function{N}</c> result's parameters unify with the trailing argument(s), and the call's
        /// result is that function's return type.
        ///
        /// PRECEDENCE: attempted only when <em>no</em> ordinary overload matched, so a real
        /// member/library function of the same name always wins — existing resolution is never
        /// shadowed. Records nothing in <see cref="ResolvedCalls"/>: elaboration stays on the
        /// syntactic path, which already renders <c>self.Function(point)</c> as the delegate
        /// invocation the generated C# performs, so this only clears the spurious CHK201.
        /// </summary>
        private bool TryResolveFieldInvocation(OverloadConstraint oc, IReadOnlyList<TypeExpression> args)
        {
            var winners = new List<(TypeExpression ret, int cost, TypeBindings sub)>();
            foreach (var f in oc.Candidates)
            {
                var recvCount = f.Parameters.Count;
                var applied = args.Count - recvCount;
                if (applied < 1)
                    continue; // needs at least one trailing argument to invoke the field value

                var cand = InstantiateCandidate(f);
                var scratch = new TypeBindings(Substitution);
                var cost = 0;
                var ok = true;

                // Match the leading argument(s) against the accessor's own parameter(s).
                for (var i = 0; i < recvCount && ok; i++)
                {
                    var m = MatchArg(args[i], cand.Ps[i], cand, scratch);
                    if (!m.ok) ok = false;
                    else cost += m.cost;
                }
                if (!ok)
                    continue;

                // The accessor's return must be a function of exactly the trailing arity.
                var fnType = Zonk(cand.Ret, scratch);
                if (fnType?.Def?.Name != $"Function{applied}" || fnType.TypeArgs.Count != applied + 1)
                    continue;

                // The trailing argument(s) must match the stored function's parameter positions.
                for (var i = 0; i < applied && ok; i++)
                {
                    var m = MatchArg(args[recvCount + i], Zonk(fnType.TypeArgs[i], scratch), cand, scratch);
                    if (!m.ok) ok = false;
                    else cost += m.cost;
                }
                if (!ok)
                    continue;

                winners.Add((fnType.TypeArgs[applied], cost, scratch));
            }

            if (winners.Count == 0)
                return false;

            var best = winners.OrderBy(w => w.cost).First();
            foreach (var kv in best.sub)
                Substitution[kv.Key] = kv.Value;
            Unify(oc.Result, best.ret, Substitution, oc.Origin, record: true);
            return true;
        }

        private void CommitCandidate(Candidate cand, IReadOnlyList<TypeExpression> args, OverloadConstraint oc)
        {
            // Re-run the matches on the real substitution to bind generic/interface variables. Because
            // the base substitution and argument order are identical to the winning trial, this
            // reproduces that trial's per-argument outcomes exactly, so the recorded match kinds are
            // faithful. Capture them (and any cast function) for the elaborate pass.
            var kinds = new ArgMatchKind[args.Count];
            var conversions = new IFunction[args.Count];
            var paramTypes = new TypeExpression[args.Count];
            args = Enumerable.Range(0, args.Count).Select(p => args[cand.ArgumentAt(p)]).ToList(); // in parameter order
            for (var i = 0; i < args.Count; i++)
            {
                var m = MatchArg(args[i], cand.Ps[i], cand, Substitution);
                kinds[i] = m.kind;

                // The declared parameter type: an interface parameter is recorded as its interface (the
                // fresh interface var only exists to carry the Self binding), everything else as the
                // instantiated parameter.
                var p = cand.Ps[i];
                var target = p != null && IsVar(p) && cand.ConceptOf.TryGetValue(p.Name, out var iface)
                    ? iface
                    : p;
                paramTypes[i] = Zonk(target, Substitution);

                if (m.kind == ArgMatchKind.Conversion)
                    conversions[i] = FindConversion(Zonk(args[i], Substitution), paramTypes[i]);
            }

            // Refine the element types of generic interface parameters from the concrete argument
            // (List<Number> : IArray<$T> => $T = Number). Best-effort and post-commit: it only
            // sharpens the result type and never rejects the already-chosen overload.
            for (var i = 0; i < args.Count; i++)
            {
                var p = cand.Ps[i];
                if (p != null && IsVar(p) && cand.ConceptOf.TryGetValue(p.Name, out var iface))
                {
                    var direct = DirectInstance(Zonk(args[i], Substitution), iface.Def);
                    if (direct != null)
                        BindBestEffort(iface, direct, Substitution);
                }
            }

            Unify(oc.Result, cand.Ret, Substitution, oc.Origin, record: true);

            if (oc.ArgNames != null)
                ReportNamesThatCouldMove(oc, cand, args.Select((a, i) => Zonk(kinds[i] == ArgMatchKind.Conversion ? paramTypes[i] : a, Substitution)).ToList());

            // Record the committed decision (only for real calls; synthetic unit-test constraints
            // carry a null Call). Zonk after the result unify so the signature is as ground as
            // possible. Re-zonk the parameter types too, in case element inference sharpened them.
            if (oc.Call != null)
            {
                for (var i = 0; i < paramTypes.Length; i++)
                    paramTypes[i] = Zonk(paramTypes[i], Substitution);
                ResolvedCalls[oc.Call] = new ResolvedCall(
                    oc.Call, cand.Function, paramTypes, Zonk(cand.Ret, Substitution), kinds, conversions, cand.ArgumentOf);
            }
        }

        /// <summary>Whether candidate <paramref name="a"/> is STRICTLY more specific than
        /// <paramref name="b"/>: every parameter of <paramref name="a"/> is a subtype-or-equal of the
        /// parameter with the same argument in <paramref name="b"/>, and at least one is a strict subtype
        /// (implements/inherits it). Used to break equal-cost ties toward the most-derived overload,
        /// mirroring C#'s better-function-member rule.</summary>
        private bool MoreSpecific(Candidate a, Candidate b, TypeBindings sub)
        {
            if (a.Ps.Length != b.Ps.Length)
                return false;
            var strict = false;
            for (var i = 0; i < a.Ps.Length; i++)
            {
                var pa = SpecificityType(a, i, sub);
                var pb = SpecificityType(b, b.ParameterOf(a.ArgumentAt(i)), sub);
                if (pa?.Def == null || pb?.Def == null)
                    return false; // not comparable — do not claim more-specific
                if (pa.Def.Name == pb.Def.Name)
                    continue;
                if (ConceptClosure.FindInstance(pa, pb.Def.Name) != null)
                    strict = true; // pa <: pb at this position
                else
                    return false;  // pa is not a subtype of pb — a is not uniformly more specific
            }
            return strict;
        }

        /// <summary>The type used to compare a candidate's parameter for specificity: an interface
        /// parameter contributes its interface (the fresh interface var carries no usable name),
        /// everything else the instantiated parameter, zonked.</summary>
        private TypeExpression SpecificityType(Candidate cand, int i, TypeBindings sub)
        {
            var p = cand.Ps[i];
            if (p != null && IsVar(p) && cand.ConceptOf.TryGetValue(p.Name, out var iface))
                return Zonk(iface, sub);
            return Zonk(p, sub);
        }

        /// <summary>
        /// Match one argument against one (instantiated) parameter, returning success, a cost, and
        /// the match kind. Order of preference: exact unify, generic binding, interface satisfaction,
        /// implicit cast. The ok/cost values are unchanged from before the kind was added, so
        /// overload ranking is unaffected.
        /// </summary>
        private (bool ok, int cost, ArgMatchKind kind) MatchArg(TypeExpression argType, TypeExpression param, Candidate cand, TypeBindings sub)
        {
            if (param == null || argType == null)
                return (true, ExactCost, ArgMatchKind.Exact);

            // An interface parameter: the argument must implement the interface (or convert to it).
            if (IsVar(param) && cand.ConceptOf.TryGetValue(param.Name, out var iface))
            {
                // Already bound by an earlier argument (Self in Equals(a: Self, b: Self)): this
                // argument must be that type or convert to it. Implementing the interface is not
                // enough: `SampleIx(k) == k` bound Self to SampleIx and then took the bare Integer
                // too, a call no backend can perform (TKT-489).
                // Only a concrete binding constrains the next argument: Self bound to an interface
                // (an intermediate typed INumerical in `x * x * (3.0 - 2.0 * x)`) is still satisfied
                // by any implementer, as before.
                var bound = ResolveTop(param, sub);
                if (!IsVar(bound) && bound?.Def != null && bound.Def.IsConcrete() && !bound.Def.IsInterface()
                    && bound.Def.Kind != TypeKind.TypeParameter && bound.Def.Kind != TypeKind.SelfType)
                {
                    if (Unify(bound, argType, sub, null, record: false))
                        return (true, ConceptCost, ArgMatchKind.Interface);
                    if (HasConversion(argType, bound))
                        return (true, ConversionCost, ArgMatchKind.Conversion);
                    return (false, 0, ArgMatchKind.Exact);
                }
                if (SatisfiesConcept(argType, Zonk(iface, sub), sub))
                {
                    // Viability + Self here; SatisfiesConcept also binds the interface's element
                    // holes from the argument's instance (IVectorLike : IArrayLike<Number> binds
                    // $T = Number). The coarser post-commit refinement in CommitCandidate remains
                    // for the paths this walk does not reach.
                    Unify(param, argType, sub, null, record: false); // Self: bind the interface var to the concrete arg
                    return (true, ConceptCost, ArgMatchKind.Interface);
                }
                if (HasConversion(argType, iface))
                    return (true, ConversionCost, ArgMatchKind.Conversion);
                return (false, 0, ArgMatchKind.Exact);
            }

            var generic = IsVar(ResolveTop(param, sub));
            if (Unify(param, argType, sub, null, record: false))
                return (true, generic ? GenericCost : ExactCost, generic ? ArgMatchKind.Generic : ArgMatchKind.Exact);

            if (HasConversion(argType, param))
                return (true, ConversionCost, ArgMatchKind.Conversion);

            // A tuple-literal argument coerces to a same-shape struct parameter exactly as it does in
            // return position (`self.Eval((u, v))` with `Eval(_, UvCoordinate)`; `t.Scale((x, y, z))`
            // with `Scale(_, Vector3)`): the generated tuple-constructor implicit operator applies a
            // per-element conversion, so this is a real C# implicit conversion, not a checker liberty.
            // Costed as a conversion, so it only makes a previously-unmatched call viable — it can
            // never displace an overload that already matched by unify/cast.
            if (TupleConvertsToStruct(Zonk(argType, sub), Zonk(param, sub), sub, 0))
                return (true, ConversionCost, ArgMatchKind.Conversion);

            return (false, 0, ArgMatchKind.Exact);
        }

        /// <summary>
        /// Solver-side interface satisfaction: does <paramref name="argType"/> implement
        /// <paramref name="interface"/>? Unlike <see cref="TypeExtensions.IsImplementing"/> (which
        /// requires equal type-argument counts up front, so a non-generic interface like
        /// <c>IVectorLike</c> can never satisfy <c>IArrayLike&lt;$T&gt;</c>), this walks the
        /// argument's transitive Implements/Inherits closure with per-level type-argument
        /// substitution, and — on a name match — unifies the found instance's arguments with the
        /// interface's (binding element holes: <c>IVectorLike : IArrayLike&lt;Number&gt;</c> binds
        /// <c>$T = Number</c>). An UNBOUNDED type variable or type parameter satisfies anything (it
        /// may yet be bound); a BOUNDED one satisfies only what its bounds supply
        /// (<see cref="BoundsPermit"/>); <c>Self</c> satisfies anything (the reifier decides what
        /// Self is).
        /// </summary>
        private bool SatisfiesConcept(TypeExpression argType, TypeExpression iface, TypeBindings sub)
        {
            if (argType?.Def == null || iface?.Def == null)
                return true;
            if (argType.Def.Kind == TypeKind.SelfType)
                return true;
            if (IsVar(argType) || argType.Def.Kind == TypeKind.TypeParameter)
                return BoundsPermit(argType, iface, sub);

            if (argType.Def.Name == iface.Def.Name)
                return UnifyAllOrNothing(argType, iface, sub);

            foreach (var inst in ConceptClosure.InstancesOf(argType))
                if (inst?.Def != null && inst.Def.Name == iface.Def.Name
                    && UnifyAllOrNothing(inst, iface, sub))
                    return true;

            return false;
        }

        /// <summary>
        /// BOUND-LICENSED MEMBER LOOKUP (plato-382). Whether a bare type parameter / signature
        /// variable may stand in for <paramref name="interface"/>. This is the seam that turns a
        /// declared bound into something load-bearing: an operation on a bare <c>T</c> resolves
        /// through an interface parameter exactly when one of <c>T</c>'s declared bounds carries that
        /// interface — <c>Tween&lt;T&gt; where T: Interpolatable</c> is what makes <c>Lerp</c> on a
        /// <c>T</c> well-typed, and what makes <c>Magnitude</c> on the same <c>T</c> a no-match.
        ///
        /// An UNBOUNDED parameter stays permissive, unchanged from before bounds existed. Plato does
        /// not require bounds, and the whole forward vocabulary is written without them; rejecting
        /// the unbounded case would be a language change (every generic library body over a bare
        /// <c>$T</c> would stop resolving), not a constraint check. So bounds RESTRICT where they are
        /// declared and change nothing where they are not.
        /// </summary>
        private bool BoundsPermit(TypeExpression argType, TypeExpression iface, TypeBindings sub)
        {
            if (!_licenseBounds)
                return true;
            var bounds = BoundsOf(argType);
            if (bounds.Count == 0)
                return true;
            foreach (var b in bounds)
            {
                var instance = ConceptClosure.FindInstance(b, iface.Def.Name);
                if (instance != null && UnifyAllOrNothing(instance, iface, sub))
                    return true;
            }
            return false;
        }

        /// <summary>Unify on a scratch copy; adopt the bindings only on full success. Returns
        /// whether unification succeeded (contrast <see cref="BindBestEffort"/>, which is void).</summary>
        private bool UnifyAllOrNothing(TypeExpression a, TypeExpression b, TypeBindings sub)
        {
            var scratch = new TypeBindings(sub);
            if (!Unify(a, b, scratch, null, record: false))
                return false;
            foreach (var kv in scratch)
                sub[kv.Key] = kv.Value;
            return true;
        }

        /// <summary>A top-level function type (<c>Function{N}</c>) — a lambda's shape.</summary>
        private static bool IsFunctionShaped(TypeExpression t)
            => t?.Def?.Name != null && t.Def.Name.StartsWith("Function");

        // --- instantiation -------------------------------------------------------

        /// <summary>
        /// Give a candidate's generic holes fresh unification variables, replace interface
        /// parameters with fresh "interface" variables (so a concrete argument binds through them),
        /// and refine an interface return type to the interface variable of the parameter it names.
        /// An interface METHOD's <c>Self</c> becomes an interface variable constrained to the owning
        /// interface (with the interface's type parameters as fresh holes), so
        /// <c>Divide(self: Self, other: Number): Self</c> on <c>IScalarArithmetic</c> matches any
        /// implementing argument and returns its concrete type — the "Self" behavior.
        /// </summary>
        private Candidate InstantiateCandidate(FunctionDef f)
        {
            var map = new Dictionary<string, TypeExpression>();
            foreach (var t in f.Parameters.Select(p => p.Type).Append(f.ReturnType))
                CollectHoles(t, map);

            var cand = new Candidate { Function = f, Ps = new TypeExpression[f.Parameters.Count] };
            var conceptVarByInstance = new Dictionary<string, TypeExpression>();

            // Interface method: map "Self" (anywhere in the signature — Substitute keys by name) to a
            // fresh interface variable constrained to the owning interface's instance.
            if (f.OwnerType != null && f.OwnerType.IsInterface())
            {
                var ownerInstance = f.OwnerType.ToTypeExpression();
                CollectHoles(ownerInstance, map);
                ownerInstance = Substitute(ownerInstance, map);
                var selfVar = _vars.Fresh("C");
                cand.ConceptOf[selfVar.Name] = ownerInstance;
                conceptVarByInstance[ownerInstance.ToString()] = selfVar;
                map["Self"] = selfVar;
            }

            for (var i = 0; i < cand.Ps.Length; i++)
            {
                var pt = Substitute(f.Parameters[i].Type, map);
                if (pt?.Def != null && pt.Def.IsInterface())
                {
                    var v = _vars.Fresh("C");
                    cand.ConceptOf[v.Name] = pt;
                    conceptVarByInstance[pt.ToString()] = v;
                    cand.Ps[i] = v;
                }
                else
                {
                    cand.Ps[i] = pt;
                }
            }

            // Self-style refinement: return the concrete argument's type
            cand.Ret = RefineInterfaces(Substitute(f.ReturnType, map), conceptVarByInstance);

            // Carry the callee's declared bounds (plato-393) onto this instantiation's variables,
            // so the caller's argument — not the declaration's own $T — is what gets judged.
            foreach (var d in f.DeclaredBounds)
                if (d?.Bound != null && map.TryGetValue(d.VariableName, out var v))
                    cand.Bounds.Add((v, Substitute(d.Bound, map)));

            return cand;
        }

        /// <summary>The type with each interface that a parameter names, at any depth (<c>IInterpolatable</c> in
        /// <c>Array&lt;IInterpolatable&gt;</c>), replaced by that parameter's variable: every occurrence of an
        /// interface in one signature is the same concrete type (docs/SEMANTICS.md).</summary>
        private static TypeExpression RefineInterfaces(TypeExpression t, IReadOnlyDictionary<string, TypeExpression> variables)
            => t == null || variables.Count == 0 ? t
                : variables.TryGetValue(t.ToString(), out var v) ? v
                : t.TypeArgs.Count == 0 ? t
                : new TypeExpression(t.Def, t.TypeArgs.Select(a => RefineInterfaces(a, variables)).ToArray());

        private void CollectHoles(TypeExpression t, Dictionary<string, TypeExpression> map)
        {
            if (t == null) return;
            if (IsHole(t) && !map.ContainsKey(t.Name))
                map[t.Name] = _vars.Fresh("G");
            foreach (var a in t.TypeArgs)
                CollectHoles(a, map);
        }

        private static bool IsHole(TypeExpression t)
            => t.Def != null && (t.Def.Kind == TypeKind.TypeVariable || t.Def.Kind == TypeKind.TypeParameter);

        private static TypeExpression Substitute(TypeExpression t, IReadOnlyDictionary<string, TypeExpression> map)
        {
            if (t == null) return null;
            if (map.TryGetValue(t.Name, out var replace))
                return replace;
            if (t.TypeArgs.Count == 0)
                return t;
            return new TypeExpression(t.Def, t.TypeArgs.Select(a => Substitute(a, map)).ToArray());
        }

        private void Report(DiagnosticSeverity severity, string code, string message, Symbol origin)
            => Diagnostics.Add(new CheckDiagnostic(severity, code, message, origin));

        public bool Succeeded => Diagnostics.All(d => d.Severity != DiagnosticSeverity.Error);
    }
}
