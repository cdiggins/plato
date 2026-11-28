// Finds consumer definitions that could move to the standard library as they are, and definitions declared in the wrong layer.
namespace Ara3D.Geometry.Navigation;

/// <summary>Two kinds of finding from one reference graph over the consumer's functions and types.
/// <list type="bullet">
/// <item><c>MOV</c>: a group of definitions whose transitive references stay inside the standard library
/// (a leaf) or drag along only a few other consumer definitions (<c>closure</c>), ranked by how many layers and
/// files use them. Grouping: a function whose first parameter is a movable type joins that type's group;
/// every other function joins the group of its library block; a type is a group head. Newtype wrappers over
/// a primitive are one aggregate finding, ranked low.</item>
/// <item><c>MOV-LAYER</c>: a definition declared in layer N whose uses are mostly in lower-numbered layers.
/// Scores stay below 1 so they rank under every <c>MOV</c> finding.</item>
/// </list>
/// A reference whose targets are several consumer units, or a mix of stdlib and consumer ones (an overload
/// group, or a field name several types share), is narrowed: a consumer target whose type the caller
/// never touches (the type itself, or the consumer-typed parameters of a function) is dropped
/// (<c>narrowed</c>); the rest are kept as dependencies and counted (<c>ambiguous</c>). When nothing is
/// plausible and no stdlib target exists, all are kept. Options: <c>mov.maxClosure</c> 3, <c>mov.minUses</c> 2, <c>mov.minFiles</c> 2,
/// <c>mov.minBodyLines</c> 1, <c>mov.maxFanout</c> 6, <c>mov.countLaws</c> 0, <c>mov.stdlib</c> 1,
/// <c>mov.layer</c> 1, <c>mov.wrappers</c> 1, <c>mov.overloads</c> narrow (or strict, lenient), <c>mov.layerMinUses</c> 3, <c>mov.members</c> 20, <c>mov.bigBody</c> 10 (a body this long qualifies with uses in one file).</summary>
public sealed class MovableDetector : IDetector
{
    public const string LayerCode = "MOV-LAYER";

    public string Code => "MOV";

    public string Description => "Consumer definitions whose references stay in the stdlib (move candidates), and definitions used mostly from lower layers";

    public IEnumerable<Finding> Run(Facts facts, DetectorOptions options)
    {
        var s = MovableSettings.From(options);
        var graph = MovableGraph.Build(facts, options, s);
        var findings = new List<Finding>();
        if (s.Stdlib)
            findings.AddRange(StdlibFindings(facts, graph, s));
        if (s.Layer)
            findings.AddRange(LayerFindings(facts, graph, s));
        return findings;
    }

    // ----- stdlib candidates -----

    private static IEnumerable<Finding> StdlibFindings(Facts facts, MovableGraph graph, MovableSettings s)
    {
        var candidates = graph.Units.Values.Where(u => graph.IsCandidate(u, s)).ToList();
        var wrappers = candidates.Where(u => graph.IsWrapper(u)).ToList();
        var movable = candidates.Except(wrappers).Where(u => graph.IsMovable(u, s)).ToList();
        var movableTypes = movable.Where(u => u.Def.Kind == DefKind.Type).Select(u => u.Def.Id).ToHashSet();
        var groups = movable.GroupBy(u => GroupKey(facts, u, movableTypes)).ToList();
        var findings = groups.Select(g => GroupFinding(facts, graph, g.Key, g.ToList(), s)).ToList();
        if (s.Wrappers && wrappers.Count > 0)
            findings.AddRange(WrapperFinding(facts, graph, wrappers, s));
        return findings;
    }

    private static string GroupKey(Facts facts, Unit u, HashSet<int> movableTypes)
    {
        if (u.Def.Kind == DefKind.Type)
            return "T" + u.Def.Id;
        var first = facts.SignatureOf(u.Def.Id)?.Parameters.FirstOrDefault()?.Type.Id ?? -1;
        return movableTypes.Contains(first) ? "T" + first : "L" + u.Def.Owner;
    }

    /// <summary>Breadth of use over the squared closure size, so a leaf outranks anything that drags another definition.
    /// A type counts for a third (widely used types are mostly domain vocabulary), a function with no named
    /// parameter for a fifth (a constant or a tunable), and use in one layer or two for half or four fifths.</summary>
    internal static double MemberScore(Facts facts, Unit u)
        => (2.0 * u.Layers + Math.Log2(1 + u.Files) + 0.5 * Math.Log2(1 + u.UseCount)) / Math.Pow(1 + u.Closure!.Count, 2)
           * (u.Def.Kind == DefKind.Type ? 0.33 : IsConstant(facts, u.Def) ? 0.2 : 1.0);

    private static bool IsConstant(Facts facts, DefinitionFact d)
        => facts.SignatureOf(d.Id)?.Parameters.All(p => p.Name == "_") ?? false;

    private static double Breadth(int layers) => layers switch { <= 1 => 0.5, 2 => 0.8, _ => 1.0 };

    private static Finding GroupFinding(Facts facts, MovableGraph graph, string key, List<Unit> members, MovableSettings s)
    {
        var ranked = members.OrderByDescending(m => MemberScore(facts, m)).ThenBy(m => facts.QualifiedName(m.Def.Id), StringComparer.Ordinal).ToList();
        var memberIds = ranked.Select(m => m.Def.Id).ToHashSet();
        var uses = ranked.SelectMany(m => m.Uses).DistinctBy(r => r.Id).ToList();
        var files = uses.Select(r => r.FileId).Distinct().Count();
        var layers = uses.Select(r => Layer(facts, r.FileId)).Distinct().Count();
        var dragged = ranked.SelectMany(m => m.Closure!).Distinct().Count(id => !memberIds.Contains(id));
        var leaves = ranked.Count(m => m.Closure!.Count == 0);
        var best = ranked.Select(m => MemberScore(facts, m)).ToList();
        var score = (best[0] + 0.25 * best.Skip(1).Take(4).Sum()) * (0.5 + 0.5 * leaves / ranked.Count) * Breadth(layers)
                    * (key[0] == 'T' && ranked.Count == 1 ? 0.5 : 1.0);
        var head = key[0] == 'T' ? facts.Definition(int.Parse(key[1..])) : facts.Definition(int.Parse(key[1..]));
        var label = key[0] == 'T' ? "type " + head?.Name + " and its functions" : "library " + (head?.Name ?? "?");
        var names = string.Join(", ", ranked.Take(5).Select(m => m.Def.Name)) + (ranked.Count > 5 ? $" (+{ranked.Count - 5})" : "");
        var top = ranked.Take(s.Members).ToList();
        var drags = ranked.SelectMany(m => m.Closure!).Where(id => !memberIds.Contains(id)).GroupBy(id => id)
            .OrderByDescending(g => g.Count()).Take(3).Select(g => facts.QualifiedName(g.Key).Split('(')[0]).ToList();
        var dragText = drags.Count == 0 ? "" : "; drags " + string.Join(", ", drags) + (dragged > drags.Count ? $" (+{dragged - drags.Count})" : "");
        return Finding.Create(facts, "MOV", top.Select(m => m.Def.Id).ToList(), score,
            $"{label}: {ranked.Count} movable ({leaves} leaves), {uses.Count} uses in {layers} layers: {names}{dragText}",
            Finding.Counts(("members", ranked.Count), ("leaves", leaves), ("uses", uses.Count), ("files", files),
                ("layers", layers), ("closure", ranked.Max(m => m.Closure!.Count)), ("dragged", dragged),
                ("ambiguous", ranked.Sum(m => m.Ambiguous)), ("narrowed", ranked.Sum(m => m.Narrowed)),
                ("lines", ranked.Sum(m => m.Def.BodyLines))),
            top.Take(10).Select(m => facts.SiteOf(m.Def.Id)).OfType<FindingSite>());
    }

    private static IEnumerable<Finding> WrapperFinding(Facts facts, MovableGraph graph, List<Unit> wrappers, MovableSettings s)
    {
        var used = wrappers.Where(w => w.UseCount >= s.MinUses && w.Files >= s.MinFiles).OrderByDescending(w => w.UseCount).ToList();
        if (used.Count == 0)
            yield break;
        var uses = used.SelectMany(w => w.Uses).DistinctBy(r => r.Id).ToList();
        var layers = uses.Select(r => Layer(facts, r.FileId)).Distinct().Count();
        var top = used.Take(s.Members).ToList();
        yield return Finding.Create(facts, "MOV", top.Select(w => w.Def.Id).ToList(), 1 + layers / 20.0,
            $"{used.Count} newtype wrappers over a primitive (domain vocabulary), {uses.Count} uses in {layers} layers: "
            + string.Join(", ", used.Take(5).Select(w => w.Def.Name)),
            Finding.Counts(("members", used.Count), ("uses", uses.Count),
                ("files", uses.Select(r => r.FileId).Distinct().Count()), ("layers", layers)),
            top.Take(10).Select(w => facts.SiteOf(w.Def.Id)).OfType<FindingSite>());
    }

    // ----- misplaced layer -----

    private static IEnumerable<Finding> LayerFindings(Facts facts, MovableGraph graph, MovableSettings s)
    {
        foreach (var u in graph.Units.Values.Where(u => graph.IsCandidate(u, s) && !graph.IsWrapper(u)))
        {
            var declared = LayerIndex(Layer(facts, u.Def.FileId));
            if (declared < 0)
                continue;
            var byIndex = u.Uses.Select(r => (Ref: r, Index: LayerIndex(Layer(facts, r.FileId)))).Where(x => x.Index >= 0).ToList();
            var lower = byIndex.Where(x => x.Index < declared).ToList();
            if (lower.Count < s.LayerMinUses || lower.Count * 2 < byIndex.Count)
                continue;
            var lowest = lower.Min(x => x.Index);
            var raw = declared - lowest + Math.Log2(1 + lower.Count);
            var layerNames = lower.GroupBy(x => Layer(facts, x.Ref.FileId)).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => $"{g.Key}({g.Count()})");
            yield return Finding.Create(facts, LayerCode, new[] { u.Def.Id }, raw / (raw + 20),
                $"{u.Def.Name} is declared in {Layer(facts, u.Def.FileId)} but {lower.Count} of {byIndex.Count} uses are in lower layers: {string.Join(", ", layerNames)}",
                Finding.Counts(("declared", declared), ("lowest", lowest), ("uses", byIndex.Count), ("lowerUses", lower.Count),
                    ("layers", byIndex.Select(x => x.Index).Distinct().Count()), ("files", u.Files)),
                new[] { facts.SiteOf(u.Def.Id) }.Concat(lower.OrderBy(x => x.Index).Select(x => facts.SiteOf(x.Ref)).Take(9)).OfType<FindingSite>());
        }
    }

    /// <summary>The first path segment of a file ("05-face-meshing"), or "" for a file directly in its root.</summary>
    internal static string Layer(Facts facts, int fileId)
    {
        var path = facts.FileOf(fileId)?.Path ?? "";
        var slash = path.IndexOf('/');
        return slash < 0 ? "" : path[..slash];
    }

    /// <summary>The leading number of a layer folder name, or -1 when it has none.</summary>
    internal static int LayerIndex(string layer)
    {
        var digits = layer.TakeWhile(char.IsDigit).ToArray();
        return digits.Length > 0 && int.TryParse(new string(digits), out var n) ? n : -1;
    }
}

internal sealed record MovableSettings(int MaxClosure, int MinUses, int MinFiles, int MinBodyLines, int MaxFanout,
    bool CountLaws, bool Stdlib, bool Layer, bool Wrappers, string Overloads, int LayerMinUses, int Members, int BigBody)
{
    public static MovableSettings From(DetectorOptions o) => new(
        o.Int("mov.maxClosure", 3), o.Int("mov.minUses", 2), o.Int("mov.minFiles", 2), o.Int("mov.minBodyLines", 1),
        o.Int("mov.maxFanout", 6), o.Int("mov.countLaws", 0) != 0, o.Int("mov.stdlib", 1) != 0,
        o.Int("mov.layer", 1) != 0, o.Int("mov.wrappers", 1) != 0, o.Text("mov.overloads", "narrow"),
        o.Int("mov.layerMinUses", 3), o.Int("mov.members", 20), o.Int("mov.bigBody", 10));
}

/// <summary>A consumer function, type or interface with its resolved dependencies and the references that use it.</summary>
internal sealed class Unit
{
    public Unit(DefinitionFact def) => Def = def;

    public DefinitionFact Def { get; }
    public HashSet<int> Deps { get; } = new();
    public List<ReferenceFact> Uses { get; } = new();
    public int Ambiguous { get; set; }
    public int Narrowed { get; set; }

    /// <summary>Other consumer units reached transitively, or null when more than the cap.</summary>
    public HashSet<int>? Closure { get; set; }

    public int UseCount => Uses.Count;
    public int Files { get; set; }
    public int Layers { get; set; }
}

/// <summary>A reference with its distinct consumer units; it is uncertain when it also names stdlib definitions
/// (a mixed overload group) or several consumer units (overloads, or same-named fields of different types).</summary>
internal sealed record RefView(ReferenceFact Ref, int[] Units, int External)
{
    public bool Uncertain => External > 0 || Units.Length > 1;
}

/// <summary>The dependency and use graph over consumer units, built in one pass over the references.</summary>
internal sealed class MovableGraph
{
    private readonly Facts _facts;
    private readonly DetectorOptions _options;
    private readonly Dictionary<int, int> _resolved = new();

    public Dictionary<int, Unit> Units { get; }

    private MovableGraph(Facts facts, DetectorOptions options)
    {
        _facts = facts;
        _options = options;
        Units = facts.DefinitionsOfKind(DefKind.Method)
            .Concat(facts.DefinitionsOfKind(DefKind.Type))
            .Concat(facts.DefinitionsOfKind(DefKind.Interface))
            .Where(d => options.IsConsumer(d.Root) && !d.Synthetic && facts.FileOf(d.FileId)?.IsBound == true)
            .ToDictionary(d => d.Id, d => new Unit(d));
    }

    public static MovableGraph Build(Facts facts, DetectorOptions options, MovableSettings s)
    {
        var g = new MovableGraph(facts, options);
        var byFrom = new Dictionary<int, List<RefView>>();
        foreach (var r in facts.References)
        {
            if (r.Targets.Count == 0)
                continue;
            var from = g.Resolve(r.Enclosing);
            var targets = new HashSet<int>();
            var external = 0;
            foreach (var t in r.Targets)
            {
                var d = facts.Definition(t);
                if (d == null)
                    continue;
                if (!options.IsConsumer(d.Root))
                    external++;
                else if (g.Resolve(t) is var u && u >= 0 && u != from)
                    targets.Add(u);
            }
            if (targets.Count == 0)
                continue;
            if (from >= 0)
                byFrom.GetOrAdd(from).Add(new RefView(r, targets.ToArray(), external));
            if (r.Targets.Count <= s.MaxFanout && (s.CountLaws || !g.IsLawSite(r, from)))
                foreach (var u in targets)
                    g.Units[u].Uses.Add(r);
        }
        foreach (var (from, views) in byFrom)
            g.AddDependencies(g.Units[from], views, s);
        foreach (var u in g.Units.Values)
        {
            u.Files = u.Uses.Select(r => r.FileId).Distinct().Count();
            u.Layers = u.Uses.Select(r => MovableDetector.Layer(facts, r.FileId)).Distinct().Count();
            u.Closure = g.ClosureOf(u.Def.Id, s.MaxClosure);
        }
        return g;
    }

    private int Resolve(int defId)
    {
        if (defId < 0)
            return -1;
        if (_resolved.TryGetValue(defId, out var known))
            return known;
        var d = _facts.Definition(defId);
        var result = d == null ? -1 : Units.ContainsKey(d.Id) ? d.Id : Resolve(d.Owner);
        _resolved[defId] = result;
        return result;
    }

    private bool IsLawSite(ReferenceFact r, int from)
        => (_facts.FileOf(r.FileId)?.Path.EndsWith(".laws.plato", StringComparison.Ordinal) ?? false)
           || (from >= 0 && Units[from].Def.Name.StartsWith("Law_", StringComparison.Ordinal));

    private IEnumerable<int> ParamTypeUnits(int methodId)
        => (_facts.SignatureOf(methodId)?.Parameters ?? Array.Empty<ParameterFact>())
            .SelectMany(p => p.Type.ArgIds.Append(p.Type.Id))
            .Where(id => Units.TryGetValue(id, out var u) && u.Def.Kind == DefKind.Type);

    private void AddDependencies(Unit unit, List<RefView> views, MovableSettings s)
    {
        var firm = views.Where(v => !v.Uncertain).SelectMany(v => v.Units).ToHashSet();
        unit.Deps.UnionWith(firm);
        var touched = firm.Where(id => Units[id].Def.Kind == DefKind.Type)
            .Concat(firm.Where(id => Units[id].Def.Kind == DefKind.Method).SelectMany(ParamTypeUnits))
            .Concat(unit.Def.Kind == DefKind.Method ? ParamTypeUnits(unit.Def.Id) : Enumerable.Empty<int>())
            .ToHashSet();
        foreach (var v in views.Where(v => v.Uncertain))
        {
            var mixed = v.External > 0;
            var keep = s.Overloads == "lenient" && mixed ? new List<int>() : v.Units.Where(c => Plausible(c, touched, mixed, s)).ToList();
            if (keep.Count == 0 && !mixed)
                keep = v.Units.ToList();
            unit.Narrowed += v.Units.Length - keep.Count;
            if (mixed)
                unit.Ambiguous++;
            unit.Deps.UnionWith(keep);
        }
    }

    /// <summary>Whether a consumer target of an uncertain reference can be meant: a type (reached through one of its
    /// fields or cases) the caller has touched, or a function whose consumer-typed parameters it has touched. A consumer
    /// function over stdlib types only, sharing its name with stdlib functions, is a possible target that cannot be told
    /// from the stdlib one; <c>narrow</c> (default) leaves it out of the closure, <c>strict</c> keeps it.</summary>
    private bool Plausible(int candidate, HashSet<int> touched, bool mixed, MovableSettings s)
    {
        switch (Units[candidate].Def.Kind)
        {
            case DefKind.Type:
                return touched.Contains(candidate);
            case DefKind.Method:
                var types = ParamTypeUnits(candidate).ToList();
                return types.Count == 0 ? !mixed || s.Overloads == "strict" : types.All(touched.Contains);
            default:
                return true;
        }
    }

    private HashSet<int>? ClosureOf(int id, int cap)
    {
        var seen = new HashSet<int>();
        var queue = new Queue<int>(Units[id].Deps);
        while (queue.Count > 0)
        {
            var next = queue.Dequeue();
            if (next == id || !seen.Add(next))
                continue;
            if (seen.Count > cap)
                return null;
            foreach (var d in Units[next].Deps)
                queue.Enqueue(d);
        }
        return seen;
    }

    public bool IsLaw(Unit u)
        => u.Def.Name.StartsWith("Law_", StringComparison.Ordinal)
           || (_facts.FileOf(u.Def.FileId)?.Path.EndsWith(".laws.plato", StringComparison.Ordinal) ?? false);

    /// <summary>A non-law method with a body or a type, large enough and used at all.</summary>
    public bool IsCandidate(Unit u, MovableSettings s)
        => !IsLaw(u) && u.UseCount > 0 && u.Def.Kind switch
        {
            DefKind.Type => true,
            DefKind.Method => u.Def.BodyLines >= s.MinBodyLines && _facts.Definition(u.Def.Owner)?.Kind != DefKind.Interface,
            _ => false,
        };

    /// <summary>Within the closure cap and used enough; a body of <c>mov.bigBody</c> lines or more may be used in one file only.</summary>
    public bool IsMovable(Unit u, MovableSettings s)
        => u.Closure != null && u.UseCount >= s.MinUses && (u.Files >= s.MinFiles || u.Def.BodyLines >= s.BigBody);

    /// <summary>A plain type with one field of a primitive type and no methods: domain vocabulary.</summary>
    public bool IsWrapper(Unit u)
    {
        if (u.Def.Kind != DefKind.Type || _facts.TypeHeaderOf(u.Def.Id) is not { IsSum: false })
            return false;
        var fields = _facts.FieldsOf(u.Def.Id);
        return fields.Count == 1
               && _facts.Definition(fields[0].Type.Id) is { Kind: DefKind.Primitive or DefKind.Type } target
               && !_options.IsConsumer(target.Root)
               && fields[0].Type.ArgIds.Count == 0
               && !_facts.DefinitionsOwnedBy(u.Def.Id).Any(d => d.Kind == DefKind.Method);
    }
}

internal static class DictionaryExtensions
{
    public static List<T> GetOrAdd<TKey, T>(this Dictionary<TKey, List<T>> map, TKey key) where TKey : notnull
    {
        if (!map.TryGetValue(key, out var list))
            map[key] = list = new List<T>();
        return list;
    }
}
