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
/// <c>grp.dominance</c> (0.25: family folding. A group whose members are nested in, or at least half shared with, a better-ranked group, and whose methods overlap that group's by at least this share of the larger method set, is a slice of the same context: it is folded into the leader, counted in <c>folded</c>, and the finding names the leader's members plus the optional members with their method counts),
/// <c>grp.ambientShare</c> (0.05) and <c>grp.ambientLayerShare</c> (0.2, in layers of at least <c>grp.ambientMinLayer</c> = 100 methods): a non-primitive type that is a parameter of that share of all methods, or of a layer, is ambient configuration or a shared context; a pair with one ambient member, or with two and nothing folded into it, is dropped unless it matches an existing record; a type that is a field-rich record (<c>grp.ambientFields</c> 4 fields) passed by <c>grp.ambientUse</c> (20) methods is ambient too, and the finding reports <c>ambient</c> members (a message starting <c>context</c> has only ambient members),
/// <c>grp.weakRecords</c> (0: a record whose field types match is mentioned only when each parameter name is a prefix of, or equal to, a field name; 1 mentions any type match), <c>grp.maxItems</c> (14, frequent parameters considered per signature), <c>grp.tuples</c> (1; 0 turns tuple findings off),
/// <c>grp.singles</c> (0; 1 turns the second kind on) with <c>grp.singleMin</c> (20),
/// <c>grp.functionShare</c> (0.5: a group at least this share of whose members are function-typed is a set of callbacks, not a record; 0 keeps them),
/// <c>grp.sliceShared</c> (2), <c>grp.sliceLack</c> (1) and <c>grp.sliceJaccard</c> (0.5): after family folding, a reported family B is a slice of another family A, and is folded into it whatever methods they occur in, when A's core is larger than B's (or equal and A ranks better), B's core shares at least <c>sliceShared</c> members with A's members (core plus optional) and lacks at most <c>sliceLack</c> of them (or the member sets overlap by <c>sliceJaccard</c> and B's core lacks at most twice that); a family that has a record of its own with all its fields, and (with <c>grp.sliceDistinctive</c> = 1, the default) a family whose core holds a member of a non-ambient, non-primitive type (it names a context of its own, as <c>l: UvLoop</c> does), is never folded; the target is the one B lacks fewest members of, then the best ranked, and A's methods, optional members and <c>folded</c> count absorb B's.
/// <b>Single loose parameters</b> (message starts with <c>single</c>, evidence <c>single</c> 1): primitive parameters whose name is a prefix of the name of a consumer record that is itself a parameter type of at least <c>grp.singleMin</c> methods
/// (<c>tol</c> and <c>tolerance</c> against <c>Tolerances</c>) and has a field whose name or type contains that name, reported once per record with both counts.</summary>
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

    private sealed record Family(Group Leader, Group Union, int Folded, List<(int Id, int Count)> Optional);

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
        var findings = ParameterFindings(facts, options, scope, minSupport, minFiles, minMembers, minStrength, withReceiver, maxItems, options.Number("grp.dominance", 0.25)).ToList();
        if (options.Int("grp.singles", 0) != 0)
            findings.AddRange(SingleFindings(facts, options, scope, Math.Max(2, options.Int("grp.singleMin", 20))));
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

        var ambient = AmbientTypes(facts, scope, options);
        var weakRecords = options.Int("grp.weakRecords", 0) != 0;
        var scored = groups
            .Select(g => (Group: g, Match: records.Match(g.Ids.Select(i => items[i]).ToList(), weakRecords)))
            .Where(x => !SameTypeRoles(x.Group, items) && !IsCallbackSet(x.Group, items, options.Number("grp.functionShare", 0.5)))
            .Select(x => (x.Group, x.Match, Score: Score(x.Group, items, x.Match, ambient)))
            .OrderByDescending(x => x.Score).ThenBy(x => KeyOf(x.Group.Ids), StringComparer.Ordinal).ToList();
        var kept = new List<(Group Leader, RecordMatch Match, List<Group> Members)>();
        foreach (var (g, match, _) in scored)
        {
            var at = match.Strength == 2 ? -1 : kept.FindIndex(k => k.Match.Strength != 2 && Related(k.Leader, g, dominance));
            if (at >= 0) kept[at].Members.Add(g);
            else kept.Add((g, match, new List<Group>()));
        }
        var shown = kept.Select(k => (Family: FamilyOf(k.Leader, k.Members), k.Match))
            .Where(x => x.Match.Strength > 0 || x.Family.Leader.Ids.Length > 2 || KeepsPair(x.Family, items, ambient, itemSupport, options.Number("grp.operandShare", 0.7)))
            .ToList();
        return FoldSlices(shown, items, ambient, options.Int("grp.sliceShared", 2), options.Int("grp.sliceLack", 1), options.Number("grp.sliceJaccard", 0.5), options.Int("grp.sliceDistinctive", 1) != 0)
            .OrderByDescending(x => Score(x.Family.Union with { Ids = x.Family.Leader.Ids }, items, x.Match, ambient))
            .ThenBy(x => KeyOf(x.Family.Leader.Ids), StringComparer.Ordinal).Take(400)
            .Select(x => ToFinding(facts, items, x.Family, x.Match, ambient, scope, withReceiver));
    }

    /// <summary>The same type under placeholder names, repeated in one group (two points), is one type in different roles, not a record.</summary>
    private static bool SameTypeRoles(Group g, List<Item> items)
    {
        var repeated = g.Ids.Select(i => items[i]).GroupBy(m => m.Type).Where(x => x.Count() > 1).SelectMany(x => x).ToList();
        return repeated.Count > 0 && repeated.Count(m => Placeholder.Contains(m.Name)) * 2 >= repeated.Count;
    }

    private static readonly Regex FunctionText = new(@"^Function\d*<", RegexOptions.Compiled);

    /// <summary>Closures sharing a function type with an operand are callbacks that happen to travel together, not a record.</summary>
    private static bool IsCallbackSet(Group g, List<Item> items, double share)
        => share > 0 && g.Ids.Count(i => FunctionText.IsMatch(items[i].Type)) >= share * g.Ids.Length;

    /// <summary>Folds a family into a larger one when it is a slice of it: the members of its core are (all but at most <paramref name="maxLack"/>)
    /// members of the other's core or optional members, whichever methods carry them. Chains resolve to the root.</summary>
    private static List<(Family Family, RecordMatch Match)> FoldSlices(List<(Family Family, RecordMatch Match)> all, List<Item> items,
        HashSet<string> ambient, int minShared, int maxLack, double jaccard, bool distinctive)
    {
        if (all.Count < 2) return all;
        HashSet<int> Union(Family f) => f.Leader.Ids.Concat(f.Optional.Select(o => o.Id)).ToHashSet();
        var unions = all.Select(x => Union(x.Family)).ToList();
        var order = all.Select((x, i) => (I: i, Score: Score(x.Family.Union with { Ids = x.Family.Leader.Ids }, items, x.Match, ambient)))
            .OrderByDescending(x => x.Score).Select((x, rank) => (x.I, rank)).ToDictionary(x => x.I, x => x.rank);
        var parent = new int[all.Count];
        for (var b = 0; b < all.Count; b++)
        {
            parent[b] = b;
            if (all[b].Match.Strength == 2) continue;
            var core = all[b].Family.Leader.Ids;
            if (distinctive && core.Any(i => !Primitive.Contains(items[i].Type) && !items[i].Type.StartsWith('$') && !ambient.Contains(items[i].Type))) continue;
            var best = (A: -1, Lack: int.MaxValue);
            for (var a = 0; a < all.Count; a++)
            {
                if (a == b) continue;
                var coreA = all[a].Family.Leader.Ids.Length;
                if (coreA < core.Length || (coreA == core.Length && order[a] > order[b])) continue;
                var shared = core.Count(unions[a].Contains);
                var lack = core.Length - shared;
                var jac = (double)unions[a].Intersect(unions[b]).Count() / unions[a].Union(unions[b]).Count();
                var slice = shared >= minShared && (lack <= maxLack || (jaccard > 0 && jac >= jaccard && lack <= 2 * maxLack));
                if (!slice) continue;
                if (lack < best.Lack || (lack == best.Lack && best.A >= 0 && order[a] < order[best.A])) best = (a, lack);
            }
            if (best.A >= 0) parent[b] = best.A;
        }
        int Root(int i) { while (parent[i] != i) i = parent[i]; return i; }
        var result = new List<(Family, RecordMatch)>();
        for (var a = 0; a < all.Count; a++)
        {
            if (parent[a] != a) continue;
            var slices = Enumerable.Range(0, all.Count).Where(b => b != a && Root(b) == a).ToList();
            if (slices.Count == 0) { result.Add(all[a]); continue; }
            var fa = all[a].Family;
            var methods = fa.Union.Methods.Concat(slices.SelectMany(b => all[b].Family.Union.Methods)).DistinctBy(m => m.Id).ToList();
            var core = fa.Leader.Ids.ToHashSet();
            var extra = slices.SelectMany(b => unions[b]).Concat(fa.Optional.Select(o => o.Id)).Where(i => !core.Contains(i)).Distinct()
                .Select(i => (Id: i, Count: methods.Count(m => m.Items.Contains(i))))
                .OrderByDescending(x => x.Count).ThenBy(x => x.Id).ToList();
            var folded = fa.Folded + slices.Sum(b => 1 + all[b].Family.Folded);
            result.Add((new Family(fa.Leader, new Group(fa.Leader.Ids, methods.Count, methods), folded, extra), all[a].Match));
        }
        return result;
    }

    /// <summary>Non-primitive parameter types that appear in a large share of all methods, or of one layer: configuration and shared contexts.</summary>
    private static HashSet<string> AmbientTypes(Facts facts, List<(SignatureFact Sig, DefinitionFact Def)> scope, DetectorOptions options)
    {
        var share = options.Number("grp.ambientShare", 0.05);
        var layerShare = options.Number("grp.ambientLayerShare", 0.1);
        var wideFields = options.Int("grp.ambientFields", 4);
        var wideUse = options.Int("grp.ambientUse", 20);
        var minLayer = options.Int("grp.ambientMinLayer", 100);
        var overall = new Dictionary<string, int>(StringComparer.Ordinal);
        var byLayer = new Dictionary<(string, string), int>();
        var layerSize = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (sig, def) in scope)
        {
            var layer = LayerOf(facts, def.FileId);
            layerSize[layer] = layerSize.GetValueOrDefault(layer) + 1;
            foreach (var t in sig.Parameters.Select(p => p.Type.Text).Where(t => !Primitive.Contains(t) && !t.StartsWith('$')).Distinct())
            {
                overall[t] = overall.GetValueOrDefault(t) + 1;
                byLayer[(layer, t)] = byLayer.GetValueOrDefault((layer, t)) + 1;
            }
        }
        var result = new HashSet<string>(overall.Where(kv => kv.Value >= share * scope.Count).Select(kv => kv.Key), StringComparer.Ordinal);
        var wide = facts.DefinitionsOfKind(DefKind.Type).Where(t => options.IsConsumer(t.Root) && facts.TypeHeaderOf(t.Id) is { IsSum: false })
            .GroupBy(t => t.Name).Where(x => x.Count() == 1).Select(x => x.First())
            .Where(t => facts.FieldsOf(t.Id).Count() >= wideFields).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var (t, n) in overall)
            if (n >= wideUse && wide.Contains(t)) result.Add(t);
        foreach (var ((layer, t), n) in byLayer)
            if (layerSize[layer] >= minLayer && n >= layerShare * layerSize[layer]) result.Add(t);
        return result;
    }

    /// <summary>A pair is a finding when neither member is ambient, or when both are and larger sets were folded into it (a shared context);
    /// an ambient member next to an ordinary one is a configuration plus its operand, unless the operand almost always (<c>grp.operandShare</c>, 0.7 of its uses) travels with it, as a derived table does.</summary>
    private static bool KeepsPair(Family f, List<Item> items, HashSet<string> ambient, int[] itemSupport, double operandShare)
    {
        var count = f.Leader.Ids.Count(i => ambient.Contains(items[i].Type));
        if (count == 0) return true;
        if (count == f.Leader.Ids.Length) return f.Optional.Count > 0;
        return f.Leader.Ids.Where(i => !ambient.Contains(items[i].Type)).All(i => f.Union.Support >= operandShare * itemSupport[i]);
    }

    private static bool SharesStem(Facts facts, DefinitionFact record, string stem)
        => facts.FieldsOf(record.Id).Any(f => f.Name.Contains(stem, StringComparison.OrdinalIgnoreCase) || f.Type.Text.Contains(stem, StringComparison.OrdinalIgnoreCase));

    private static Family FamilyOf(Group leader, List<Group> folded)
    {
        if (folded.Count == 0) return new Family(leader, leader, 0, new());
        var methods = leader.Methods.Concat(folded.SelectMany(f => f.Methods)).DistinctBy(m => m.Id).ToList();
        var core = leader.Ids.ToHashSet();
        var optional = folded.SelectMany(f => f.Ids).Where(i => !core.Contains(i)).Distinct()
            .Select(i => (Id: i, Count: methods.Count(m => m.Items.Contains(i))))
            .OrderByDescending(x => x.Count).ThenBy(x => x.Id).ToList();
        return new Family(leader, new Group(leader.Ids, methods.Count, methods), folded.Count, optional);
    }

    /// <summary>One group is a slice of a better-ranked one when their members are nested (or at least half shared) and
    /// their methods overlap by at least <paramref name="dominance"/> of the larger method set: one context seen at two sizes.</summary>
    private static bool Related(Group kept, Group other, double dominance)
    {
        var common = kept.Ids.Count(other.Ids.Contains);
        var nested = common == Math.Min(kept.Ids.Length, other.Ids.Length);
        if (!nested && common * 2 < kept.Ids.Length + other.Ids.Length - common) return false;
        var mine = kept.Methods.Select(m => m.Id).ToHashSet();
        var overlap = other.Methods.Count(m => mine.Contains(m.Id));
        return overlap >= dominance * Math.Max(kept.Methods.Count, other.Methods.Count);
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

    private static double Score(Group g, List<Item> items, RecordMatch match, HashSet<string> ambient)
    {
        var strength = g.Ids.Sum(i => items[i].Weight);
        var files = g.Methods.Select(m => m.FileId).Distinct().Count();
        var layers = g.Methods.Select(m => m.Layer).Distinct().Count();
        var score = strength * Math.Pow(g.Support, 0.3) * Math.Pow(files, 0.8) * (1 + 0.3 * (layers - 1));
        if (g.Ids.Length >= 3) score *= 1.5;
        return match.Strength switch { 2 => score * 3, 1 => score * 1.5, _ => score };
    }

    private Finding ToFinding(Facts facts, List<Item> items, Family family, RecordMatch match, HashSet<string> ambient,
        List<(SignatureFact Sig, DefinitionFact Def)> scope, bool withReceiver)
    {
        var g = family.Union;
        var members = family.Leader.Ids.Select(i => items[i]).ToList();
        var files = g.Methods.Select(m => m.FileId).Distinct().Count();
        var layers = g.Methods.Select(m => m.Layer).Distinct().Count();
        var sample = g.Methods
            .OrderBy(m => facts.FileOf(m.FileId)?.Path, StringComparer.Ordinal).ThenBy(m => m.Id)
            .GroupBy(m => m.FileId).Select(x => x.First()).Take(10).ToList();
        var typeOnly = TypeOnlySupport(scope, members, withReceiver);
        var text = string.Join(", ", members.Select(m => m.Text));
        if (family.Optional.Count > 0)
            text += " [+ " + string.Join(", ", family.Optional.Take(6).Select(o => $"{items[o.Id].Text} in {o.Count}")) + "]";
        var recordNote = match.Strength switch
        {
            2 => $"; record {facts.QualifiedName(match.TypeId)} already has these fields and is not used",
            1 => $"; record {facts.QualifiedName(match.TypeId)} has the same field types",
            _ => ""
        };
        var ambientCount = members.Count(m => ambient.Contains(m.Type));
        var kind = ambientCount == members.Count && match.Strength == 0 ? "context" : "group";
        var message = $"{kind} ({text}) in {g.Support} methods, {files} files, {layers} layers{recordNote}";
        var subjects = sample.Select(m => m.Id).ToList();
        if (match.Strength > 0) subjects.Insert(0, match.TypeId);
        var finding = Finding.Create(facts, Code, subjects, Score(g with { Ids = family.Leader.Ids }, items, match, ambient), message,
            Finding.Counts(("support", g.Support), ("files", files), ("layers", layers), ("members", members.Count),
                ("record", match.Strength), ("typeOnly", typeOnly), ("folded", family.Folded), ("ambient", ambientCount),
                ("optional", family.Optional.Count)),
            sample.Select(m => facts.SiteOf(m.Id)).OfType<FindingSite>());
        return finding with { Key = Finding.KeyOf(Code, members.Select(m => "group:" + m.Text)) };
    }

    /// <summary>Primitive parameters whose name is a prefix of a consumer record's name (<c>tol</c> of <c>Tolerances</c>) while the record
    /// is itself passed in many signatures: reported once per record with both counts.</summary>
    private IEnumerable<Finding> SingleFindings(Facts facts, DetectorOptions options,
        List<(SignatureFact Sig, DefinitionFact Def)> scope, int minUse)
    {
        var records = facts.DefinitionsOfKind(DefKind.Type)
            .Where(t => options.IsConsumer(t.Root) && facts.TypeHeaderOf(t.Id) is { IsSum: false } && facts.FieldsOf(t.Id).Count() >= 2)
            .GroupBy(t => t.Name).Where(x => x.Count() == 1).ToDictionary(x => x.Key, x => x.First(), StringComparer.Ordinal);
        var passed = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        var loose = new Dictionary<(string Name, string Type), HashSet<int>>();
        foreach (var (sig, def) in scope)
            foreach (var p in sig.Parameters)
            {
                if (records.ContainsKey(p.Type.Text)) (passed.TryGetValue(p.Type.Text, out var set) ? set : passed[p.Type.Text] = new()).Add(def.Id);
                else if (Primitive.Contains(p.Type.Text) && p.Name.Length >= 3)
                    (loose.TryGetValue((p.Name, p.Type.Text), out var l) ? l : loose[(p.Name, p.Type.Text)] = new()).Add(def.Id);
            }
        var byRecord = new Dictionary<string, List<(string Name, string Type, HashSet<int> Methods)>>(StringComparer.Ordinal);
        foreach (var ((name, type), methods) in loose.Where(kv => kv.Value.Count >= minUse))
        {
            var best = passed.Where(kv => kv.Value.Count >= minUse && kv.Key.StartsWith(name, StringComparison.OrdinalIgnoreCase) && SharesStem(facts, records[kv.Key], name))
                .OrderByDescending(kv => kv.Value.Count).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key).FirstOrDefault();
            if (best is null) continue;
            (byRecord.TryGetValue(best, out var list) ? list : byRecord[best] = new()).Add((name, type, methods));
        }
        foreach (var (record, list) in byRecord)
        {
            var all = list.SelectMany(l => l.Methods).Distinct().OrderBy(id => facts.QualifiedName(id), StringComparer.Ordinal).ToList();
            var files = all.Select(id => facts.Definition(id)!.FileId).Distinct().Count();
            var parts = string.Join(", ", list.OrderByDescending(l => l.Methods.Count).ThenBy(l => l.Name, StringComparer.Ordinal).Select(l => $"{l.Name}: {l.Type} in {l.Methods.Count}"));
            var message = $"single loose parameters ({parts}) while record {record} exists and is passed in {passed[record].Count} methods";
            var subjects = all.Take(10).ToList();
            subjects.Insert(0, records[record].Id);
            var finding = Finding.Create(facts, Code, subjects, Math.Pow(all.Count, 0.5) * Math.Pow(passed[record].Count, 0.3) * (1 + Math.Log(files)),
                message, Finding.Counts(("single", 1), ("support", all.Count), ("files", files), ("members", list.Count), ("recordUse", passed[record].Count)),
                all.Take(10).Select(id => facts.SiteOf(id)).OfType<FindingSite>());
            yield return finding with { Key = Finding.KeyOf(Code, new[] { "single:" + record + ":" + string.Join(",", list.Select(l => l.Name).Order(StringComparer.Ordinal)) }) };
        }
    }

    /// <summary>The comma-separated parts of a type argument list, split outside nested angle brackets.</summary>
    private static string[] TopLevelElements(string arguments)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < arguments.Length; i++)
        {
            if (arguments[i] == '<') depth++;
            else if (arguments[i] == '>') depth--;
            else if (arguments[i] == ',' && depth == 0)
            {
                parts.Add(arguments[start..i].Trim());
                start = i + 1;
            }
        }
        parts.Add(arguments[start..].Trim());
        return parts.ToArray();
    }

    /// <summary>The methods of the detector's scope whose parameters (the receiver too under <c>grp.receiver=include</c>)
    /// hold all the group's types as a multiset.</summary>
    private static int TypeOnlySupport(List<(SignatureFact Sig, DefinitionFact Def)> scope, List<Item> members, bool withReceiver)
    {
        var need = members.GroupBy(m => m.Type).ToDictionary(x => x.Key, x => x.Count());
        return scope.Count(x => need.All(n => x.Sig.Parameters.Skip(withReceiver ? 0 : 1).Count(p => p.Type.Text == n.Key) >= n.Value));
    }

    private sealed record RecordMatch(int Strength, int TypeId);

    private static bool NamesAgree(List<Item> members, List<(string Name, string Type)> fields)
    {
        var free = fields.ToList();
        foreach (var m in members)
        {
            var at = free.FindIndex(f => f.Type == m.Type && (f.Name.StartsWith(m.Name, StringComparison.OrdinalIgnoreCase)
                || m.Name.StartsWith(f.Name, StringComparison.OrdinalIgnoreCase)));
            if (at < 0) return false;
            free.RemoveAt(at);
        }
        return true;
    }

    private sealed class RecordIndex(List<(int TypeId, List<(string Name, string Type)> Fields)> records)
    {
        public RecordMatch Match(List<Item> members, bool weakRecords)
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
                var strong = shared >= 2 && distinctive && shared == have.Count && have.Count == members.Count;
                var weak = !strong && informative && fields.Count == members.Count
                    && fields.Select(f => f.Type).Order(StringComparer.Ordinal).SequenceEqual(multiset)
                    && (weakRecords || NamesAgree(members, fields));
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
            var elements = TopLevelElements(g.Key[(g.Key.IndexOf('<') + 1)..^1]);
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
