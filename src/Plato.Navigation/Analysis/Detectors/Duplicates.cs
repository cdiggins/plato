// Finds clusters of functions, and of fragments inside functions, whose normalised body shape is equal.
namespace Ara3D.Geometry.Navigation;

/// <summary>Reads the <c>bodyshapes</c> and <c>bodysubtrees</c> tables. A whole-function cluster is a set of
/// at least two methods with the same body hash and at least <c>dup.minNodes</c> nodes; a fragment cluster is
/// a subtree of at least <c>dup.fragmentNodes</c> nodes repeated in at least two different methods, reported
/// only when it is maximal (not inside a larger repeated fragment with the same member methods) and its
/// methods are not already members of a reported whole-function cluster. Score is the nodes saved by keeping
/// one copy, weighted up by the files and layers the copies span; a cluster inside one file is scaled down
/// (same-file copies are often deliberate tables), fragments are scaled down against whole functions, and a
/// copy of a standard-library body scales up. Evidence <c>fragment</c> is 0 for a whole function and 1 for a
/// fragment (a fragment overlapping a larger one in the same functions is its piece and is dropped; copies counted at most twice per function, so a data table's repeated rows do not dominate, and
/// functions without parameters, which are mostly data, are left out of fragments and scaled down as whole
/// functions); <c>sameFile</c> is 1 when every copy is in one file; <c>kindTests</c> is 1 for a cluster of one-parameter Boolean tests over a sum type, scaled to a tenth.
/// Options: <c>dup.minNodes</c> (default 20), <c>dup.fragments</c> (1; 0 reports whole functions only),
/// <c>dup.fragmentNodes</c> (30), <c>dup.laws</c> (0: methods named <c>Law_*</c> are skipped),
/// <c>dup.sameFileWeight</c> (percent, 30), <c>dup.fragmentWeight</c> (percent, 40).
/// Near duplicates (evidence <c>near</c> = 1, <c>dup.near</c> default 1): whole functions with the same loose
/// shape (equal up to a consistent renaming of called functions, types and match cases; see
/// <see cref="BodyShape.LooseHash"/>) but at least two different strict hashes, with at least <c>dup.nearMinNodes</c>
/// nodes (default 40: small near-duplicates are mostly forwarding calls). The score counts the nodes saved
/// beyond the exact clusters (one copy per distinct variant gone), scaled by <c>dup.nearWeight</c> (percent, 60);
/// the message names the substitution (<c>FixedBy->FixedByIndexedCounted</c>) read from the rows' name lists.
/// A cluster of same-named overloads over different parameter types whose bodies are under
/// <c>dup.overloadNodes</c> (default 40) nodes is scaled to a tenth (evidence
/// <c>overloads</c> = 1): the pair exists for its types.</summary>
public sealed class DuplicatesDetector : IDetector
{
    public string Code => "DUP";

    public string Description => "Clusters of functions and of fragments inside functions with equal normalised body shape (candidates to unify)";

    private sealed record Member(DefinitionFact Def, string File, string Layer, int Line, int Nodes, bool Consumer, bool Constant, bool KindTest);

    private sealed record Candidate(BodyShape Shape, Member Member);

    private sealed record Fragment(BodySubtree Row, Member Owner);

    public IEnumerable<Finding> Run(Facts facts, DetectorOptions options)
    {
        var minNodes = Math.Max(1, options.Int("dup.minNodes", 20));
        var fragmentNodes = Math.Max(12, options.Int("dup.fragmentNodes", 30));
        var withFragments = options.Int("dup.fragments", 1) != 0;
        var skip = SkippedPrefixes(options);
        var sameFile = options.Int("dup.sameFileWeight", 30) / 100.0;
        var fragmentWeight = options.Int("dup.fragmentWeight", 40) / 100.0;
        var overloadNodes = options.Int("dup.overloadNodes", 40);

        var shapes = facts.Table<BodyShape>(BodyShapes.ShapeTable);
        if (shapes.Count == 0)
            return Enumerable.Empty<Finding>();

        Member? OwnerOf(int id, int begin, int nodes)
        {
            var def = facts.Definition(id);
            var file = def == null ? null : facts.FileOf(def.FileId);
            if (def == null || file == null || def.Kind != DefKind.Method || def.Synthetic)
                return null;
            if (!options.IsConsumer(def.Root) && !options.IsStdlib(def.Root))
                return null;
            if (skip.Any(p => def.Name.StartsWith(p, StringComparison.Ordinal)))
                return null;
            return new Member(def, file.Path, LayerOf(file.Path), begin > 0 ? begin : def.BeginLine, nodes, options.IsConsumer(def.Root),
                facts.SignatureOf(def.Id) is { Parameters.Count: 0 }, IsKindTest(facts, def.Id));
        }

        var candidates = shapes
            .Where(s => s.Nodes >= minNodes)
            .Select(s => (Shape: s, Member: OwnerOf(s.DefinitionId, s.BeginLine, s.Nodes)))
            .Where(x => x.Member != null)
            .Select(x => new Candidate(x.Shape, x.Member!))
            .ToList();
        var whole = candidates
            .GroupBy(x => x.Shape.Hash)
            .Where(g => g.Count() >= 2 && g.Any(x => x.Member.Consumer))
            .Select(g => g.Select(x => x.Member).ToList())
            .ToList();

        var findings = whole.Select(c => WholeFinding(facts, c, sameFile, overloadNodes)).ToList();
        if (options.Int("dup.near", 1) != 0)
            findings.AddRange(NearFindings(facts, candidates, Math.Max(minNodes, options.Int("dup.nearMinNodes", 40)),
                options.Int("dup.nearWeight", 60) / 100.0, sameFile, overloadNodes));
        if (withFragments)
        {
            var clustered = whole.SelectMany(c => c.Select(m => m.Def.Id)).ToHashSet();
            findings.AddRange(FragmentFindings(facts, options, skip, clustered, fragmentNodes, sameFile, fragmentWeight));
        }
        return findings.OrderByDescending(f => f.Score).ThenBy(f => f.Key, StringComparer.Ordinal).ToList();
    }

    private static Finding WholeFinding(Facts facts, List<Member> group, double sameFileWeight, int overloadNodes)
    {
        var ordered = group.OrderBy(m => m.File, StringComparer.Ordinal).ThenBy(m => m.Line).ToList();
        var nodes = ordered.Max(m => m.Nodes);
        var lines = ordered.Max(m => Math.Max(1, (facts.Definition(m.Def.Id)?.EndLine ?? m.Line) - m.Line + 1));
        var (files, layers) = Spread(ordered);
        var kindTests = ordered.All(m => m.KindTest);
        var overloads = IsTypeOverloadPair(facts, ordered, overloadNodes);
        var score = Score((ordered.Count - 1) * nodes, files, layers, ordered.Any(m => !m.Consumer), sameFileWeight)
            * (ordered.All(m => m.Constant) ? 0.3 : 1) * (kindTests ? 0.1 : 1) * (overloads ? 0.1 : 1);
        var names = Names(ordered);
        var where = files == 1 ? "all in one file" : $"{files} files, {layers} layer{(layers == 1 ? "" : "s")}";
        var std = ordered.Count(m => !m.Consumer);
        var message = $"{ordered.Count} functions have the same body ({nodes} nodes, ~{lines} lines; {where}): {names}"
            + (std > 0 ? $"; {std} in stdlib" : "");
        return Finding.Create(facts, "DUP", ordered.Select(m => m.Def.Id).ToList(), score, message,
            Finding.Counts(("fragment", 0), ("near", 0), ("members", ordered.Count), ("nodes", nodes), ("saved", (ordered.Count - 1) * nodes),
                ("files", files), ("layers", layers), ("sameFile", files == 1 ? 1 : 0), ("stdlibMembers", std), ("kindTests", kindTests ? 1 : 0), ("overloads", overloads ? 1 : 0)),
            ordered.Take(10).Select(m => Site(facts, m, m.Line)).OfType<FindingSite>());
    }

    /// <summary>Same-named overloads, each over its own parameter types, with a small body (a stdlib member with the
    /// same parameter types would not be an overload pair: it can simply be called).</summary>
    private static bool IsTypeOverloadPair(Facts facts, List<Member> members, int smallNodes)
    {
        if (members.Max(m => m.Nodes) >= smallNodes
            || members.Select(m => m.Def.Name).Distinct().Count() != 1)
            return false;
        var types = members.Select(m => facts.SignatureOf(m.Def.Id) is { } sig ? string.Join(",", sig.Parameters.Select(p => p.Type.Text)) : "?")
            .ToList();
        return types.Distinct().Count() == types.Count;
    }

    /// <summary>Clusters of functions with equal loose hash and more than one strict hash.</summary>
    private static IEnumerable<Finding> NearFindings(Facts facts, List<Candidate> candidates, int floor, double weight, double sameFileWeight, int overloadNodes)
    {
        foreach (var group in candidates.Where(c => c.Shape.Nodes >= floor && c.Shape.LooseHash.Length > 0)
                     .GroupBy(c => c.Shape.LooseHash))
        {
            var variants = group.GroupBy(c => c.Shape.Hash).ToList();
            if (variants.Count < 2 || group.Count() < 2 || group.All(c => !c.Member.Consumer))
                continue;
            var ordered = group.OrderBy(c => c.Member.File, StringComparer.Ordinal).ThenBy(c => c.Member.Line).ToList();
            var members = ordered.Select(c => c.Member).ToList();
            var nodes = ordered[0].Shape.Nodes;
            var lines = members.Max(m => Math.Max(1, (facts.Definition(m.Def.Id)?.EndLine ?? m.Line) - m.Line + 1));
            var (files, layers) = Spread(members);
            var saved = (variants.Count - 1) * nodes;
            var std = members.Count(m => !m.Consumer);
            var overloads = IsTypeOverloadPair(facts, members, overloadNodes);
            var score = Score(saved, files, layers, std > 0, sameFileWeight) * weight
                * (members.All(m => m.Constant) ? 0.3 : 1) * (overloads ? 0.1 : 1);
            var where = files == 1 ? "all in one file" : $"{files} files, {layers} layer{(layers == 1 ? "" : "s")}";
            var exact = variants.Where(v => v.Count() >= 2).Sum(v => v.Count());
            var message = $"{members.Count} functions have the same shape up to renamed {Differing(ordered)} ({nodes} nodes, ~{lines} lines; {where}): {Names(members)}"
                + (exact > 0 ? $"; {exact} of them exact copies" : "") + (std > 0 ? $"; {std} in stdlib" : "");
            var names = members.Select(m => facts.QualifiedName(m.Def.Id)).ToList();
            yield return new Finding("DUP", Finding.KeyOf("DUP", names.Append("near")), members.Select(m => m.Def.Id).ToList(), names, score,
                Finding.Counts(("fragment", 0), ("near", 1), ("members", members.Count), ("variants", variants.Count), ("nodes", nodes),
                    ("saved", saved), ("files", files), ("layers", layers), ("sameFile", files == 1 ? 1 : 0), ("stdlibMembers", std),
                    ("kindTests", 0), ("overloads", overloads ? 1 : 0)).ToDictionary(p => p.Key, p => p.Value),
                members.Take(10).Select(m => Site(facts, m, m.Line)).OfType<FindingSite>().ToList(), message);
        }
    }

    /// <summary>What differs between the variants of a loose cluster, read position by position from the
    /// first-occurrence name lists (equal loose hashes number the names alike): <c>FixedBy->FixedByIndexedCounted</c>.</summary>
    private static string Differing(List<Candidate> ordered)
    {
        var parts = new List<string>();
        foreach (var (label, pick) in new (string, Func<BodyShape, IReadOnlyList<string>?>)[]
                 { ("calls", s => s.Callees), ("types", s => s.Types) })
        {
            var lists = ordered.Select(c => pick(c.Shape) ?? Array.Empty<string>()).ToList();
            var width = lists.Min(l => l.Count);
            var diffs = Enumerable.Range(0, width).Select(i => lists.Select(l => l[i]).Distinct().ToList())
                .Where(d => d.Count > 1).Select(d => string.Join("->", d.Take(3)) + (d.Count > 3 ? "->..." : "")).ToList();
            if (diffs.Count > 0)
                parts.Add($"{label} {string.Join(", ", diffs.Take(4))}" + (diffs.Count > 4 ? $" (+{diffs.Count - 4})" : ""));
        }
        return parts.Count > 0 ? string.Join("; ", parts) : "case names";
    }

    private static IEnumerable<Finding> FragmentFindings(Facts facts, DetectorOptions options, string[] skip, HashSet<int> clustered,
        int floor, double sameFileWeight, double weight)
    {
        var rows = new List<Fragment>();
        var members = new Dictionary<int, Member?>();
        foreach (var row in facts.Table<BodySubtree>(BodyShapes.SubtreeTable))
        {
            if (row.Nodes < floor || clustered.Contains(row.DefinitionId))
                continue;
            if (!members.TryGetValue(row.DefinitionId, out var member))
            {
                var def = facts.Definition(row.DefinitionId);
                var file = def == null ? null : facts.FileOf(def.FileId);
                member = def == null || file == null || def.Kind != DefKind.Method || def.Synthetic
                         || (!options.IsConsumer(def.Root) && !options.IsStdlib(def.Root))
                         || skip.Any(p => def.Name.StartsWith(p, StringComparison.Ordinal))
                    ? null
                    : new Member(def, file.Path, LayerOf(file.Path), def.BeginLine, 0, options.IsConsumer(def.Root),
                        facts.SignatureOf(def.Id) is { Parameters.Count: 0 }, false);
                members[row.DefinitionId] = member;
            }
            if (member is { Constant: false })
                rows.Add(new Fragment(row, member));
        }

        var repeated = rows.GroupBy(r => r.Row.Hash)
            .Where(g => g.Select(r => r.Row.DefinitionId).Distinct().Count() >= 2 && g.Any(r => r.Owner.Consumer))
            .ToDictionary(g => g.Key, g => g.ToList());
        var defSets = repeated.ToDictionary(p => p.Key,
            p => p.Value.Select(r => r.Row.DefinitionId).ToHashSet());
        var inDef = repeated.Values.SelectMany(v => v).GroupBy(r => r.Row.DefinitionId)
            .ToDictionary(g => g.Key, g => g.ToList());

        bool Contains(BodySubtree outer, BodySubtree inner)
            => outer.Nodes > inner.Nodes && outer.Ordinal < inner.Ordinal
               && outer.BeginLine <= inner.BeginLine && inner.EndLine <= outer.EndLine;

        bool Maximal(string hash)
        {
            HashSet<string>? common = null;
            foreach (var r in repeated[hash])
            {
                var around = inDef[r.Row.DefinitionId].Where(o => o.Row.Hash != hash && Contains(o.Row, r.Row))
                    .Select(o => o.Row.Hash).ToHashSet();
                if (common == null) common = around; else common.IntersectWith(around);
                if (common.Count == 0) return true;
            }
            return common == null || !common.Any(g => defSets[g].SetEquals(defSets[hash]));
        }

        var taken = new Dictionary<string, List<(int Def, int Begin, int End)>>();
        foreach (var (hash, list) in repeated.OrderByDescending(p => p.Value[0].Row.Nodes).ThenBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!Maximal(hash))
                continue;
            // Fragments of the same functions that overlap an already reported, larger one are its pieces.
            var setKey = string.Join(",", defSets[hash].Order());
            var spans = taken.TryGetValue(setKey, out var t) ? t : taken[setKey] = new();
            if (list.Any(r => spans.Any(x => x.Def == r.Row.DefinitionId && x.Begin <= r.Row.EndLine && r.Row.BeginLine <= x.End)))
                continue;
            spans.AddRange(list.Select(r => (r.Row.DefinitionId, r.Row.BeginLine, r.Row.EndLine)));
            var ordered = list.OrderBy(r => r.Owner.File, StringComparer.Ordinal).ThenBy(r => r.Row.BeginLine).ToList();
            var nodes = ordered[0].Row.Nodes;
            var lines = ordered.Max(r => r.Row.EndLine - r.Row.BeginLine + 1);
            var (files, layers) = Spread(ordered.Select(r => r.Owner).ToList());
            var defs = ordered.Select(r => r.Owner).DistinctBy(m => m.Def.Id).ToList();
            var saved = (Math.Min(ordered.Count, 2 * defs.Count) - 1) * nodes;
            var score = Score(saved, files, layers, false, sameFileWeight) * weight;
            var where = files == 1 ? "all in one file" : $"{files} files, {layers} layer{(layers == 1 ? "" : "s")}";
            var message = $"a {nodes}-node fragment (~{lines} lines) is repeated {ordered.Count} times in {defs.Count} functions ({where}): {Names(defs)}";
            var subjects = defs.Select(m => m.Def.Id).ToList();
            var names = subjects.Select(facts.QualifiedName).ToList();
            yield return new Finding("DUP", Finding.KeyOf("DUP", names.Append("fragment:" + hash)), subjects, names, score,
                Finding.Counts(("fragment", 1), ("near", 0), ("members", defs.Count), ("occurrences", ordered.Count), ("nodes", nodes),
                    ("saved", saved), ("files", files), ("layers", layers), ("sameFile", files == 1 ? 1 : 0), ("stdlibMembers", 0), ("kindTests", 0))
                    .ToDictionary(p => p.Key, p => p.Value),
                ordered.Take(10).Select(r => Site(facts, r.Owner, r.Row.BeginLine)).OfType<FindingSite>().ToList(),
                message);
        }
    }

    /// <summary>Name prefixes of methods that are tests or generated data: <c>dup.skip</c>, default
    /// <c>Law_,Witness_</c>; the older switch <c>dup.laws=1</c> keeps <c>Law_</c> methods.</summary>
    private static string[] SkippedPrefixes(DetectorOptions options)
    {
        var keepLaws = options.Int("dup.laws", 0) != 0;
        return options.Text("dup.skip", "Law_,Witness_")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => !(keepLaws && p == "Law_")).ToArray();
    }

    /// <summary>A one-parameter Boolean function over a sum type: such tests (<c>IsLineCase</c>, <c>IsCircleCase</c>)
    /// share a match skeleton whose hash ignores which arm answers true, so equal hashes there are not copies.</summary>
    private static bool IsKindTest(Facts facts, int methodId)
        => facts.SignatureOf(methodId) is { Parameters.Count: 1 } sig
           && sig.Returns.Text == "Boolean"
           && facts.TypeHeaderOf(sig.Parameters[0].Type.Id) is { IsSum: true };

    private static double Score(int saved, int files, int layers, bool stdlib, double sameFileWeight)
    {
        var spread = 1 + 0.5 * Math.Log(files) + 0.5 * Math.Log(layers);
        return saved * spread * (files == 1 ? sameFileWeight : 1) * (stdlib ? 1.5 : 1);
    }

    private static (int Files, int Layers) Spread(IReadOnlyList<Member> members)
        => (members.Select(m => m.File).Distinct().Count(), members.Select(m => m.Layer).Distinct().Count());

    private static string Names(IReadOnlyList<Member> ordered)
        => string.Join(", ", ordered.Take(6).Select(m => m.Def.Name)) + (ordered.Count > 6 ? $" (+{ordered.Count - 6})" : "");

    private static FindingSite? Site(Facts facts, Member m, int line)
        => facts.SiteOf(m.Def.Id) is { } s ? s with { Line = line } : null;

    private static string LayerOf(string path) => path.Contains('/') ? path[..path.IndexOf('/')] : "";
}
