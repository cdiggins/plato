// Finds general-purpose consumer definitions that could move to the standard library or replace a stdlib one, and definitions declared in the wrong layer.
namespace Ara3D.Geometry.Navigation;

/// <summary>Two kinds of finding from one reference graph over the consumer's functions and types.
/// <list type="bullet">
/// <item><c>MOV</c>: general-purpose members of the consumer, ranked by how many layers and files use them.
/// A function is general when its signature and its transitive closure mention no consumer type (only
/// primitives, arrays and stdlib types) and the closure holds at most <c>mov.maxClosure</c> other consumer
/// functions; a member that mentions a consumer type is domain vocabulary and is left out, however movable
/// its newtype. Functions group per library block; a consumer type is a head only when it is itself general
/// (a plain record of two or more stdlib-typed fields, used in <c>mov.typeLayers</c> layers or more), and then
/// ranks far below the pure functions. A member that has a stdlib function of the same name and arity (or the
/// same body) is marked "already in stdlib" and ranks up; members with the same body in several blocks are one
/// member with twins.</item>
/// <item><c>MOV-LAYER</c>: a definition declared in layer N whose uses are mostly in lower-numbered layers, in
/// at least <c>mov.layerMinFiles</c> distinct files. Scores stay below 1 so they rank under every <c>MOV</c> finding.</item>
/// </list>
/// A stdlib type that the consumer names at least <c>mov.vocabRatio</c> times as often as the stdlib does outside its own
/// file (and at least <c>mov.vocabMinRefs</c> times) is vocabulary, not a general type: a function over it is a member only
/// when its body has <c>mov.vocabNodes</c> syntax nodes or more, at 0.6 of a pure member weight.
/// A use counts for a definition only when the reference resolves to it: it names one consumer unit, or it is one
/// of several consumer or stdlib targets (an overload group, or a field name several types share) and the
/// caller's own types make it the plausible one (a consumer target whose type the caller never touches is
/// dropped; a function over stdlib types only cannot be told from a stdlib function of that name and counts).
/// A field, case or parameter name that several types share never counts as a use of its owner type.
/// Options: <c>mov.maxClosure</c> 3, <c>mov.minUses</c> 2, <c>mov.minFiles</c> 2, <c>mov.minBodyLines</c> 1,
/// <c>mov.maxFanout</c> 6, <c>mov.countLaws</c> 0, <c>mov.stdlib</c> 1, <c>mov.layer</c> 0 (on request: after the use counting was fixed it finds one definition in this library), <c>mov.wrappers</c> 0,
/// <c>mov.overloads</c> narrow (or strict, lenient), <c>mov.layerMinUses</c> 3, <c>mov.layerMinFiles</c> 3,
/// <c>mov.members</c> 20, <c>mov.bigBody</c> 10 (a body this long qualifies with a single use),
/// <c>mov.typeLayers</c> 3, <c>mov.types</c> 1, <c>mov.constants</c> 0 (zero-parameter functions),
/// <c>mov.skip</c> "Witness,Fixture,Corpus,Generator" (case-insensitive substrings of the file path or the library
/// name; such definitions and uses from them are ignored), <c>mov.twinNodes</c> 8 (the smallest body, in syntax
/// nodes, whose hash counts as the same code; same-signature functions sharing a subtree that is most of both bodies, or the last three CamelCase words of their names, are twins too),
/// <c>mov.vocabRatio</c> 3, <c>mov.vocabMinRefs</c> 20, <c>mov.vocabNodes</c> 30 (see below),
/// <c>mov.deprioritize</c> "FrontEnd,V1" (library-name prefixes whose groups score 0.4, for staged migration copies).
/// A group scores by its pure members: the share of members that are not vocabulary-typed scales it between 0.3 and 1.</summary>
public sealed class MovableDetector : IDetector
{
    public const string LayerCode = "MOV-LAYER";

    public string Code => "MOV";

    public string Description => "General-purpose consumer functions that could move to the stdlib or replace one, and definitions used mostly from lower layers";

    public IEnumerable<Finding> Run(Facts facts, DetectorOptions options)
    {
        var s = MovableSettings.From(options);
        var graph = MovableGraph.Build(facts, options, s);
        var findings = new List<Finding>();
        if (s.Stdlib)
            findings.AddRange(StdlibFindings(facts, options, graph, s));
        if (s.Layer)
            findings.AddRange(LayerFindings(facts, graph, s));
        return findings;
    }

    // ----- stdlib candidates -----

    private static IEnumerable<Finding> StdlibFindings(Facts facts, DetectorOptions options, MovableGraph graph, MovableSettings s)
    {
        var candidates = graph.Units.Values.Where(u => graph.IsCandidate(u, s)).ToList();
        var wrappers = candidates.Where(u => graph.IsWrapper(u)).ToList();
        var pool = candidates.Except(wrappers).Where(u => graph.IsMovable(u, s)).ToList();
        var generalTypes = s.Types
            ? pool.Where(u => u.Def.Kind == DefKind.Type && graph.IsGeneralType(u, s)).Select(u => u.Def.Id).ToHashSet()
            : new HashSet<int>();
        var shapes = facts.Table<BodyShape>(BodyShapes.ShapeTable).ToDictionary(b => b.DefinitionId);
        var stdlib = StdlibIndex.Build(facts, options, shapes, s.TwinNodes);

        int Nodes(Unit u) => shapes.TryGetValue(u.Def.Id, out var shape) ? shape.Nodes : u.Def.BodyLines * 8;
        var general = pool.Where(u => u.Def.Kind == DefKind.Method && (s.Constants || !IsConstant(facts, u.Def))).ToList();
        foreach (var u in general.Where(u => !graph.IsPure(u) && graph.IsVocabularyTyped(u) && Nodes(u) >= s.VocabNodes))
            u.Weight = VocabularyWeight;
        var members = general.Where(u => graph.IsPure(u) || u.Weight < 1).ToList();
        var twins = TwinsOf(facts, graph, members, shapes, facts.Table<BodySubtree>(BodyShapes.SubtreeTable), s.TwinNodes, out var kept);
        var groups = new Dictionary<string, List<Unit>>();
        foreach (var u in kept)
            groups.GetOrAdd("L" + u.Def.Owner).Add(u);
        foreach (var u in pool.Where(u => generalTypes.Contains(u.Def.Id)))
            groups.GetOrAdd("T" + u.Def.Id).Add(u);
        foreach (var u in pool.Where(u => u.Def.Kind == DefKind.Method && !graph.IsPure(u) && u.Weight >= 1))
        {
            var types = graph.SignatureTypes(u.Def.Id).Distinct().ToList();
            if (types.Count == 1 && generalTypes.Contains(types[0]) && graph.IsMemberOf(u, types[0]))
                groups.GetOrAdd("T" + types[0]).Add(u);
        }

        var findings = groups.Where(g => g.Key[0] == 'L' || g.Value.Any(m => m.Def.Kind == DefKind.Type))
            .Select(g => GroupFinding(facts, g.Key, g.Value, twins, stdlib, s)).ToList();
        if (s.Wrappers && wrappers.Count > 0)
            findings.AddRange(WrapperFinding(facts, wrappers, s));
        return findings;
    }

    private const double VocabularyWeight = 0.6;

    /// <summary>The last three words of a CamelCase name (<c>SumOrInvalid</c> of <c>WorkSumOrInvalid</c>), or "" when it has fewer than four:
    /// functions of one signature that share it are variants of one helper.</summary>
    internal static string Suffix(string name)
    {
        var starts = Enumerable.Range(0, name.Length).Where(i => i == 0 || (char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))).ToList();
        return starts.Count >= 4 ? name[starts[^3]..] : "";
    }

    /// <summary>Members with the same body (a hash over at least <paramref name="floor"/> nodes), or the same signature and a
    /// shared subtree of the body, collapse into the best one; the others are returned by the kept member's id.</summary>
    private static Dictionary<int, List<Unit>> TwinsOf(Facts facts, MovableGraph graph, List<Unit> members, Dictionary<int, BodyShape> shapes,
        IReadOnlyList<BodySubtree> subtrees, int floor, out List<Unit> kept)
    {
        var parent = members.ToDictionary(u => u.Def.Id, u => u.Def.Id);
        var byId = members.ToDictionary(u => u.Def.Id);
        int Find(int x) => parent[x] == x ? x : parent[x] = Find(parent[x]);
        void Union(IEnumerable<int> ids)
        {
            var list = ids.ToList();
            foreach (var id in list.Skip(1))
                parent[Find(id)] = Find(list[0]);
        }
        foreach (var group in members.Where(u => shapes.TryGetValue(u.Def.Id, out var shape) && shape.Nodes >= floor)
                     .GroupBy(u => shapes[u.Def.Id].Hash))
            Union(group.Select(u => u.Def.Id));
        var signature = members.ToDictionary(u => u.Def.Id, u => graph.SignatureKey(u.Def.Id));
        int Size(int id) => shapes.TryGetValue(id, out var shape) ? shape.Nodes : 0;
        foreach (var group in subtrees.Where(t => parent.ContainsKey(t.DefinitionId) && t.Nodes >= Math.Max(floor, 12) && t.Nodes >= 0.6 * Size(t.DefinitionId))
                     .GroupBy(t => (signature[t.DefinitionId], t.Hash)))
            Union(group.Select(t => t.DefinitionId).Distinct());
        foreach (var group in members.GroupBy(u => (signature[u.Def.Id], Suffix(u.Def.Name))).Where(g => g.Key.Item2.Length > 0))
            Union(group.Select(u => u.Def.Id));

        var twins = new Dictionary<int, List<Unit>>();
        kept = new List<Unit>();
        foreach (var group in members.GroupBy(u => Find(u.Def.Id)))
        {
            var ranked = group.OrderByDescending(m => MemberScore(facts, m) * m.Weight).ThenBy(m => facts.QualifiedName(m.Def.Id), StringComparer.Ordinal).ToList();
            kept.Add(ranked[0]);
            if (ranked.Count > 1)
                twins[ranked[0].Def.Id] = ranked.Skip(1).ToList();
        }
        return twins;
    }

    /// <summary>Breadth of use over the squared closure size, so a leaf outranks anything that drags another definition.
    /// A type counts for a third, a function with no named parameter for a fifth (a constant or a tunable).</summary>
    internal static double MemberScore(Facts facts, Unit u)
        => (2.0 * u.Layers + Math.Log2(1 + u.Files) + 0.5 * Math.Log2(1 + u.UseCount)) / Math.Pow(1 + u.Closure!.Count, 2)
           * (u.Def.Kind == DefKind.Type ? 0.33 : IsConstant(facts, u.Def) ? 0.2 : 1.0);

    /// <summary>A body of one line is a small helper (0.6), ten lines or more count in full.</summary>
    private static double SizeFactor(Unit u) => 0.6 + 0.4 * Math.Min(1.0, Math.Max(0, u.Def.BodyLines - 1) / 9.0);

    private static bool IsConstant(Facts facts, DefinitionFact d)
        => facts.SignatureOf(d.Id)?.Parameters.All(p => p.Name == "_") ?? false;

    private static double Breadth(int layers) => layers switch { <= 1 => 0.5, 2 => 0.8, _ => 1.0 };

    private static Finding GroupFinding(Facts facts, string key, List<Unit> members, Dictionary<int, List<Unit>> twins, StdlibIndex stdlib, MovableSettings s)
    {
        double Weighted(Unit m) => MemberScore(facts, m) * SizeFactor(m) * m.Weight;
        var ranked = members.OrderByDescending(Weighted).ThenBy(m => facts.QualifiedName(m.Def.Id), StringComparer.Ordinal).ToList();
        var memberIds = ranked.Select(m => m.Def.Id).ToHashSet();
        var uses = ranked.SelectMany(m => m.Uses).DistinctBy(r => r.Id).ToList();
        var files = uses.Select(r => r.FileId).Distinct().Count();
        var layers = uses.Select(r => Layer(facts, r.FileId)).Distinct().Count();
        var dragged = ranked.SelectMany(m => m.Closure!).Distinct().Count(id => !memberIds.Contains(id));
        var leaves = ranked.Count(m => m.Closure!.Count == 0);
        var best = ranked.Select(Weighted).ToList();
        var matches = ranked.Where(m => m.Def.Kind == DefKind.Method)
            .Select(m => (Unit: m, Match: stdlib.Match(facts, m.Def))).Where(x => x.Match != null).ToList();
        var boost = matches.Any(x => x.Match!.Exact) ? 1.6 : matches.Count > 0 ? 1.3 : 1.0;
        var pureShare = ranked.Count(m => m.Weight >= 1) / (double)ranked.Count;
        var staged = s.Deprioritize.Any(k => (facts.Definition(int.Parse(key[1..]))?.Name ?? "").StartsWith(k, StringComparison.Ordinal));
        var score = (best[0] + 0.25 * best.Skip(1).Take(4).Sum()) * (0.5 + 0.5 * leaves / ranked.Count) * Breadth(layers) * boost
                    * (0.3 + 0.7 * pureShare) * (staged ? 0.4 : 1.0) * (key[0] == 'T' ? 0.15 : 1.0);
        var head = facts.Definition(int.Parse(key[1..]));
        var label = key[0] == 'T' ? "type " + head?.Name + " and its functions" : "library " + (head?.Name ?? "?");
        var names = string.Join(", ", ranked.Take(5).Select(m => m.Def.Name)) + (ranked.Count > 5 ? $" (+{ranked.Count - 5})" : "");
        var top = ranked.Take(s.Members).ToList();
        var drags = ranked.SelectMany(m => m.Closure!).Where(id => !memberIds.Contains(id)).GroupBy(id => id)
            .OrderByDescending(g => g.Count()).Take(3).Select(g => facts.QualifiedName(g.Key).Split('(')[0]).ToList();
        var dragText = drags.Count == 0 ? "" : "; drags " + string.Join(", ", drags) + (dragged > drags.Count ? $" (+{dragged - drags.Count})" : "");
        var already = matches.Count == 0 ? "" : "; already in stdlib: " + string.Join(", ", matches.Take(3)
            .Select(x => $"{x.Unit.Def.Name} = {facts.QualifiedName(x.Match!.Std.Id).Split('(')[0]} ({x.Match.How}, replace uses)"))
            + (matches.Count > 3 ? $" (+{matches.Count - 3})" : "");
        var twinUnits = ranked.SelectMany(m => twins.GetValueOrDefault(m.Def.Id) ?? new List<Unit>()).ToList();
        var twinText = twinUnits.Count == 0 ? "" : "; same body also in " + string.Join(", ", twinUnits.Take(3)
            .Select(t => facts.QualifiedName(t.Def.Id).Split('(')[0])) + (twinUnits.Count > 3 ? $" (+{twinUnits.Count - 3})" : "");
        return Finding.Create(facts, "MOV", top.Select(m => m.Def.Id).ToList(), score,
            $"{label}: {ranked.Count} general ({leaves} leaves), {uses.Count} uses in {layers} layers: {names}{already}{twinText}{dragText}",
            Finding.Counts(("members", ranked.Count), ("leaves", leaves), ("uses", uses.Count), ("files", files),
                ("layers", layers), ("closure", ranked.Max(m => m.Closure!.Count)), ("dragged", dragged),
                ("ambiguous", ranked.Sum(m => m.Ambiguous)), ("narrowed", ranked.Sum(m => m.Narrowed)),
                ("lines", ranked.Sum(m => m.Def.BodyLines)), ("inStdlib", matches.Count), ("twins", twinUnits.Count)),
            top.Take(10).Select(m => facts.SiteOf(m.Def.Id)).OfType<FindingSite>());
    }

    private static IEnumerable<Finding> WrapperFinding(Facts facts, List<Unit> wrappers, MovableSettings s)
    {
        var used = wrappers.Where(w => w.UseCount >= s.MinUses && w.Files >= s.MinFiles).OrderByDescending(w => w.UseCount).ToList();
        if (used.Count == 0)
            yield break;
        var uses = used.SelectMany(w => w.Uses).DistinctBy(r => r.Id).ToList();
        var layers = uses.Select(r => Layer(facts, r.FileId)).Distinct().Count();
        var top = used.Take(s.Members).ToList();
        yield return Finding.Create(facts, "MOV", top.Select(w => w.Def.Id).ToList(), 0.01 * (1 + layers / 20.0),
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
            var lowerFiles = lower.Select(x => x.Ref.FileId).Distinct().Count();
            var allFiles = byIndex.Select(x => x.Ref.FileId).Distinct().Count();
            if (lower.Count == 0 || lower.Count < s.LayerMinUses || lowerFiles < s.LayerMinFiles || lowerFiles * 2 < allFiles)
                continue;
            var lowest = lower.Min(x => x.Index);
            var raw = declared - lowest + Math.Log2(1 + lowerFiles);
            var layerNames = lower.GroupBy(x => Layer(facts, x.Ref.FileId)).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => $"{g.Key}({g.Count()})");
            yield return Finding.Create(facts, LayerCode, new[] { u.Def.Id }, raw / (raw + 20),
                $"{u.Def.Name} is declared in {Layer(facts, u.Def.FileId)} but {lower.Count} of {byIndex.Count} uses ({lowerFiles} of {allFiles} files) are in lower layers: {string.Join(", ", layerNames)}",
                Finding.Counts(("declared", declared), ("lowest", lowest), ("uses", byIndex.Count), ("lowerUses", lower.Count),
                    ("lowerFiles", lowerFiles), ("layers", byIndex.Select(x => x.Index).Distinct().Count()), ("files", u.Files)),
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
    bool CountLaws, bool Stdlib, bool Layer, bool Wrappers, string Overloads, int LayerMinUses, int Members, int BigBody,
    int LayerMinFiles, int TypeLayers, bool Types, bool Constants, string[] Skip, int TwinNodes,
    double VocabRatio, int VocabMinRefs, int VocabNodes, string[] Deprioritize)
{
    public static MovableSettings From(DetectorOptions o) => new(
        o.Int("mov.maxClosure", 3), o.Int("mov.minUses", 2), o.Int("mov.minFiles", 2), o.Int("mov.minBodyLines", 1),
        o.Int("mov.maxFanout", 6), o.Int("mov.countLaws", 0) != 0, o.Int("mov.stdlib", 1) != 0,
        o.Int("mov.layer", 0) != 0, o.Int("mov.wrappers", 0) != 0, o.Text("mov.overloads", "narrow"),
        o.Int("mov.layerMinUses", 3), o.Int("mov.members", 20), o.Int("mov.bigBody", 10),
        o.Int("mov.layerMinFiles", 3), o.Int("mov.typeLayers", 3), o.Int("mov.types", 1) != 0, o.Int("mov.constants", 0) != 0,
        o.Text("mov.skip", "Witness,Fixture,Corpus,Generator").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        o.Int("mov.twinNodes", 8), o.Number("mov.vocabRatio", 3.0), o.Int("mov.vocabMinRefs", 20), o.Int("mov.vocabNodes", 30),
        o.Text("mov.deprioritize", "FrontEnd,V1").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>Whether a file path or library name contains one of the <c>mov.skip</c> substrings.</summary>
    public bool Skips(string? text) => text != null && Skip.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));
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

    /// <summary>1 for a full member, less for one whose signature names a vocabulary type.</summary>
    public double Weight { get; set; } = 1.0;

    public int UseCount => Uses.Count;
    public int Files { get; set; }
    public int Layers { get; set; }
}

/// <summary>A reference with its distinct consumer units; it is uncertain when it also names stdlib definitions
/// (a mixed overload group) or several consumer units (overloads, or same-named fields of different types).
/// <see cref="Direct"/> holds the units whose own definition is a target (not one of their members).</summary>
internal sealed record RefView(ReferenceFact Ref, int[] Units, int External, HashSet<int> Direct)
{
    public bool Uncertain => External > 0 || Units.Length > 1;
}

/// <summary>The dependency and use graph over consumer units, built in one pass over the references.</summary>
internal sealed class MovableGraph
{
    private readonly Facts _facts;
    private readonly DetectorOptions _options;
    private readonly MovableSettings _settings;
    private readonly Dictionary<int, int> _resolved = new();

    public Dictionary<int, Unit> Units { get; }

    private MovableGraph(Facts facts, DetectorOptions options, MovableSettings settings)
    {
        _facts = facts;
        _options = options;
        _settings = settings;
        Units = facts.DefinitionsOfKind(DefKind.Method)
            .Concat(facts.DefinitionsOfKind(DefKind.Type))
            .Concat(facts.DefinitionsOfKind(DefKind.Interface))
            .Where(d => options.IsConsumer(d.Root) && !d.Synthetic && facts.FileOf(d.FileId)?.IsBound == true)
            .ToDictionary(d => d.Id, d => new Unit(d));
    }

    public static MovableGraph Build(Facts facts, DetectorOptions options, MovableSettings s)
    {
        var g = new MovableGraph(facts, options, s);
        var byFrom = new Dictionary<int, List<RefView>>();
        foreach (var r in facts.References)
        {
            if (r.Targets.Count == 0)
                continue;
            var from = g.Resolve(r.Enclosing);
            var targets = new HashSet<int>();
            var direct = new HashSet<int>();
            var external = 0;
            foreach (var t in r.Targets)
            {
                var d = facts.Definition(t);
                if (d == null)
                    continue;
                if (!options.IsConsumer(d.Root))
                    external++;
                else if (g.Resolve(t) is var u && u >= 0 && u != from)
                {
                    targets.Add(u);
                    if (u == t)
                        direct.Add(u);
                }
            }
            if (targets.Count == 0)
                continue;
            var view = new RefView(r, targets.ToArray(), external, direct);
            if (!view.Uncertain)
            {
                if (g.CountsAsUse(r, from))
                    g.Units[view.Units[0]].Uses.Add(r);
            }
            else if (from >= 0 && r.Targets.Count <= s.MaxFanout)
                byFrom.GetOrAdd(from).Add(view);
        }
        foreach (var (from, views) in byFrom)
            g.AddDependencies(g.Units[from], views, s);
        foreach (var u in g.Units.Values)
        {
            u.Files = u.Uses.Select(r => r.FileId).Distinct().Count();
            u.Layers = u.Uses.Select(r => MovableDetector.Layer(facts, r.FileId)).Distinct().Count();
            u.Closure = g.ClosureOf(u.Def.Id, s.MaxClosure);
        }
        g.Vocabulary = g.VocabularyTypes();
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

    /// <summary>A reference counts as a use unless it sits in a law (unless <c>mov.countLaws</c>) or in a witness,
    /// fixture, corpus or generator file or library (<c>mov.skip</c>).</summary>
    private bool CountsAsUse(ReferenceFact r, int from)
    {
        if (!_options.IsConsumer(_facts.RootOf(r.FileId)) || (!_settings.CountLaws && IsLawSite(r, from)))
            return false;
        return !_settings.Skips(_facts.FileOf(r.FileId)?.Path) && !(from >= 0 && _settings.Skips(OwnerName(Units[from].Def)));
    }

    private string? OwnerName(DefinitionFact d) => _facts.Definition(d.Owner)?.Name;

    /// <summary>Whether a definition sits in a skipped file or library.</summary>
    public bool IsSkipped(Unit u) => _settings.Skips(_facts.FileOf(u.Def.FileId)?.Path) || _settings.Skips(OwnerName(u.Def));

    private bool IsLawSite(ReferenceFact r, int from)
        => (_facts.FileOf(r.FileId)?.Path.EndsWith(".laws.plato", StringComparison.Ordinal) ?? false)
           || (from >= 0 && Units[from].Def.Name.StartsWith("Law_", StringComparison.Ordinal));

    private IEnumerable<int> ParamTypeUnits(int methodId)
        => (_facts.SignatureOf(methodId)?.Parameters ?? Array.Empty<ParameterFact>())
            .SelectMany(p => p.Type.ArgIds.Append(p.Type.Id))
            .Where(id => Units.TryGetValue(id, out var u) && u.Def.Kind == DefKind.Type);

    /// <summary>The consumer types a method's signature names: parameters and return, outer type and direct arguments.</summary>
    public IEnumerable<int> SignatureTypes(int methodId)
    {
        var sig = _facts.SignatureOf(methodId);
        if (sig == null)
            return Enumerable.Empty<int>();
        return sig.Parameters.Select(p => p.Type).Append(sig.Returns)
            .SelectMany(t => t.ArgIds.Append(t.Id))
            .Where(id => Units.TryGetValue(id, out var u) && u.Def.Kind == DefKind.Type);
    }

    /// <summary>Stdlib types the consumer names much more often than the stdlib does.</summary>
    private HashSet<int> VocabularyTypes()
    {
        var counts = new Dictionary<int, (int Std, int Consumer)>();
        foreach (var r in _facts.References.Where(r => r.Kind == RefKind.Type && r.Targets.Count == 1))
        {
            var d = _facts.Definition(r.Targets[0]);
            if (d == null || d.Kind != DefKind.Type || !_options.IsStdlib(d.Root) || r.FileId == d.FileId || _facts.FieldsOf(d.Id).Count == 0)
                continue;
            var (std, consumer) = counts.GetValueOrDefault(d.Id);
            counts[d.Id] = _options.IsConsumer(_facts.RootOf(r.FileId)) ? (std, consumer + 1) : (std + 1, consumer);
        }
        return counts.Where(c => c.Value.Consumer >= _settings.VocabMinRefs && c.Value.Consumer >= _settings.VocabRatio * Math.Max(1, c.Value.Std))
            .Select(c => c.Key).ToHashSet();
    }

    public HashSet<int> Vocabulary { get; private set; } = new();

    /// <summary>Every type id a method signature names, outer types and direct arguments, consumer or stdlib.</summary>
    private IEnumerable<int> SignatureTypeIds(int methodId)
    {
        var sig = _facts.SignatureOf(methodId);
        return sig == null ? Enumerable.Empty<int>() : sig.Parameters.Select(p => p.Type).Append(sig.Returns).SelectMany(t => t.ArgIds.Append(t.Id));
    }

    /// <summary>The parameter and return type ids of a method, for telling same-shaped functions apart.</summary>
    public string SignatureKey(int methodId)
    {
        var sig = _facts.SignatureOf(methodId);
        return sig == null ? "" : string.Join(",", sig.Parameters.Select(p => p.Type.Id)) + ">" + sig.Returns.Id;
    }

    private bool NamesNoConsumerType(int id, bool allowVocabulary)
        => !SignatureTypes(id).Any() && (allowVocabulary || !SignatureTypeIds(id).Any(Vocabulary.Contains));

    /// <summary>A method that names no consumer type, and whose closure names none either (vocabulary stdlib types allowed).</summary>
    public bool IsVocabularyTyped(Unit u)
        => u.Def.Kind == DefKind.Method && u.Closure != null && NamesNoConsumerType(u.Def.Id, true)
           && u.Closure.All(id => Units[id].Def.Kind == DefKind.Method && NamesNoConsumerType(id, true));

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
            if (CountsAsUse(v.Ref, Resolve(v.Ref.Enclosing)))
                foreach (var c in v.Units.Where(c => v.Direct.Contains(c) && MeansUnit(c, touched)))
                    Units[c].Uses.Add(v.Ref);
        }
    }

    /// <summary>Whether an uncertain reference can be taken to mean this unit: a type the caller has touched, or a
    /// function the caller's types allow or one over stdlib types only (a stdlib function of that name cannot be
    /// told from it, and it is the one worth reporting). Interfaces never count.</summary>
    private bool MeansUnit(int candidate, HashSet<int> touched) => Units[candidate].Def.Kind switch
    {
        DefKind.Type => touched.Contains(candidate),
        DefKind.Method => ParamTypeUnits(candidate).All(touched.Contains),
        _ => false,
    };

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

    /// <summary>A non-law, non-skipped method with a body or a type, large enough and used at all.</summary>
    public bool IsCandidate(Unit u, MovableSettings s)
        => !IsLaw(u) && !IsSkipped(u) && u.UseCount > 0 && u.Def.Kind switch
        {
            DefKind.Type => true,
            DefKind.Method => u.Def.BodyLines >= s.MinBodyLines && _facts.Definition(u.Def.Owner)?.Kind != DefKind.Interface,
            _ => false,
        };

    /// <summary>Within the closure cap and used enough; a body of <c>mov.bigBody</c> lines or more qualifies with one use.</summary>
    public bool IsMovable(Unit u, MovableSettings s)
        => u.Closure != null && (u.Def.BodyLines >= s.BigBody ? u.UseCount >= 1 : u.UseCount >= s.MinUses && u.Files >= s.MinFiles);

    /// <summary>A method whose signature names no consumer type and whose closure holds only such methods: it needs
    /// nothing of the consumer's vocabulary.</summary>
    public bool IsPure(Unit u)
        => u.Def.Kind == DefKind.Method && u.Closure != null && NamesNoConsumerType(u.Def.Id, false)
           && u.Closure.All(id => Units[id].Def.Kind == DefKind.Method && NamesNoConsumerType(id, false));

    /// <summary>A method whose signature and closure name the consumer type <paramref name="typeId"/> and no other.</summary>
    public bool IsMemberOf(Unit u, int typeId)
        => u.Def.Kind == DefKind.Method && u.Closure != null && SignatureTypes(u.Def.Id).All(t => t == typeId)
           && u.Closure.All(id => id == typeId || (Units[id].Def.Kind == DefKind.Method && SignatureTypes(id).All(t => t == typeId)));

    /// <summary>A plain record of two or more fields, all of stdlib types, used from <c>mov.typeLayers</c> layers or more:
    /// a vector-like type rather than a newtype or a closed sum. It cannot tell a counter record from a point; those
    /// rank far below the pure functions.</summary>
    public bool IsGeneralType(Unit u, MovableSettings s)
    {
        if (u.Def.Kind != DefKind.Type || _facts.TypeHeaderOf(u.Def.Id) is not { IsSum: false } || IsWrapper(u) || u.Layers < s.TypeLayers)
            return false;
        var fields = _facts.FieldsOf(u.Def.Id);
        return fields.Count >= 2 && fields.All(f => !Units.ContainsKey(f.Type.Id) && f.Type.ArgIds.All(a => !Units.ContainsKey(a)));
    }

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

/// <summary>A stdlib function matching a consumer one. <see cref="How"/> says why; <see cref="Exact"/> when the body
/// or the whole signature is the same, not only the name and arity.</summary>
internal sealed record StdlibMatch(DefinitionFact Std, string How, bool Exact);

/// <summary>The stdlib's functions by name and arity, and by body hash, for the "already in the stdlib" check.</summary>
internal sealed class StdlibIndex
{
    private readonly Dictionary<(string Name, int Arity), List<DefinitionFact>> _byName = new();
    private readonly Dictionary<string, List<DefinitionFact>> _byHash = new();
    private readonly Dictionary<int, BodyShape> _shapes;
    private readonly int _floor;

    private StdlibIndex(Dictionary<int, BodyShape> shapes, int floor) => (_shapes, _floor) = (shapes, floor);

    public static StdlibIndex Build(Facts facts, DetectorOptions options, Dictionary<int, BodyShape> shapes, int floor)
    {
        var index = new StdlibIndex(shapes, floor);
        foreach (var d in facts.DefinitionsOfKind(DefKind.Method).Where(d => options.IsStdlib(d.Root) && !d.Synthetic))
        {
            if (facts.SignatureOf(d.Id) is { } sig)
                index._byName.GetOrAdd((d.Name, sig.Parameters.Count)).Add(d);
            if (shapes.TryGetValue(d.Id, out var shape) && shape.Nodes >= floor)
                index._byHash.GetOrAdd(shape.Hash).Add(d);
        }
        return index;
    }

    /// <summary>The stdlib function with the same body, else the same signature types, else the same name and arity.</summary>
    public StdlibMatch? Match(Facts facts, DefinitionFact d)
    {
        if (_shapes.TryGetValue(d.Id, out var shape) && shape.Nodes >= _floor && _byHash.TryGetValue(shape.Hash, out var same))
            return new StdlibMatch(same[0], "same body", true);
        var sig = facts.SignatureOf(d.Id);
        if (sig == null || !_byName.TryGetValue((d.Name, sig.Parameters.Count), out var named))
            return null;
        var exact = named.FirstOrDefault(n => SameTypes(sig, facts.SignatureOf(n.Id)));
        return exact != null ? new StdlibMatch(exact, "same signature", true) : new StdlibMatch(named[0], "same name and arity", false);
    }

    private static bool SameTypes(SignatureFact a, SignatureFact? b)
        => b != null && a.Returns.Id == b.Returns.Id && a.Returns.Id >= 0
           && a.Parameters.Select(p => p.Type.Id).SequenceEqual(b.Parameters.Select(p => p.Type.Id)) && a.Parameters.All(p => p.Type.Id >= 0);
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
