// Finds clusters of types with the same fields and parallel functions: candidates for one generic or shared type.
namespace Ara3D.Geometry.Navigation;

/// <summary>Plain (non-sum) types of a consumer root that share their fields (names and types) with each
/// other or with a standard-library type. Reports one finding per cluster, not per pair.
///
/// The main ranking signal is parallel behaviour: functions that take each member as receiver (first
/// parameter or owner) and carry the same name (<c>sharedFunctionNames</c>) or the same body shape
/// (<c>sharedBodies</c>). A cluster without any is a layout coincidence or a deliberate newtype and ranks
/// far below the rest (or is dropped with <c>twin.requireParallel=1</c>). Members that implement different
/// interface lists, or that convert into each other (a function from one to the other, or a field of the
/// other's type), are deliberate newtypes and are demoted; so are members all declared in one file, while a
/// copy in another file ranks higher. Single-field newtype wrappers are left out
/// unless <c>twin.wrappers=1</c>.
/// Options: <c>twin.minFields</c> (default 2), <c>twin.minMembers</c> (2), <c>twin.wrappers</c> (0),
/// <c>twin.sameNames</c> (1: members must also share field names; 0 clusters by field types alone),
/// <c>twin.requireParallel</c> (0), <c>twin.lawsFiles</c> (0: types in *.laws.plato are skipped),
/// <c>twin.skipNames</c> (type-name substrings to skip, default Witness,Case,Generator,Fixture),
/// <c>twin.skipFiles</c> (file-name substrings to skip, default Witness,Generator,Fixture),
/// <c>twin.witnesses</c> (1 drops the Witness entry of skipNames), <c>twin.trivial</c> (comma list of field
/// types that carry little evidence, default Number,Integer,Boolean,String,Byte,Bytes).</summary>
public sealed class TwinsDetector : IDetector
{
    public string Code => "TWIN";

    public string Description => "Clusters of types with the same fields and parallel functions (candidates for one shared or generic type)";

    private sealed record Member(DefinitionFact Def, IReadOnlyList<FieldFact> Fields, string Layer, string File);

    private sealed record Parallel(int SharedNames, int SharedBodies, bool Converts);

    public IEnumerable<Finding> Run(Facts facts, DetectorOptions options)
    {
        var wrappers = options.Int("twin.wrappers", 0) != 0;
        var minFields = wrappers ? 1 : Math.Max(2, options.Int("twin.minFields", 2));
        var minMembers = Math.Max(2, options.Int("twin.minMembers", 2));
        var laws = options.Int("twin.lawsFiles", 0) != 0;
        var sameNamesOnly = options.Int("twin.sameNames", 1) != 0;
        var requireParallel = options.Int("twin.requireParallel", 0) != 0;
        var skipNames = List(options.Text("twin.skipNames", "Witness,Case,Generator,Fixture"))
            .Where(n => options.Int("twin.witnesses", 0) == 0 || n != "Witness").ToList();
        var skipFiles = List(options.Text("twin.skipFiles", "Witness,Generator,Fixture"));
        var trivial = List(options.Text("twin.trivial", "Number,Integer,Boolean,String,Byte,Bytes")).ToHashSet();

        var members = facts.DefinitionsOfKind(DefKind.Type)
            .Where(t => !t.Synthetic && !skipNames.Any(n => t.Name.Contains(n, StringComparison.Ordinal)) && (options.IsConsumer(t.Root) || options.IsStdlib(t.Root)))
            .Where(t => facts.TypeHeaderOf(t.Id) is { IsSum: false })
            .Select(t => (Def: t, Fields: facts.FieldsOf(t.Id), File: facts.FileOf(t.FileId)))
            .Where(x => x.Fields.Count >= minFields && x.File != null)
            .Where(x => laws || !x.File!.Path.EndsWith(".laws.plato", StringComparison.Ordinal))
            .Where(x => !skipFiles.Any(n => FileName(x.File!.Path).Contains(n, StringComparison.Ordinal)))
            .Select(x => new Member(x.Def, x.Fields, Layer(x.File!.Path), x.File.Path))
            .ToList();

        var clusters = members
            .GroupBy(m => Shape(m, sameNamesOnly))
            .Where(g => g.Count() >= minMembers && g.Any(m => options.IsConsumer(m.Def.Root)))
            .SelectMany(g => sameNamesOnly ? new[] { g.ToList() } : Split(g.ToList(), options, trivial, minMembers))
            .ToList();
        if (clusters.Count == 0)
            return Array.Empty<Finding>();

        var behaviour = new Behaviour(facts, clusters.SelectMany(c => c).Select(m => m.Def.Id).ToHashSet(),
            clusters.SelectMany(c => c).Where(m => options.IsConsumer(m.Def.Root)).Select(m => m.Def.Id).ToHashSet());
        return clusters
            .Select(c => (Group: c, Par: behaviour.Of(c.Select(m => m.Def.Id).ToList())))
            .Where(x => !requireParallel || x.Par.SharedNames + x.Par.SharedBodies > 0)
            .Select(x => Cluster(facts, options, x.Group, trivial, x.Par))
            .ToList();
    }

    private static string Shape(Member m, bool withNames)
        => string.Join("|", m.Fields.Select(f => (withNames ? f.Name + ":" : "") + f.Type.Text).Order(StringComparer.Ordinal));

    private static List<string> List(string text)
        => text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static string FileName(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>With <c>twin.sameNames=0</c>: a cluster whose field types are all trivial (a bag of Number
    /// and Integer) matches by coincidence, so only members that also share field names stay together.</summary>
    private static IEnumerable<List<Member>> Split(List<Member> group, DetectorOptions options, HashSet<string> trivial, int minMembers)
    {
        if (group[0].Fields.Count == 1 || group[0].Fields.Any(f => !trivial.Contains(f.Type.Text))) return new[] { group };
        return group
            .GroupBy(m => Shape(m, true))
            .Where(g => g.Count() >= minMembers && g.Any(m => options.IsConsumer(m.Def.Root)))
            .Select(g => g.ToList());
    }

    /// <summary>Receiver functions of the cluster's types: names and body shapes by type, and the conversions
    /// between types of one cluster.</summary>
    private sealed class Behaviour
    {
        private readonly Dictionary<int, List<(string Name, string? Hash)>> _receiver = new();
        private readonly Dictionary<int, HashSet<int>> _convertsTo = new();
        private readonly HashSet<int> _consumer;

        public Behaviour(Facts facts, HashSet<int> types, HashSet<int> consumerTypes)
        {
            _consumer = consumerTypes;
            var hashes = facts.Table<BodyShape>(BodyShapes.ShapeTable).ToDictionary(s => s.DefinitionId, s => s.Hash);
            foreach (var d in facts.DefinitionsOfKind(DefKind.Method))
            {
                if (d.Synthetic || d.Name.StartsWith("Law_", StringComparison.Ordinal) || facts.SignatureOf(d.Id) is not { } sig)
                    continue;
                hashes.TryGetValue(d.Id, out var hash);
                var receiver = sig.Parameters.Count > 0 && types.Contains(sig.Parameters[0].Type.Id) ? sig.Parameters[0].Type.Id
                    : types.Contains(d.Owner) ? d.Owner : -1;
                if (receiver >= 0)
                {
                    if (!_receiver.TryGetValue(receiver, out var list))
                        _receiver[receiver] = list = new();
                    list.Add((d.Name, hash));
                }
                if (types.Contains(sig.Returns.Id))
                    foreach (var p in sig.Parameters.Where(p => p.Type.Id != sig.Returns.Id && types.Contains(p.Type.Id)))
                        Link(p.Type.Id, sig.Returns.Id);
            }
            foreach (var t in types)
                foreach (var f in facts.FieldsOf(t).Where(f => f.Type.Id != t && types.Contains(f.Type.Id)))
                    Link(t, f.Type.Id);
        }

        private void Link(int from, int to)
        {
            if (!_convertsTo.TryGetValue(from, out var set))
                _convertsTo[from] = set = new();
            set.Add(to);
        }

        public Parallel Of(IReadOnlyList<int> cluster)
        {
            var names = cluster.SelectMany(t => Receiver(t).Select(f => f.Name).Distinct().Select(n => (Type: t, Key: n)));
            var bodies = cluster.SelectMany(t => Receiver(t).Where(f => f.Hash != null).Select(f => f.Hash!).Distinct().Select(h => (Type: t, Key: h)));
            var converts = cluster.Any(t => _convertsTo.TryGetValue(t, out var to) && to.Overlaps(cluster));
            return new Parallel(Shared(names), Shared(bodies), converts);
        }

        private IEnumerable<(string Name, string? Hash)> Receiver(int type)
            => _receiver.TryGetValue(type, out var list) ? list : Enumerable.Empty<(string, string?)>();

        /// <summary>Keys held by two members at least one of which is the consumer's: two stdlib types
        /// that share functions are the stdlib's own business.</summary>
        private int Shared(IEnumerable<(int Type, string Key)> keys)
            => keys.GroupBy(k => k.Key).Count(g => g.Select(k => k.Type).Distinct().Count() >= 2 && g.Any(k => _consumer.Contains(k.Type)));
    }

    private static Finding Cluster(Facts facts, DetectorOptions options, List<Member> group, HashSet<string> trivial, Parallel par)
    {
        var ordered = group.OrderByDescending(m => options.IsConsumer(m.Def.Root)).ThenBy(m => m.Def.Name, StringComparer.Ordinal).ToList();
        var fields = ordered[0].Fields;
        var nonTrivial = fields.Count(f => !trivial.Contains(f.Type.Text));
        var sameNames = group.GroupBy(m => Shape(m, true)).Max(g => g.Count());
        var interfaces = group.Select(m => string.Join("|", (facts.TypeHeaderOf(m.Def.Id)?.Implements ?? Array.Empty<TypeUse>()).Select(i => i.Text).Order(StringComparer.Ordinal))).Distinct().Count();
        var consumer = group.Count(m => options.IsConsumer(m.Def.Root));
        var stdlib = group.Count - consumer;
        var uses = group.Sum(m => facts.ReferencesTo(m.Def.Id).Count);
        var weight = nonTrivial * 2.0 + (fields.Count - nonTrivial) * 0.5;
        var parallel = par.SharedBodies * 4 + par.SharedNames * 2;
        var score = weight * (1 + Math.Log(group.Count)) * (sameNames >= 2 ? 2 : 1) * (1 + 0.1 * Math.Log(1 + uses))
            * (parallel > 0 ? 3 + parallel : 0.15);
        var sameFile = group.Select(m => m.File).Distinct().Count() == 1;
        // siblings in one file are variants declared together; a copy in another file is a reinvention
        score *= sameFile ? 0.3 : 2;
        if (interfaces > 1) score *= 0.4;
        if (par.Converts) score *= 0.3;
        if (nonTrivial == 0 && sameNames < 2) score *= 0.25;
        if (fields.Count == 1) score *= 0.05;

        var shape = string.Join(", ", fields.Select(f => f.Type.Text).Order(StringComparer.Ordinal));
        var names = string.Join(", ", ordered.Take(6).Select(m => m.Def.Name)) + (ordered.Count > 6 ? $" (+{ordered.Count - 6})" : "");
        var std = ordered.Where(m => options.IsStdlib(m.Def.Root)).Select(m => m.Def.Name).ToList();
        var message = $"{ordered.Count} types ({names}) share fields {{{shape}}}"
            + (sameNames >= 2 ? $"; {sameNames} also share field names" : "")
            + (par.SharedBodies > 0 ? $"; {par.SharedBodies} function bodies in common" : "")
            + (par.SharedNames > 0 ? $"; {par.SharedNames} function names in common" : parallel == 0 ? "; no parallel functions" : "")
            + (interfaces > 1 ? "; different interfaces" : "")
            + (sameFile ? "; all declared in one file (variants?)" : "")
            + (par.Converts ? "; one converts to the other (a deliberate newtype?)" : "")
            + (std.Count > 0 ? $"; stdlib has {string.Join(", ", std.Take(3))}" : "");
        return Finding.Create(facts, "TWIN", ordered.Select(m => m.Def.Id).ToList(), score, message,
            Finding.Counts(("types", ordered.Count), ("consumerTypes", consumer), ("stdlibTypes", stdlib),
                ("fields", fields.Count), ("nonTrivialFields", nonTrivial), ("sameNames", sameNames),
                ("sharedFunctionNames", par.SharedNames), ("sharedBodies", par.SharedBodies),
                ("converts", par.Converts ? 1 : 0), ("interfaceLists", interfaces), ("sameFile", sameFile ? 1 : 0),
                ("files", group.Select(m => m.File).Distinct().Count()), ("layers", group.Select(m => m.Layer).Distinct().Count()),
                ("references", uses)),
            ordered.Take(10).Select(m => facts.SiteOf(m.Def.Id)).OfType<FindingSite>());
    }

    private static string Layer(string path) => path.Contains('/') ? path[..path.IndexOf('/')] : "";
}
