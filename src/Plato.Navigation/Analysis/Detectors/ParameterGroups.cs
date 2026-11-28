// Finds parameters that travel together (implicit records) and tuple types used as returns, parameters or fields.
using System.Text.RegularExpressions;

namespace Ara3D.Geometry.Navigation;

/// <summary>Detector <c>GRP</c>. Two finding kinds under one code:
/// <list type="bullet">
/// <item><b>Parameter group</b>: a set of <c>name: type</c> pairs that occurs together in at least
/// <c>grp.minSupport</c> method signatures (default 4) across at least <c>grp.minFiles</c> files (default 2) of a consumer root.
/// The key is name AND type (identical names with identical types is the strongest signal); the same types under other
/// names are reported as the evidence <c>typeOnly</c> (signatures holding all the group's types as a multiset), never as the group itself.
/// Only closed sets are reported: a set with a strictly larger superset of the same support is dropped, a subset
/// with strictly larger support is kept and ranked on its own. When the types and names match the fields of an existing type
/// (consumer or standard library) the message says so and evidence <c>record</c> is 2 (names and types) or 1 (types only).
/// The message starts with <c>group</c>.</item>
/// <item><b>Tuple use</b> (message starts with <c>tuple</c>): methods returning, taking or fields holding <c>TupleN&lt;..&gt;</c>,
/// grouped by the element types, with the number of sites (<c>grp.tupleMin</c>, default 1).</item>
/// </list>
/// Settings: <c>grp.minSupport</c> (4), <c>grp.minFiles</c> (2), <c>grp.minMembers</c> (2), <c>grp.minStrength</c> (2: a member
/// weighs 1, or 2 when its type is not a primitive, halved when its name is a placeholder such as <c>a</c> or <c>x</c>),
/// <c>grp.receiver</c> (<c>exclude</c> default: the first parameter of a method is its receiver and is not part of any group;
/// <c>include</c> keeps it), <c>grp.laws</c> (0: <c>Law_*</c> functions and <c>.laws.plato</c> files are skipped; 1 includes them),
/// <c>grp.dominance</c> (0.5: a group contained in, or containing, a better-ranked one whose support differs by less than this ratio is folded into it, counted in <c>folded</c>), <c>grp.maxItems</c> (14, frequent parameters considered per signature), <c>grp.tuples</c> (1; 0 turns tuple findings off).</summary>
public sealed class ParameterGroups : IDetector
{
    private static readonly HashSet<string> Primitive = new(StringComparer.Ordinal)
        { "Number", "Integer", "Boolean", "String", "Self", "Any", "Index", "Int", "Float", "Byte", "Char" };

    private static readonly HashSet<string> Placeholder = new(StringComparer.Ordinal)
        { "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l", "m", "n", "p", "q", "r", "s", "t", "u", "v", "w", "x", "y", "z",
          "x0", "x1", "x2", "y0", "y1", "y2", "a0", "a1", "b0", "b1", "p0", "p1", "p2" };

    private static readonly Regex TupleText = new(@"^Tuple\d+<", RegexOptions.Compiled);

    public string Code => "GRP";

    public string Description => "Parameters that travel together in many signatures (implicit records, existing unused records) and tuple-typed returns, parameters and fields";

    private sealed record Item(int Id, string Name, string Type, string Text, double Weight);

    private sealed class Entry(int[] ids, int count) { public int[] Ids = ids; public int Count = count; public bool Closed = true; }

    private sealed record Method(int Id, int FileId, string Layer, int[] Items);

    private sealed record Group(int[] Ids, int Support, IReadOnlyList<Method> Methods);

    public IEnumerable<Finding> Run(Facts facts, DetectorOptions options)
    {
        var minSupport = Math.Max(2, options.Int("grp.minSupport", 4));
        var minFiles = options.Int("grp.minFiles", 2);
        var minMembers = Math.Max(2, options.Int("grp.minMembers", 2));
        var minStrength = options.Number("grp.minStrength", 2);
        var withReceiver = options.Text("grp.receiver", "exclude").Equals("include", StringComparison.OrdinalIgnoreCase);
        var withLaws = options.Int("grp.laws", 0) != 0;
        var maxItems = Math.Max(2, options.Int("grp.maxItems", 14));

        var scope = Scope(facts, options, withLaws);
        var findings = ParameterFindings(facts, options, scope, minSupport, minFiles, minMembers, minStrength, withReceiver, maxItems, options.Number("grp.dominance", 0.5)).ToList();
        if (options.Int("grp.tuples", 1) != 0)
            findings.AddRange(TupleFindings(facts, options, withLaws, options.Int("grp.tupleMin", 1)));
        return findings.OrderByDescending(f => f.Score).ThenBy(f => f.Key, StringComparer.Ordinal);
    }

    private static List<(SignatureFact Sig, DefinitionFact Def)> Scope(Facts facts, DetectorOptions options, bool withLaws)
        => facts.Signatures
            .Select(s => (Sig: s, Def: facts.Definition(s.DefinitionId)))
            .Where(x => x.Def is { Kind: DefKind.Method, Synthetic: false } && options.IsConsumer(x.Def.Root))
            .Where(x => withLaws || IsRealCode(facts, x.Def!))
            .Select(x => (x.Sig, Def: x.Def!))
            .ToList();

    private static bool IsRealCode(Facts facts, DefinitionFact def)
        => !def.Name.StartsWith("Law_", StringComparison.Ordinal)
           && facts.FileOf(def.FileId) is { } f && !f.Path.EndsWith(".laws.plato", StringComparison.Ordinal);

    private static string LayerOf(Facts facts, int fileId)
    {
        var path = facts.FileOf(fileId)?.Path ?? "";
        var slash = path.IndexOf('/');
        return slash < 0 ? "" : path[..slash];
    }

    private static Item MakeItem(int id, string name, string type)
    {
        var baseWeight = Primitive.Contains(type) || type.StartsWith('$') ? 1.0 : 2.0;
        return new Item(id, name, type, $"{name}: {type}", Placeholder.Contains(name) ? baseWeight / 2 : baseWeight);
    }

    private IEnumerable<Finding> ParameterFindings(Facts facts, DetectorOptions options,
        List<(SignatureFact Sig, DefinitionFact Def)> scope, int minSupport, int minFiles, int minMembers,
        double minStrength, bool withReceiver, int maxItems, double dominance)
    {
        var items = new List<Item>();
        var itemIds = new Dictionary<string, int>(StringComparer.Ordinal);
        var methods = new List<Method>();
        foreach (var (sig, def) in scope)
        {
            var ps = sig.Parameters.Skip(withReceiver ? 0 : 1).ToList();
            if (ps.Count < 2) continue;
            var ids = new SortedSet<int>();
            foreach (var p in ps)
            {
                var text = $"{p.Name}: {p.Type.Text}";
                if (!itemIds.TryGetValue(text, out var id))
                {
                    id = items.Count;
                    itemIds[text] = id;
                    items.Add(MakeItem(id, p.Name, p.Type.Text));
                }
                ids.Add(id);
            }
            methods.Add(new Method(def.Id, def.FileId, LayerOf(facts, def.FileId), ids.ToArray()));
        }

        var itemSupport = new int[items.Count];
        foreach (var m in methods) foreach (var i in m.Items) itemSupport[i]++;
        var frequent = methods
            .Select(m => m with { Items = m.Items.Where(i => itemSupport[i] >= minSupport)
                .OrderByDescending(i => itemSupport[i]).ThenBy(i => i).Take(maxItems).Order().ToArray() })
            .Where(m => m.Items.Length >= 2).ToList();

        var pairs = new Dictionary<long, int>();
        foreach (var m in frequent)
            for (var a = 0; a < m.Items.Length; a++)
                for (var b = a + 1; b < m.Items.Length; b++)
                    pairs[Pair(m.Items[a], m.Items[b])] = pairs.GetValueOrDefault(Pair(m.Items[a], m.Items[b])) + 1;
        bool PairOk(int a, int b) => pairs.GetValueOrDefault(Pair(a, b)) >= minSupport;

        var counts = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var m in frequent) Extend(m.Items, 0, new List<int>(), counts, PairOk);

        var sets = counts.Values.Where(e => e.Count >= minSupport).ToList();
        foreach (var e in sets)
            for (var skip = 0; skip < e.Ids.Length && e.Ids.Length > 2; skip++)
                if (counts.TryGetValue(KeyOf(e.Ids.Where((_, k) => k != skip)), out var sub) && sub.Count == e.Count)
                    sub.Closed = false;

        var candidates = sets.Where(e => e.Closed && e.Ids.Length >= minMembers && e.Ids.Sum(i => items[i].Weight) >= minStrength).ToList();
        var memberSets = frequent.Select(m => (M: m, Set: m.Items.ToHashSet())).ToList();
        var records = BuildRecordIndex(facts);
        var groups = candidates
            .Select(e => new Group(e.Ids, e.Count, memberSets.Where(x => e.Ids.All(x.Set.Contains)).Select(x => x.M).ToList()))
            .Where(g => g.Methods.Select(m => m.FileId).Distinct().Count() >= minFiles)
            .ToList();

        var ranked = groups.Select(g => (Group: g, Score: Score(g, items, records.Match(g.Ids.Select(i => items[i]).ToList()))))
            .OrderByDescending(x => x.Score).ThenBy(x => KeyOf(x.Group.Ids), StringComparer.Ordinal).ToList();
        var kept = new List<(Group Group, int Folded)>();
        foreach (var (g, _) in ranked)
        {
            var at = kept.FindIndex(k => Related(k.Group, g, dominance));
            if (at >= 0) kept[at] = (kept[at].Group, kept[at].Folded + 1);
            else kept.Add((g, 0));
        }
        return kept.Take(400).Select(k => ToFinding(facts, items, k.Group, records, k.Folded));
    }

    /// <summary>One group is folded into a better-ranked one when either contains the other and the smaller support
    /// is at least <paramref name="dominance"/> of the larger: they are the same finding at two sizes.</summary>
    private static bool Related(Group kept, Group other, double dominance)
    {
        var (small, large) = kept.Ids.Length <= other.Ids.Length ? (kept, other) : (other, kept);
        if (!small.Ids.All(large.Ids.Contains)) return false;
        return Math.Min(kept.Support, other.Support) >= dominance * Math.Max(kept.Support, other.Support);
    }

    private static long Pair(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

    private static string KeyOf(IEnumerable<int> ids) => string.Join(',', ids);

    private static void Extend(int[] items, int from, List<int> current, Dictionary<string, Entry> counts, Func<int, int, bool> pairOk)
    {
        for (var k = from; k < items.Length; k++)
        {
            var item = items[k];
            if (current.Any(c => !pairOk(c, item))) continue;
            current.Add(item);
            if (current.Count >= 2)
            {
                var key = KeyOf(current);
                if (counts.TryGetValue(key, out var e)) e.Count++;
                else counts[key] = new Entry(current.ToArray(), 1);
            }
            Extend(items, k + 1, current, counts, pairOk);
            current.RemoveAt(current.Count - 1);
        }
    }

    private static double Score(Group g, List<Item> items, RecordMatch match)
    {
        var strength = g.Ids.Sum(i => items[i].Weight);
        var files = g.Methods.Select(m => m.FileId).Distinct().Count();
        var layers = g.Methods.Select(m => m.Layer).Distinct().Count();
        var score = strength * Math.Pow(g.Support, 0.8) * (1 + Math.Log(files)) * (1 + 0.3 * (layers - 1));
        return match.Strength switch { 2 => score * 3, 1 => score * 1.5, _ => score };
    }

    private Finding ToFinding(Facts facts, List<Item> items, Group g, RecordIndex records, int folded)
    {
        var members = g.Ids.Select(i => items[i]).ToList();
        var match = records.Match(members);
        var files = g.Methods.Select(m => m.FileId).Distinct().Count();
        var layers = g.Methods.Select(m => m.Layer).Distinct().Count();
        var sample = g.Methods
            .OrderBy(m => facts.FileOf(m.FileId)?.Path, StringComparer.Ordinal).ThenBy(m => m.Id)
            .GroupBy(m => m.FileId).Select(x => x.First()).Take(10).ToList();
        var typeOnly = TypeOnlySupport(facts, members);
        var text = string.Join(", ", members.Select(m => m.Text));
        var recordNote = match.Strength switch
        {
            2 => $"; record {facts.QualifiedName(match.TypeId)} already has these fields and is not used",
            1 => $"; record {facts.QualifiedName(match.TypeId)} has the same field types",
            _ => ""
        };
        var message = $"group ({text}) in {g.Support} methods, {files} files, {layers} layers{recordNote}";
        var subjects = sample.Select(m => m.Id).ToList();
        if (match.Strength > 0) subjects.Insert(0, match.TypeId);
        var finding = Finding.Create(facts, Code, subjects, Score(g, items, match), message,
            Finding.Counts(("support", g.Support), ("files", files), ("layers", layers), ("members", members.Count),
                ("record", match.Strength), ("typeOnly", typeOnly), ("folded", folded)),
            sample.Select(m => facts.SiteOf(m.Id)).OfType<FindingSite>());
        return finding with { Key = Finding.KeyOf(Code, members.Select(m => "group:" + m.Text)) };
    }

    private static int TypeOnlySupport(Facts facts, List<Item> members)
    {
        var need = members.GroupBy(m => m.Type).ToDictionary(x => x.Key, x => x.Count());
        return facts.Signatures.Count(s => facts.Definition(s.DefinitionId) is { Kind: DefKind.Method } d && d.Root != "stdlib"
            && need.All(n => s.Parameters.Skip(1).Count(p => p.Type.Text == n.Key) >= n.Value));
    }

    private sealed record RecordMatch(int Strength, int TypeId);

    private sealed class RecordIndex(List<(int TypeId, List<(string Name, string Type)> Fields)> records)
    {
        public RecordMatch Match(List<Item> members)
        {
                        RecordMatch best = new(0, -1);
            var bestSize = int.MaxValue;
            var multiset = members.Select(m => m.Type).Order(StringComparer.Ordinal).ToList();
                        var informative = members.Any(m => !Primitive.Contains(m.Type)) || members.Count >= 3;
            foreach (var (typeId, fields) in records)
            {
                var have = fields.Select(f => (f.Name.ToLowerInvariant(), f.Type)).ToHashSet();
                var sharedItems = members.Where(m => have.Contains((m.Name.ToLowerInvariant(), m.Type))).ToList();
                var shared = sharedItems.Count;
                var distinctive = sharedItems.Any(m => !Primitive.Contains(m.Type) || !Placeholder.Contains(m.Name));
                var strong = shared >= 2 && distinctive && shared == have.Count;
                var weak = !strong && informative && fields.Count == members.Count
                    && fields.Select(f => f.Type).Order(StringComparer.Ordinal).SequenceEqual(multiset);
                var strength = strong ? 2 : weak ? 1 : 0;
                if (strength > best.Strength || (strength == best.Strength && strength > 0 && fields.Count < bestSize))
                {
                    best = new RecordMatch(strength, typeId);
                    bestSize = fields.Count;
                }
            }
            return best;
        }
    }

    private static RecordIndex BuildRecordIndex(Facts facts)
    {
        var records = new List<(int, List<(string, string)>)>();
        foreach (var t in facts.DefinitionsOfKind(DefKind.Type))
        {
            if (facts.TypeHeaderOf(t.Id) is not { IsSum: false }) continue;
            var fields = facts.FieldsOf(t.Id).Select(f => (f.Name, f.Type.Text)).ToList();
            if (fields.Count >= 2) records.Add((t.Id, fields));
        }
        return new RecordIndex(records);
    }

    private IEnumerable<Finding> TupleFindings(Facts facts, DetectorOptions options, bool withLaws, int minSites)
    {
        var uses = new List<(string Text, int Id, string Role)>();
        foreach (var (sig, def) in Scope(facts, options, withLaws))
        {
            if (TupleText.IsMatch(sig.Returns.Text)) uses.Add((sig.Returns.Text, def.Id, "returned"));
            uses.AddRange(sig.Parameters.Where(p => TupleText.IsMatch(p.Type.Text)).Select(p => (p.Type.Text, def.Id, "taken")));
        }
        foreach (var f in facts.Fields.Where(f => TupleText.IsMatch(f.Type.Text)))
            if (facts.Definition(f.DefinitionId) is { } d && options.IsConsumer(d.Root) && (withLaws || IsRealCode(facts, d)))
                uses.Add((f.Type.Text, d.Id, "held"));

        return uses.GroupBy(u => u.Text).Where(g => g.Count() >= minSites).Select(g =>
        {
            var sites = g.Select(u => u.Id).Distinct().OrderBy(id => facts.QualifiedName(id), StringComparer.Ordinal).ToList();
            var fileCount = sites.Select(id => facts.Definition(id)!.FileId).Distinct().Count();
            var roles = g.GroupBy(u => u.Role).ToDictionary(x => x.Key, x => x.Count());
            var elements = g.Key[(g.Key.IndexOf('<') + 1)..^1].Split(',', StringSplitOptions.TrimEntries);
            var weight = elements.Sum(e => Primitive.Contains(e) ? 1.0 : 2.0);
            var message = $"tuple {g.Key} used by {sites.Count} declarations in {fileCount} files " +
                $"({roles.GetValueOrDefault("returned")} returned, {roles.GetValueOrDefault("taken")} taken, {roles.GetValueOrDefault("held")} fields)";
            var finding = Finding.Create(facts, Code, sites.Take(10).ToList(), weight * (1 + Math.Log(sites.Count)) * Math.Pow(sites.Count, 0.5), message,
                Finding.Counts(("sites", sites.Count), ("files", fileCount), ("members", elements.Length),
                    ("returned", roles.GetValueOrDefault("returned")), ("taken", roles.GetValueOrDefault("taken")), ("held", roles.GetValueOrDefault("held"))));
            return finding with { Key = Finding.KeyOf(Code, new[] { "tuple:" + g.Key }) };
        });
    }
}
