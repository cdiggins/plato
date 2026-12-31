// Selects checked typed bodies and specialization sources for backend emission.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>
    /// The writer-facing view of the checker pipeline: one Normalize → Constrain → Solve →
    /// Elaborate → Monomorphize run over a compilation, exposed as two lookups —
    /// the fully-ground monomorphized TIR per (source function, concrete type name) for
    /// member-instance bodies, and the GENERIC elaborated TIR per function for static bodies
    /// (constants, the IArray library functions), which are emitted unspecialized.
    /// Shared by the C#, TypeScript and Rust writers.
    /// </summary>
    public class TirEmitSource
    {
        private readonly Dictionary<(FunctionDef, string), TirFunction> _groundTirByKey
            = new Dictionary<(FunctionDef, string), TirFunction>();
        private readonly Dictionary<(FunctionDef, string), TirFunction> _openGenericTirByKey
            = new Dictionary<(FunctionDef, string), TirFunction>();
        private readonly Dictionary<FunctionDef, TirFunction> _staticTirByFn
            = new Dictionary<FunctionDef, TirFunction>();
        // Bodies that are neither ground nor open-generic emittable, kept so a degraded stub can
        // name the node that stopped it (ExplainMissing).
        private readonly Dictionary<(FunctionDef, string), TirFunction> _partialTirByKey
            = new Dictionary<(FunctionDef, string), TirFunction>();
        // The instances that run the body of another function, because it fits their types better.
        private readonly Dictionary<(FunctionDef, string), FunctionDef> _runs = new Dictionary<(FunctionDef, string), FunctionDef>();
        // The instances without a body to write, though their own could be specialized, and why.
        private readonly Dictionary<(FunctionDef, string), string> _refusals = new Dictionary<(FunctionDef, string), string>();
        private readonly Dictionary<FunctionDef, TirFunction> _elaborated;
        private readonly Compilation _compilation;
        private readonly Monomorphizer _mono;

        /// <summary>What the elaboration rewrites changed in the bodies this source has elaborated.</summary>
        public ElaborationStats ElaborationStats => _mono.ElaborationStats;

        public TirEmitSource(Compilation compilation, ElaborationOptions elaboration = null)
        {
            _compilation = compilation;
            // One checker+elaborator run feeds both maps; MonomorphizeAll is total (never throws).
            _mono = new Monomorphizer(compilation, elaboration);
            _elaborated = _mono.ElaborateAll();
            Index(_elaborated);
        }

        /// <summary>
        /// Checks, elaborates and specializes these functions again, after <see cref="Compilation.ReplaceBodies"/> gave
        /// them new bodies, and leaves every other body as it is: elaboration reads the signatures of the functions a
        /// body calls, never their bodies. Afterwards the lookups answer as a new source over the compilation would.
        /// Returns the type errors of the new bodies; a body with errors may have no TIR to emit. The time is a check
        /// of the functions given plus one pass over the program's reified signatures.
        /// </summary>
        public IReadOnlyList<CheckDiagnostic> Refresh(IReadOnlyCollection<FunctionDef> functions)
        {
            var stale = functions.ToHashSet();
            RemoveStale(_groundTirByKey, stale);
            RemoveStale(_openGenericTirByKey, stale);
            RemoveStale(_partialTirByKey, stale);

            var checker = new TypeChecker(_compilation);
            var results = stale.Where(f => f.Body != null).Select(checker.Check).ToList();
            var elaborated = _mono.Elaborate(results);
            foreach (var f in stale)
            {
                _staticTirByFn.Remove(f);
                _elaborated.Remove(f);
            }
            foreach (var kv in elaborated)
                _elaborated[kv.Key] = kv.Value;
            Index(elaborated);
            return results.SelectMany(r => r.Errors).ToList();
        }

        /// <summary>These functions, and every function with an instance that runs the body of one of them, because it fits the
        /// types of that instance better (<see cref="Monomorphizer.MonomorphizeAll"/>).</summary>
        public IReadOnlyCollection<FunctionDef> WithInstancesThatRun(IReadOnlyCollection<FunctionDef> functions)
            => _runs.Where(r => functions.Contains(r.Value)).Select(r => r.Key.Item1).Concat(functions).ToHashSet();

        /// <summary>The function whose body the instance of a function for this type runs.</summary>
        public FunctionDef BodyOwner(FunctionDef original, string concreteTypeName)
            => _runs.TryGetValue((original, concreteTypeName), out var runs) ? runs : original;

        private void RemoveStale(Dictionary<(FunctionDef, string), TirFunction> bodies, HashSet<FunctionDef> stale)
        {
            foreach (var key in bodies.Keys.Where(k => stale.Contains(BodyOwner(k.Item1, k.Item2))).ToList())
                bodies.Remove(key);
        }

        /// <summary>Files the elaborated bodies, and their specializations, under the lookups that answer for them.</summary>
        private void Index(Dictionary<FunctionDef, TirFunction> elaborated)
        {
            // Static bodies are emitted from name + shape, so residual generic types are fine;
            // an unresolved CALL is not (its emission would be a guess).
            foreach (var kv in elaborated)
                if (kv.Value?.Body != null && !kv.Value.AllNodes.Any(n => n is TirUnresolved))
                    _staticTirByFn[kv.Key] = kv.Value;

            foreach (var m in _mono.MonomorphizeAll(elaborated))
            {
                var key = (m.Original, m.ConcreteType?.Name);
                if (m.Original == null || key.Item2 == null)
                    continue;
                if (m.Runs == m.Original)
                    _runs.Remove(key);
                else
                    _runs[key] = m.Runs;
                if (m.Refusal != null)
                    _refusals[key] = m.Refusal;
                if (!m.HasBody || m.Refusal != null)
                    continue;
                _refusals.Remove(key);
                if (m.IsFullyGround)
                {
                    if (!_groundTirByKey.ContainsKey(key))
                        _groundTirByKey[key] = m.Tir;
                }
                else if (IsOpenGenericEmittable(m.Tir, m.Original) && !_openGenericTirByKey.ContainsKey(key))
                {
                    _openGenericTirByKey[key] = m.Tir;
                }
                else if (!_partialTirByKey.ContainsKey(key))
                {
                    _partialTirByKey[key] = m.Tir;
                }
            }
        }

        /// <summary>
        /// Whether a specialized-but-not-ground TIR body is TYPE-AGNOSTIC in its residual type
        /// variables, and so can be emitted ONCE as an open-generic member instead of a throwing
        /// stub (plato: the "no ground instantiation" degradation for library functions over a
        /// generic concrete type — <c>Map(xs: Array2D&lt;$T&gt;, f)</c> and friends, which the
        /// monomorphizer never stamps because the compiled tier holds no call site at a concrete T).
        ///
        /// Type-agnostic means the body only MOVES values of the residual variable — indexes,
        /// stores, passes them to a function value, constructs an <c>Array2D&lt;T&gt;</c> — and
        /// never performs an operation ON one. The test is conservative and structural:
        ///   * no unresolved elaboration node (its emission would be a guess), and
        ///   * no UNLICENSED call that DISPATCHES on a residual type variable, i.e. whose receiver
        ///     argument's type is BARE and abstract (a type variable / type parameter / Self, with
        ///     no type arguments of its own) AND whose member no declared bound supplies. An
        ///     unbounded C# type parameter cannot satisfy such a call, so it stays a throwing stub.
        /// A residual variable in any other position (element of an array, argument of a passed-in
        /// function, type argument of the receiver or of a constructed type) is exactly the type
        /// parameter the emitted signature already declares, so the body is valid C# as written.
        ///
        /// LICENSING (plato-382 phase C). When <paramref name="original"/> is supplied, a dispatch
        /// on a bare receiver is emittable if a bound the receiver is KNOWN to carry — declared on
        /// the parameter itself (<c>type Tween&lt;T&gt; where T: Interpolatable</c>) or inherited by
        /// the signature variable through a constructed type it appears in
        /// (<see cref="TypeConstraints.InheritedBounds"/>) — carries the interface that declares the
        /// callee. That is the same licence <see cref="Solver.BoundsPermit"/> used to resolve the
        /// call, and the emitted signature carries the matching C# <c>where</c> clause, so the body
        /// is valid C#. Without a licensing bound the refusal stands.
        /// </summary>
        // Public so FallbackDiagnosticsTests can mirror the emit path's coverage rule exactly.
        public static bool IsOpenGenericEmittable(TirFunction tir, FunctionDef original = null)
        {
            if (tir?.Body == null)
                return false;
            // Only bounds the emitted signature actually carries may license a call — otherwise the
            // body would name a member the generated C# type parameter cannot reach.
            var inherited = original != null
                ? TypeConstraints.InheritedBounds(original, TypeConstraints.EmittedToCSharp)
                : null;
            foreach (var n in tir.AllNodes)
            {
                if (n is TirUnresolved)
                    return false;
                if (n is TirCall c && c.EmissionKind != EmissionKind.Constructor && c.Args.Count > 0)
                {
                    var recv = AbstractReceiverType(c);
                    if (recv != null && !BoundLicenses(recv, c, inherited))
                        return false;
                }
            }
            return true;
        }

        /// <summary>The receiver type of a call that DISPATCHES on a bare abstract head (a type
        /// variable / type parameter / Self with no type arguments of its own), or null when the
        /// receiver is ground or constructed.</summary>
        private static TypeExpression AbstractReceiverType(TirCall c)
        {
            var recv = c.Args[0];
            while (recv is TirCoerce coerce)
                recv = coerce.Inner;
            var t = recv?.Type ?? (c.ParameterTypes.Count > 0 ? c.ParameterTypes[0] : null);
            return t?.Def != null && t.TypeArgs.Count == 0 && !TypeSubstitution.IsGround(t) ? t : null;
        }

        /// <summary>Whether one of the bounds <paramref name="recv"/> is known to carry supplies the
        /// member <paramref name="c"/> calls — the emit-time reading of the same licence the solver
        /// applied. Prefers the callee's declaring interface (an exact structural match through the
        /// bound's interface closure) and falls back to the member NAME, for a callee whose owner the
        /// monomorphizer has already replaced with an implementing type.</summary>
        private static bool BoundLicenses(TypeExpression recv, TirCall c,
            IReadOnlyDictionary<string, IReadOnlyList<TypeExpression>> inherited)
        {
            if (inherited == null)
                return false;
            var bounds = TypeConstraints.KnownBounds(recv, inherited);
            if (bounds.Count == 0)
                return false;

            var owner = c.Callee?.OwnerType;
            if (owner != null && owner.IsInterface()
                && bounds.Any(b => ConceptClosure.FindInstance(b, owner.Name) != null))
                return true;

            var name = c.Name ?? c.Callee?.Name;
            return name != null && bounds.Any(b => ConceptSupplies(b, name));
        }

        /// <summary>Whether a bound's interface closure declares a member of this name.</summary>
        private static bool ConceptSupplies(TypeExpression bound, string name)
            => ConceptClosure.InstancesOf(bound)
                .Append(bound)
                .Where(i => i?.Def != null)
                .SelectMany(i => i.Def.Methods)
                .Any(m => m?.Name == name);

        /// <summary>The fully-ground monomorphized TIR body for a (source function, concrete type),
        /// or null when none exists (non-ground / unresolved / not bodied).</summary>
        public TirFunction TryGetGroundTir(FunctionDef original, TypeDef concreteType)
            => TryGetGroundTir(original, concreteType?.Name);

        /// <summary>Name-keyed variant, for callers that know the receiver's concrete type only as
        /// the solved type NAME (e.g. the inliner looking up a callee's body).</summary>
        public TirFunction TryGetGroundTir(FunctionDef original, string concreteTypeName)
            => original != null && concreteTypeName != null
                && _groundTirByKey.TryGetValue((original, concreteTypeName), out var tir)
                    ? tir
                    : null;

        /// <summary>The body to write for an instance: the ground one, or else the unspecialized one, unless there is a
        /// <see cref="Refusal"/>.</summary>
        public TirFunction TryGetInstanceTir(FunctionDef original, TypeDef concreteType)
            => TryGetGroundTir(original, concreteType) ?? (Refusal(original, concreteType?.Name) == null ? TryGetStaticTir(original) : null);

        /// <summary>Why neither the specialized nor the unspecialized body of a function may be written for this type, or null:
        /// it would be the body of a function that the program does not run.</summary>
        public string Refusal(FunctionDef original, string concreteTypeName)
            => original == null ? null : _refusals.TryGetValue((original, concreteTypeName), out var why) ? why
                : _runs.ContainsKey((original, concreteTypeName)) && TryGetGroundTir(original, concreteTypeName) == null
                    ? "another overload fits these types better, and its body is not ground" : null;

        /// <summary>The OPEN-GENERIC monomorphized TIR body for a (source function, concrete type):
        /// specialized as far as the concrete receiver allows, with the type variables the emitted
        /// C# signature declares as its own type parameters left open. Null unless the body is
        /// type-agnostic in them (see <see cref="IsOpenGenericEmittable"/>). Callers use it as the
        /// fallback when <see cref="TryGetGroundTir(FunctionDef, TypeDef)"/> finds nothing.</summary>
        public TirFunction TryGetOpenGenericTir(FunctionDef original, TypeDef concreteType)
            => TryGetOpenGenericTir(original, concreteType?.Name);

        public TirFunction TryGetOpenGenericTir(FunctionDef original, string concreteTypeName)
            => original != null && concreteTypeName != null
                && _openGenericTirByKey.TryGetValue((original, concreteTypeName), out var tir)
                    ? tir
                    : null;

        /// <summary>Why a (source function, concrete type) has neither a ground nor an open-generic
        /// body: not elaborated, never monomorphized at that type, or the first node of its
        /// specialized body that is not ground. For the message of a degraded stub.</summary>
        public string ExplainMissing(FunctionDef original, string concreteTypeName)
        {
            if (original == null || concreteTypeName == null)
                return "no function or receiver type";
            if (Refusal(original, concreteTypeName) is { } why)
                return why;
            if (!_elaborated.TryGetValue(original, out var elaborated) || elaborated?.Body == null)
                return "not elaborated (the checker produced no result for it)";
            if (!_partialTirByKey.TryGetValue((original, concreteTypeName), out var tir))
                return $"no monomorphized instance at {concreteTypeName}";
            var node = tir.AllNodes.FirstOrDefault(n => !Monomorphizer.NodeIsGround(n));
            return node == null
                ? "open-generic body dispatches on an unbounded type variable"
                : $"first non-ground node: {node.GetType().Name} {Describe(node)}";
        }

        private static string Describe(TirNode n)
        {
            switch (n)
            {
                case TirUnresolved u: return $"'{u}'";
                case TirCall c: return $"{c.Name ?? c.Callee?.Name}({string.Join(", ", c.ParameterTypes)}) : {c.ReturnType}";
                default: return $"{n} : {n.Type}";
            }
        }

        /// <summary>The generic (unspecialized) TIR for a STATIC body, or null when the
        /// function's elaboration has unresolved nodes.</summary>
        public TirFunction TryGetStaticTir(FunctionDef original)
            => original != null && _staticTirByFn.TryGetValue(original, out var tir) ? tir : null;

        /// <summary>Test helper: the ground TIR for a (concrete type name, function name) pair,
        /// looked up by NAME rather than by <see cref="FunctionDef"/> identity — for in-proc TIR
        /// shape tests that pin flagship functions (M0 optimizer instrumentation). Returns the
        /// first match; null when none exists.</summary>
        public TirFunction TryGetGroundTirByNames(string typeName, string functionName)
            => _groundTirByKey
                .Where(kv => kv.Key.Item2 == typeName && kv.Key.Item1?.Name == functionName)
                .Select(kv => kv.Value)
                .FirstOrDefault();
    }
}
