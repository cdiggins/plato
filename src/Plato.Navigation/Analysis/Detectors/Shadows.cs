// Finds consumer functions and types that share a name or a shape with a standard-library definition.
using System.Text.RegularExpressions;

namespace Ara3D.Geometry.Navigation;

/// <summary>Three kinds of finding, all comparing the consumer's roots against the standard library.
///
/// Function shadows: a consumer method with the same name as a stdlib method, graded by how much of the
/// signature agrees (parameter type texts, type variables unnamed): 3 exact, 2 same up to the receiver
/// (arity at least 2), 1 same arity, 0 name only. The best-graded stdlib candidate names the finding; an
/// equal body shape (<c>bodyshapes</c>) makes it a re-implementation, the same node count and called names
/// with another hash a re-implementation up to operand order, and a different body under an exact
/// signature ranks below both: compare semantics. An overload that adds the consumer's own type to a
/// stdlib function family (a consumer-declared type, or <c>Self</c>, among the parameters or the result)
/// is how Plato extends concepts and is left out unless <c>shd.extensions=1</c>, when it ranks very low.
///
/// Type shadows: a consumer plain type whose fields (name and type, as a multiset) equal those of a stdlib
/// type of another name. Only the consumer-against-stdlib pairs; <c>TWIN</c> clusters types in general.
///
/// Near-name shadows: a consumer method with the same parameter and result types and the same body shape
/// as a stdlib method of another name, where the two names share a CamelCase word.
///
/// Score is the grade weight times a factor for body size and one for uses in the consumer.
/// Options: <c>shd.minGrade</c> (default 1; 0 also lists name-only matches). A match below the exact grade whose
/// body is not similar in size and calls (<c>Similar</c>) is only a shared name and ranks far below the rest, <c>shd.extensions</c> (0),
/// <c>shd.family</c> (4: a stdlib name with this many overloads is a family that overloads extend, so a
/// match below the exact grade is left out, or ranked very low with <c>shd.extensions=1</c>),
/// <c>shd.laws</c> (0: <c>Law_*</c> and *.laws.plato are skipped), <c>shd.types</c> (0: type shadows were all deliberate newtypes), <c>shd.minFields</c> (2),
/// <c>shd.near</c> (1), <c>shd.nearMinNodes</c> (6).</summary>
public sealed class ShadowsDetector : IDetector
{
    public string Code => "SHD";

    public string Description => "Consumer functions and types that re-implement or avoid a standard-library definition of the same name or shape";

    private static readonly Regex TypeVariable = new(@"\$\w+", RegexOptions.Compiled);
    private static readonly Regex CamelWord = new(@"[A-Z][a-z0-9]*", RegexOptions.Compiled);

    private sealed record Method(DefinitionFact Def, SignatureFact Sig, string[] Params, string Returns, string File, int Nodes, int Calls, string? Hash, string[] Underlying);

    private sealed record Settings(int MinGrade, bool Extensions, bool Laws, bool Types, int MinFields, bool Near, int NearMinNodes, int Family);

    public IEnumerable<Finding> Run(Facts facts, DetectorOptions options)
    {
        var settings = new Settings(
            Math.Clamp(options.Int("shd.minGrade", 1), 0, 3),
            options.Int("shd.extensions", 0) != 0,
            options.Int("shd.laws", 0) != 0,
            options.Int("shd.types", 0) != 0,
            Math.Max(1, options.Int("shd.minFields", 2)),
            options.Int("shd.near", 1) != 0,
            options.Int("shd.nearMinNodes", 6),
            Math.Max(2, options.Int("shd.family", 4)));

        var shapes = facts.Table<BodyShape>(BodyShapes.ShapeTable).ToDictionary(s => s.DefinitionId);
        var consumerTypes = facts.Definitions
            .Where(d => d.Kind is DefKind.Type or DefKind.Interface or DefKind.Primitive && options.IsConsumer(d.Root))
            .Select(d => d.Id).ToHashSet();

        Method? Describe(DefinitionFact d, bool library)
        {
            if (d.Synthetic || facts.SignatureOf(d.Id) is not { } sig || facts.FileOf(d.FileId) is not { } file)
                return null;
            var owner = facts.Definition(d.Owner)?.Kind;
            if (library ? owner is not (DefKind.Library or DefKind.Type) : owner == null)
                return null;
            shapes.TryGetValue(d.Id, out var shape);
            return new Method(d, sig, sig.Parameters.Select(p => Normal(p.Type.Text)).ToArray(), Normal(sig.Returns.Text),
                file.Path, shape?.Nodes ?? 0, shape?.DistinctCalls ?? 0, shape?.Hash,
                sig.Parameters.Select(p => Underlying(facts, p.Type)).ToArray());
        }

        var stdlib = facts.DefinitionsOfKind(DefKind.Method).Where(d => options.IsStdlib(d.Root))
            .Select(d => Describe(d, true)).OfType<Method>()
            .Where(m => settings.Laws || !IsLaw(m))
            .ToLookup(m => m.Def.Name, StringComparer.Ordinal);
        var consumer = facts.DefinitionsOfKind(DefKind.Method).Where(d => options.IsConsumer(d.Root))
            .Select(d => Describe(d, false)).OfType<Method>()
            .Where(m => settings.Laws || !IsLaw(m))
            .ToList();

        // shape index of the stdlib, built only when a near-name check needs it
        Lazy<ILookup<string, Method>> stdlibByShape = new(() => stdlib.SelectMany(g => g)
            .Where(m => m.Hash != null).ToLookup(m => m.Hash!, StringComparer.Ordinal));

        var findings = new List<Finding>();
        foreach (var m in consumer)
        {
            var extension = Extends(m, consumerTypes);
            if (extension && !settings.Extensions)
                continue;
            var named = stdlib[m.Def.Name].ToList();
            if (named.Count > 0)
                findings.AddRange(Function(facts, options, settings, m, named, extension));
            else if (settings.Near && !extension && m.Hash != null && m.Nodes >= settings.NearMinNodes)
                findings.AddRange(Near(facts, options, m, stdlibByShape.Value));
        }

        if (settings.Types)
            findings.AddRange(TypeShadows(facts, options, settings));
        return findings;
    }

    // ----- function shadows -----

    private static IEnumerable<Finding> Function(Facts facts, DetectorOptions options, Settings s, Method m,
        List<Method> named, bool extension)
    {
        var graded = named.Select(c => (Method: c, Grade: Grade(m, c)))
            .OrderByDescending(x => x.Grade)
            .ThenByDescending(x => SameBody(m, x.Method))
            .ThenByDescending(x => Similar(m, x.Method))
            .ThenBy(x => x.Method.File, StringComparer.Ordinal).ThenBy(x => x.Method.Def.BeginLine)
            .ToList();
        var best = graded[0];
        if (best.Grade < s.MinGrade)
            yield break;

        // a stdlib family of many overloads (Add, Lerp) is extended by overloads, not shadowed, unless the signature is exact
        var family = best.Grade < 3 && named.Count >= s.Family;
        if (family && !s.Extensions)
            yield break;
        extension |= family;

        var (uses, files) = Uses(facts, options, m.Def.Id);
        var same = SameBody(m, best.Method);
        var reordered = !same && SameShape(m, best.Method);
        var weight = best.Grade switch { 3 => 40.0, 2 => 20.0, 1 => 8.0, _ => 2.0 };
        var similar = same || reordered || Similar(m, best.Method);
        var score = weight * (same ? 2.5 : reordered ? 1.8 : similar ? 1.0 : 0.08) * SizeFactor(m.Def.BodyLines) * UseFactor(uses) * (extension ? 0.05 : 1);

        var kind = best.Grade switch
        {
            3 => same ? "has the signature and body shape of"
                : reordered ? "has the signature of, and the same body shape up to operand order as," : "has the signature of",
            2 => "has all but the receiver type of",
            1 => "has the name and arity of",
            _ => "has the name of"
        };
        var others = graded.Count(x => x.Grade == best.Grade) - 1;
        var message = $"{Show(facts, m.Def.Id)} {kind} stdlib {Show(facts, best.Method.Def.Id)}"
            + (others > 0 ? $" (+{others} more at that grade)" : "")
            + (best.Grade == 3 ? (same || reordered ? ": replace by the stdlib function"
                : similar ? ": same signature, different body: compare semantics"
                : ": same signature, different body (and of another size): compare semantics") : "")
            + (best.Grade < 3 && similar ? ": similar body or the same data under other parameter types: extend or reuse the stdlib function" : "")
            + (best.Grade < 3 && !similar ? ": same name only, the bodies differ in size and calls, probably unrelated" : "");
        var siteIds = graded.Where(x => x.Grade == best.Grade).Take(3).Select(x => x.Method.Def.Id);
        yield return Finding.Create(facts, "SHD", new[] { m.Def.Id, best.Method.Def.Id }, score, message,
            Finding.Counts(("grade", best.Grade), ("sameBody", same ? 1 : 0), ("sameShape", reordered ? 1 : 0), ("similar", similar ? 1 : 0), ("bodyLines", m.Def.BodyLines),
                ("stdlibBodyLines", best.Method.Def.BodyLines), ("uses", uses), ("files", files),
                ("candidates", graded.Count), ("extension", extension ? 1 : 0)),
            siteIds.Prepend(m.Def.Id).Select(facts.SiteOf).OfType<FindingSite>());
    }

    private static int Grade(Method m, Method c)
    {
        if (m.Params.Length != c.Params.Length)
            return 0;
        if (m.Params.SequenceEqual(c.Params))
            return 3;
        if (m.Params.Length >= 2 && m.Params.Skip(1).SequenceEqual(c.Params.Skip(1)))
            return 2;
        return 1;
    }

    private static bool SameBody(Method a, Method b) => a.Hash != null && a.Hash == b.Hash;

    /// <summary>A parameter type with single-field wrappers removed: <c>Angle { Radians: Number }</c> is a
    /// Number underneath, so <c>Wrap(Number, Number)</c> and <c>Wrap(Angle, Angle)</c> act on the same data.</summary>
    private static string Underlying(Facts facts, TypeUse type)
    {
        for (var depth = 0; depth < 4 && type.Id >= 0; depth++)
        {
            var fields = facts.FieldsOf(type.Id);
            if (fields.Count != 1 || facts.TypeHeaderOf(type.Id) is not { IsSum: false })
                break;
            type = fields[0].Type;
        }
        return Normal(type.Text);
    }

    /// <summary>The parameters agree once single-field wrappers are removed, or the bodies are of comparable
    /// size and call about the same number of distinct names (nodes within 60 percent of each other, distinct
    /// calls within one). Separates a function that improves on the stdlib's from one that only shares its name.</summary>
    private static bool Similar(Method a, Method b)
        => (a.Params.Length > 0 && !a.Params.SequenceEqual(b.Params) && a.Underlying.SequenceEqual(b.Underlying))
           || a.Hash != null && b.Hash != null && a.Nodes >= 4 && b.Nodes >= 4
           && Math.Min(a.Nodes, b.Nodes) >= 0.6 * Math.Max(a.Nodes, b.Nodes) && Math.Abs(a.Calls - b.Calls) <= 1;

    /// <summary>Different hash but the same node count and the same set of called names and operators:
    /// the bodies differ at most in operand order (a commutative product written the other way).</summary>
    private static bool SameShape(Method a, Method b)
        => a.Hash != null && b.Hash != null && a.Nodes >= 5 && a.Nodes == b.Nodes && a.Calls == b.Calls && a.Hash != b.Hash;

    /// <summary>A consumer-declared type or <c>Self</c> among the parameters or the result: an overload that
    /// extends a family to the consumer's own type.</summary>
    private static bool Extends(Method m, HashSet<int> consumerTypes)
        => m.Sig.Parameters.Select(p => p.Type).Append(m.Sig.Returns)
            .Any(t => consumerTypes.Contains(t.Id) || t.ArgIds.Any(consumerTypes.Contains) || t.Text == "Self");

    // ----- near-name shadows -----

    private static IEnumerable<Finding> Near(Facts facts, DetectorOptions options, Method m, ILookup<string, Method> byShape)
    {
        var match = byShape[m.Hash!]
            .Where(c => c.Def.Name != m.Def.Name && c.Returns == m.Returns && c.Params.SequenceEqual(m.Params))
            .Where(c => Words(c.Def.Name).Intersect(Words(m.Def.Name)).Any())
            .OrderBy(c => c.File, StringComparer.Ordinal).ThenBy(c => c.Def.BeginLine).FirstOrDefault();
        if (match == null)
            yield break;

        var (uses, files) = Uses(facts, options, m.Def.Id);
        var shared = string.Join("/", Words(match.Def.Name).Intersect(Words(m.Def.Name)));
        var message = $"{Show(facts, m.Def.Id)} has the signature and body shape of stdlib {Show(facts, match.Def.Id)} under another name (shared word {shared}): use the stdlib function";
        yield return Finding.Create(facts, "SHD", new[] { m.Def.Id, match.Def.Id },
            6.0 * SizeFactor(m.Def.BodyLines) * UseFactor(uses), message,
            Finding.Counts(("grade", 4), ("nodes", m.Nodes), ("bodyLines", m.Def.BodyLines), ("uses", uses), ("files", files)));
    }

    private static IEnumerable<string> Words(string name)
        => CamelWord.Matches(name).Select(w => w.Value).Where(w => w.Length >= 3).Distinct();

    // ----- type shadows -----

    private static readonly HashSet<string> Trivial = new(StringComparer.Ordinal) { "Number", "Integer", "Boolean", "String", "Byte", "Bytes" };

    private static IEnumerable<Finding> TypeShadows(Facts facts, DetectorOptions options, Settings s)
    {
        string Shape(int id) => string.Join("|", facts.FieldsOf(id).Select(f => f.Name + ":" + Normal(f.Type.Text)).Order(StringComparer.Ordinal));

        bool Plain(DefinitionFact d) => !d.Synthetic && facts.TypeHeaderOf(d.Id) is { IsSum: false }
                                        && facts.FieldsOf(d.Id).Count >= s.MinFields;

        var stdlib = facts.DefinitionsOfKind(DefKind.Type).Where(d => options.IsStdlib(d.Root) && Plain(d))
            .ToLookup(d => Shape(d.Id), StringComparer.Ordinal);

        foreach (var t in facts.DefinitionsOfKind(DefKind.Type).Where(d => options.IsConsumer(d.Root) && Plain(d)))
        {
            if (!s.Laws && facts.FileOf(t.FileId)?.Path.EndsWith(".laws.plato", StringComparison.Ordinal) == true)
                continue;
            var twins = stdlib[Shape(t.Id)].OrderBy(d => d.Name, StringComparer.Ordinal).ToList();
            if (twins.Count == 0)
                continue;

            var fields = facts.FieldsOf(t.Id);
            var nonTrivial = fields.Count(f => !Trivial.Contains(Normal(f.Type.Text)));
            var uses = facts.ReferencesTo(t.Id).Count(r => options.IsConsumer(facts.RootOf(r.FileId)));
            var weight = (6.0 + 8.0 * nonTrivial + 2.0 * fields.Count) / Math.Sqrt(twins.Count);
            var shape = string.Join(", ", fields.Select(f => $"{f.Name}: {Normal(f.Type.Text)}"));
            var message = $"type {t.Name} has the fields of stdlib {string.Join(", ", twins.Take(3).Select(d => d.Name))}"
                + (twins.Count > 3 ? $" (+{twins.Count - 3})" : "") + $" ({shape}): use it or say why not";
            yield return Finding.Create(facts, "SHD", twins.Take(3).Select(d => d.Id).Prepend(t.Id).ToList(),
                weight * UseFactor(uses), message,
                Finding.Counts(("grade", 5), ("fields", fields.Count), ("nonTrivialFields", nonTrivial),
                    ("stdlibTypes", twins.Count), ("uses", uses)),
                twins.Take(3).Select(d => d.Id).Prepend(t.Id).Select(facts.SiteOf).OfType<FindingSite>());
        }
    }

    // ----- shared -----

    private static (int Uses, int Files) Uses(Facts facts, DetectorOptions options, int id)
    {
        var refs = facts.ReferencesTo(id).Where(r => options.IsConsumer(facts.RootOf(r.FileId))).ToList();
        return (refs.Count, refs.Select(r => r.FileId).Distinct().Count());
    }

    private static double SizeFactor(int bodyLines) => 1 + Math.Log(1 + Math.Max(1, bodyLines));

    private static double UseFactor(int uses) => 1 + 0.5 * Math.Log(1 + uses);

    private static bool IsLaw(Method m)
        => m.Def.Name.StartsWith("Law_", StringComparison.Ordinal) || m.File.EndsWith(".laws.plato", StringComparison.Ordinal);

    private static string Normal(string text) => TypeVariable.Replace(text, "$");

    private static string Show(Facts facts, int id)
    {
        var d = facts.Definition(id)!;
        var owner = facts.Definition(d.Owner);
        var sig = facts.SignatureOf(id);
        return (owner == null ? "" : owner.Name + ".") + d.Name
               + (sig == null ? "" : "(" + string.Join(", ", sig.Parameters.Select(p => p.Type.Text)) + ")");
    }
}
