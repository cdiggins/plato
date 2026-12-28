// Validates sum declarations and match expressions against their case definitions.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.Compiler.Checking
{
    /// <summary>
    /// Well-formedness checker for sum types and <c>match</c> expressions (wave-2, plato-232).
    /// Runs at the SYMBOL level — before the elaborator lowers a match into a tag-conditional
    /// chain — so every diagnostic carries a source location (via <see cref="Compilation.GetAstNode"/>
    /// on the offending symbol) and names the sum type plus the offending/missing cases, per the
    /// design doc catalog (docs/design/plato-sum-types-design-2026-07-27.md §6).
    ///
    /// Diagnostics (CHK3xx):
    ///   CHK300 non-exhaustive match (missing case[s])
    ///   CHK301 unknown case in a match arm
    ///   CHK302 duplicate match arm for one case
    ///   CHK303 binder count != case field count
    ///   CHK304 match subject is not a sum type
    ///   CHK305 sum declaration repeats a case name
    ///   CHK306 generic sum type (only when generics are restricted, which is off by default)
    /// </summary>
    public class SumTypeChecker
    {
        public Compilation Compilation { get; }

        /// <summary>When true, a generic sum type is rejected with CHK306. Off by default since
        /// TKT-443: a generic sum is monomorphized per instantiation like a generic product, and
        /// its library consumers spell the free type variable <c>$T</c> as every generic signature
        /// does (a bare <c>T</c> is a resolution error that names the <c>$T</c> spelling). Kept for
        /// a host that wants the v1 monomorphic-only stance.</summary>
        public bool GenericsRestricted { get; }

        public SumTypeChecker(Compilation compilation, bool genericsRestricted = false)
        {
            Compilation = compilation;
            GenericsRestricted = genericsRestricted;
        }

        /// <summary>The errors of every sum declaration, then those of every function's matches.</summary>
        public IReadOnlyList<CheckDiagnostic> Check()
            => SumDeclarations.SelectMany(CheckDeclaration)
                .Concat((Compilation.FunctionDefinitions ?? Enumerable.Empty<FunctionDef>()).SelectMany(CheckMatches))
                .ToList();

        /// <summary>The sum types the program declares, in declaration order.</summary>
        public IEnumerable<TypeDef> SumDeclarations
            => Compilation.AllTypeAndLibraryDefinitions.Where(td => td != null && td.IsSum);

        /// <summary>The errors of the matches in one function's body. They depend on that body and on the
        /// declarations of the program, never on another body, and the call keeps no state, so functions may be
        /// checked one at a time and on several threads.</summary>
        public IEnumerable<CheckDiagnostic> CheckMatches(FunctionDef f)
            => f.Body == null
                ? Enumerable.Empty<CheckDiagnostic>()
                : f.Body.GetSymbolTree().OfType<MatchExpression>().SelectMany(CheckMatch);

        // --- declaration checks --------------------------------------------------

        /// <summary>The errors of one sum type's own declaration.</summary>
        public IEnumerable<CheckDiagnostic> CheckDeclaration(TypeDef sum)
        {
            // CHK305: a case name declared more than once.
            var seen = new HashSet<string>();
            foreach (var c in sum.Cases)
                if (!seen.Add(c.Name))
                    yield return Error("CHK305",
                        $"sum type '{sum.Name}' declares case '{c.Name}' more than once", sum);

            // CHK306: a generic sum, only when the generics stance is restricted.
            if (GenericsRestricted && sum.TypeParameters.Count > 0)
            {
                var ps = string.Join(", ", sum.TypeParameters.Select(p => p.Name));
                yield return Error("CHK306",
                    $"generic sum type '{sum.Name}<{ps}>' is not supported in v1; declare a monomorphic "
                    + "sum or await the generics follow-up", sum);
            }
        }

        // --- match checks --------------------------------------------------------

        private static IEnumerable<CheckDiagnostic> CheckMatch(MatchExpression m)
        {
            var sum = m.SumType;

            // CHK304: the subject is not a sum type. Product types, primitives, interfaces, arrays.
            if (sum == null || !sum.IsSum)
            {
                yield return Error("CHK304",
                    $"cannot match on value of type '{sum?.Name ?? "?"}': match requires a sum type", m);
                yield break;
            }

            // CHK305 already reports duplicates. ResolveMatch binds against the first declaration.
            var caseByName = new Dictionary<string, SumCaseDef>();
            foreach (var c in sum.Cases)
                caseByName.TryAdd(c.Name, c);

            var armCounts = new Dictionary<string, int>();

            foreach (var arm in m.Arms)
            {
                if (!caseByName.TryGetValue(arm.CaseName, out var caseDef))
                {
                    // CHK301: an arm names a case the sum type lacks.
                    var cases = string.Join(", ", caseByName.Keys);
                    yield return Error("CHK301",
                        $"unknown case '{arm.CaseName}' in match on sum type '{sum.Name}' (cases: {cases})", m);
                    continue;
                }

                armCounts[arm.CaseName] = armCounts.TryGetValue(arm.CaseName, out var n) ? n + 1 : 1;

                // CHK303: the pattern's binder count must equal the case's field count.
                if (arm.Binders.Count != caseDef.Fields.Count)
                {
                    var fields = string.Join(", ", caseDef.Fields.Select(f => f.Name));
                    yield return Error("CHK303",
                        $"case '{caseDef.Name}' of sum type '{sum.Name}' binds {caseDef.Fields.Count} "
                        + $"field(s) ({fields}) but the pattern supplies {arm.Binders.Count}", m);
                }
            }

            // CHK302: a case matched more than once.
            foreach (var kv in armCounts)
                if (kv.Value > 1)
                    yield return Error("CHK302",
                        $"duplicate match arm for case '{kv.Key}' of sum type '{sum.Name}'", m);

            // CHK300: every case must appear; report the missing ones (declaration order).
            var missing = caseByName.Keys.Where(name => !armCounts.ContainsKey(name)).ToList();
            if (missing.Count > 0)
            {
                var names = string.Join(", ", missing.Select(n => $"'{n}'"));
                yield return Error("CHK300",
                    $"non-exhaustive match on sum type '{sum.Name}': missing case(s) {names} — "
                    + "add an arm for each (v1 has no default arm)", m);
            }
        }

        private static CheckDiagnostic Error(string code, string message, Symbol origin)
            => new CheckDiagnostic(DiagnosticSeverity.Error, code, message, origin);
    }
}
