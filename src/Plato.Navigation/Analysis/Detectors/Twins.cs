// Finds clusters of types with the same field shape: candidates for one generic or shared type.
namespace Ara3D.Geometry.Navigation;

/// <summary>Plain (non-sum) types of a consumer root that share the multiset of their field types with
/// each other or with a standard-library type. Reports one finding per cluster, not per pair. A cluster
/// whose members also share field names is stronger evidence. Single-field newtype wrappers are left out
/// unless <c>twin.wrappers=1</c>, then ranked low, one cluster per underlying type.
/// Options: <c>twin.minFields</c> (default 2), <c>twin.minMembers</c> (2), <c>twin.wrappers</c> (0),
/// <c>twin.lawsFiles</c> (0: types in *.laws.plato are skipped), <c>twin.witnesses</c> (0: types with Witness in the name are skipped), <c>twin.trivial</c> (comma list of field
/// types that carry little evidence, default Number,Integer,Boolean,String,Byte,Bytes).</summary>
public sealed class TwinsDetector : IDetector
{
    public string Code => "TWIN";

    public string Description => "Clusters of types with the same multiset of field types (candidates for one shared or generic type)";

    private sealed record Member(DefinitionFact Def, IReadOnlyList<FieldFact> Fields, string Layer, string File);

    public IEnumerable<Finding> Run(Facts facts, DetectorOptions options)
    {
        var wrappers = options.Int("twin.wrappers", 0) != 0;
        var minFields = wrappers ? 1 : Math.Max(2, options.Int("twin.minFields", 2));
        var minMembers = Math.Max(2, options.Int("twin.minMembers", 2));
        var laws = options.Int("twin.lawsFiles", 0) != 0;
        var witnesses = options.Int("twin.witnesses", 0) != 0;
        var trivial = options.Text("twin.trivial", "Number,Integer,Boolean,String,Byte,Bytes")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();

        var members = facts.DefinitionsOfKind(DefKind.Type)
            .Where(t => !t.Synthetic && (witnesses || !t.Name.Contains("Witness", StringComparison.Ordinal)) && (options.IsConsumer(t.Root) || options.IsStdlib(t.Root)))
            .Where(t => facts.TypeHeaderOf(t.Id) is { IsSum: false })
            .Select(t => (Def: t, Fields: facts.FieldsOf(t.Id), File: facts.FileOf(t.FileId)))
            .Where(x => x.Fields.Count >= minFields && x.File != null)
            .Where(x => laws || !x.File!.Path.EndsWith(".laws.plato", StringComparison.Ordinal))
            .Select(x => new Member(x.Def, x.Fields, Layer(x.File!.Path), x.File.Path))
            .ToList();

        return members
            .GroupBy(m => string.Join("|", m.Fields.Select(f => f.Type.Text).Order(StringComparer.Ordinal)))
            .Where(g => g.Count() >= minMembers && g.Any(m => options.IsConsumer(m.Def.Root)))
            .SelectMany(g => Split(g.ToList(), options, trivial, minMembers))
            .Select(g => Cluster(facts, options, g, trivial))
            .ToList();
    }

    /// <summary>A cluster whose field types are all trivial (a bag of Number and Integer) matches by
    /// coincidence, so only members that also share field names stay together.</summary>
    private static IEnumerable<List<Member>> Split(List<Member> group, DetectorOptions options, HashSet<string> trivial, int minMembers)
    {
        if (group[0].Fields.Count == 1 || group[0].Fields.Any(f => !trivial.Contains(f.Type.Text))) return new[] { group };
        return group
            .GroupBy(m => string.Join("|", m.Fields.Select(f => f.Name + ":" + f.Type.Text).Order(StringComparer.Ordinal)))
            .Where(g => g.Count() >= minMembers && g.Any(m => options.IsConsumer(m.Def.Root)))
            .Select(g => g.ToList());
    }

    private static Finding Cluster(Facts facts, DetectorOptions options, List<Member> group, HashSet<string> trivial)
    {
        var ordered = group.OrderByDescending(m => options.IsConsumer(m.Def.Root)).ThenBy(m => m.Def.Name, StringComparer.Ordinal).ToList();
        var fields = ordered[0].Fields;
        var nonTrivial = fields.Count(f => !trivial.Contains(f.Type.Text));
        var sameNames = group
            .GroupBy(m => string.Join("|", m.Fields.Select(f => f.Name + ":" + f.Type.Text).Order(StringComparer.Ordinal)))
            .Max(g => g.Count());
        var consumer = group.Count(m => options.IsConsumer(m.Def.Root));
        var stdlib = group.Count - consumer;
        var uses = group.Sum(m => facts.ReferencesTo(m.Def.Id).Count);
        var weight = nonTrivial * 2.0 + (fields.Count - nonTrivial) * 0.5;
        var score = weight * (1 + Math.Log(group.Count)) * (sameNames >= 2 ? 2 : 1) * (1 + 0.1 * Math.Log(1 + uses));
        if (nonTrivial == 0 && sameNames < 2) score *= 0.25;
        if (fields.Count == 1) score *= 0.05;

        var shape = string.Join(", ", fields.Select(f => f.Type.Text).Order(StringComparer.Ordinal));
        var names = string.Join(", ", ordered.Take(6).Select(m => m.Def.Name)) + (ordered.Count > 6 ? $" (+{ordered.Count - 6})" : "");
        var std = ordered.Where(m => options.IsStdlib(m.Def.Root)).Select(m => m.Def.Name).ToList();
        var message = $"{ordered.Count} types ({names}) share fields {{{shape}}}"
            + (sameNames >= 2 ? $"; {sameNames} also share field names" : "")
            + (std.Count > 0 ? $"; stdlib has {string.Join(", ", std.Take(3))}" : "");
        return Finding.Create(facts, "TWIN", ordered.Select(m => m.Def.Id).ToList(), score, message,
            Finding.Counts(("types", ordered.Count), ("consumerTypes", consumer), ("stdlibTypes", stdlib),
                ("fields", fields.Count), ("nonTrivialFields", nonTrivial), ("sameNames", sameNames),
                ("files", group.Select(m => m.File).Distinct().Count()), ("layers", group.Select(m => m.Layer).Distinct().Count()),
                ("references", uses)),
            ordered.Take(10).Select(m => facts.SiteOf(m.Def.Id)).OfType<FindingSite>());
    }

    private static string Layer(string path) => path.Contains('/') ? path[..path.IndexOf('/')] : "";
}
