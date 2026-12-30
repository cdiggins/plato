// Settles a call that gives the declared type, though its arguments have holes, where no value of the holes could change it.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking
{
    public partial class Solver
    {
        /// <summary>
        /// Settles the first call that the declared type waits for and whose holes cannot matter, and removes it:
        /// <c>Named(Getter(x => x.Enabled), 1)</c>, returned as a <c>Named&lt;Getter&lt;Label, Boolean&gt;&gt;</c>. The declared type
        /// then reaches the holes. A call nested in that one is settled when its own result has become known. Any other call
        /// waits, even when its result is partly known, because settling it early could decide something else.
        /// </summary>
        private bool ResolveCertainCall(List<OverloadConstraint> pending, List<CoercionConstraint> coercions)
        {
            var returned = coercions.Where(cc => !HasFlexibleVar(Zonk(cc.To, Substitution)))
                .SelectMany(cc => ReturnedHoles(Zonk(cc.From, Substitution))).ToHashSet();
            var i = pending.FindIndex(oc =>
            {
                var result = Zonk(oc.Result, Substitution);
                return result?.Def != null && (!HasFlexibleVar(result) || returned.Contains(result.Name)) && CommitIfCertain(oc);
            });
            if (i < 0)
                return false;
            pending.RemoveAt(i);
            return true;
        }

        /// <summary>The holes that are a whole returned value, or a whole element of a returned tuple.</summary>
        private static IEnumerable<string> ReturnedHoles(TypeExpression from)
            => from?.Def == null ? Enumerable.Empty<string>()
                : IsVar(from) ? new[] { from.Name }
                : IsTuple(from) ? from.TypeArgs.SelectMany(ReturnedHoles)
                : Enumerable.Empty<string>();

        /// <summary>
        /// Commits a call when one candidate fits with every argument that has holes taken to fit anything, and that candidate
        /// takes each such argument as it is, whatever it becomes (<see cref="TakesAnyType"/>). A call that gives a function is
        /// left alone: a function with holes is an argument that an outer call no longer waits for.
        /// </summary>
        private bool CommitIfCertain(OverloadConstraint oc)
        {
            var args = oc.ArgTypes.Select(a => Zonk(a, Substitution)).ToList();
            var known = args.Select(a => HasFlexibleVar(a) ? null : a).ToList(); // a null argument fits every parameter
            if (TrialCandidates(oc, known).Count != 1 || _boundFailures.Count > 0)
                return false;
            var fits = TrialCandidates(oc, args);
            if (fits.Count != 1)
                return false;
            var only = fits[0].cand;
            if (only.Ret == null || IsVar(only.Ret) || IsFunctionShaped(only.Ret)
                || !Enumerable.Range(0, args.Count).All(k => known[k] != null || TakesAnyType(only, only.ParameterOf(k))))
                return false;
            CommitCandidate(only, args, oc);
            return true;
        }

        /// <summary>Whether the parameter is a type parameter alone, without a declared bound, that no other parameter
        /// mentions, so that its argument is neither converted nor compared with anything.</summary>
        private static bool TakesAnyType(Candidate c, int parameter)
        {
            var p = c.Ps[parameter];
            return p != null && IsVar(p) && !c.ConceptOf.ContainsKey(p.Name)
                && !c.Ps.Where((_, k) => k != parameter).Concat(c.ConceptOf.Values)
                    .Concat(c.Bounds.SelectMany(b => new[] { b.Var, b.Bound }))
                    .Any(other => Mentions(other, p.Name));
        }

        private static bool Mentions(TypeExpression t, string variable)
            => t != null && (t.Name == variable || t.TypeArgs.Any(a => Mentions(a, variable)));
    }
}
