// Finds families of functions whose names differ by a type-name part or a small affix, judged by their bodies.
using System.Text.RegularExpressions;

namespace Ara3D.Geometry.Navigation;

/// <summary>Two kinds of family among the consumer's methods, both confirmed by body shapes. <b>Type family</b>
/// (kind 1): names equal but for one or two camel-case words (<c>IsDecidedNumber</c>, <c>IsDecidedAngle</c>) whose
/// signatures are identical once the type spelled by the varying part is abstracted, split by
/// <see cref="BodyShape.LooseHash"/>: only members whose bodies are the same up to consistently renamed callees and
/// types stay together. A sub-family whose members all share the exact hash is a DUP finding and is skipped.
/// <b>Affix pair</b> (kind 2): a base <c>X</c> and a variant <c>XIn</c>/<c>XGiven</c> with extra parameters. Three
/// situations: a <i>wrapper</i> (one side is small, or one calls the other: a delegation ladder, which is how code
/// should be shared, so not a finding), a <i>parallel copy</i> (both substantial, similar size, neither calls the
/// other, and their callees correspond: the real duplication, reported; pairs with the same affix in the same two
/// files form one finding), and a <i>different algorithm</i> (sizes or callees differ: dropped).
/// Options: <c>fam.minMembers</c> (3), <c>fam.minMembersLarge</c> (2, for members of at least <c>fam.largeNodes</c> = 40 nodes),
/// <c>fam.minTypeNodes</c> (8: smaller type-family bodies are skipped), <c>fam.maxSpan</c> (2 words), <c>fam.maxExtra</c> (2 parameters),
/// <c>fam.includeDup</c> (0), <c>fam.dupNodes</c> (20: DUP's own floor; exact twins below it stay here), <c>fam.minNodes</c> (20: both sides of an affix pair), <c>fam.sizeRatio</c> (0.5), <c>fam.calleeShare</c> (0.5),
/// <c>fam.minShared</c> (3: callees both share, when none is a parallel renaming), <c>fam.ladders</c> (0: report wrapper ladders, low),
/// <c>fam.wrapperNodes</c> (15), <c>fam.skipPrefixes</c> ("Law_,Witness,Check_"), <c>fam.skipFiles</c> ("Witness,Fixture"),
/// <c>fam.lawFunctions</c> (0; 1 keeps the prefix-skipped functions), <c>fam.lawsFiles</c> (1: helpers in *.laws.plato count),
/// <c>fam.sumCoverage</c> (0.75: share of members naming cases of one sum that drops a type family).</summary>
public sealed class FamiliesDetector : IDetector
{
    public string Code => "FAM";

    public string Description => "Families judged by body shape: type-substitution families and affix variants kept as parallel copies";

    private sealed record M(DefinitionFact Def, SignatureFact Sig, BodyShape Shape, string[] Words, string Layer, string File);

    private sealed record Candidate(string Family, int Kind, List<M> Members, List<string> Labels, List<string> TypeHits, string Shape,
        int Variants, int SharedCallees, int ParallelCallees, int OtherNodes, double Weight, bool Ladder, double Share = 0, int LooseEqual = 0);

    private sealed record Pair(M Base, M Variant, string Label, string Family, int Shared, int Parallel, bool LooseEqual, double Share, bool Ladder);

    private sealed record AffixSettings(int MinNodes, double SizeRatio, double CalleeShare, int MinShared, int WrapperNodes, bool Ladders);

    private static readonly Regex WordBreak = new(@"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])|_", RegexOptions.Compiled);
    private static readonly Regex Ident = new(@"\$?[A-Za-z_]\w*", RegexOptions.Compiled);

    public IEnumerable<Finding> Run(Facts facts, DetectorOptions options)
    {
        var shapes = facts.Table<BodyShape>(BodyShapes.ShapeTable).ToDictionary(s => s.DefinitionId);
        if (shapes.Count == 0)
            return Enumerable.Empty<Finding>();

        var minMembers = Math.Max(2, options.Int("fam.minMembers", 3));
        var minLarge = Math.Max(2, options.Int("fam.minMembersLarge", 2));
        var largeNodes = options.Int("fam.largeNodes", 40);
        var minTypeNodes = options.Int("fam.minTypeNodes", 8);
        var maxSpan = Math.Max(1, options.Int("fam.maxSpan", 2));
        var maxExtra = Math.Max(1, options.Int("fam.maxExtra", 2));
        var dupNodes = options.Int("fam.dupNodes", 20);
        var includeDup = options.Int("fam.includeDup", 0) != 0;
        var lawFunctions = options.Int("fam.lawFunctions", 0) != 0;
        var lawsFiles = options.Int("fam.lawsFiles", 1) != 0;
        var coverage = options.Number("fam.sumCoverage", 0.75);
        var skipPrefixes = Split(options.Text("fam.skipPrefixes", "Law_,Witness,Check_"));
        var skipFiles = Split(options.Text("fam.skipFiles", "Witness,Fixture"));
        var affix = new AffixSettings(options.Int("fam.minNodes", 20), options.Number("fam.sizeRatio", 0.5),
            options.Number("fam.calleeShare", 0.5), options.Int("fam.minShared", 3), options.Int("fam.wrapperNodes", 15),
            options.Int("fam.ladders", 0) != 0);

        var methods = facts.DefinitionsOfKind(DefKind.Method)
            .Where(d => !d.Synthetic && options.IsConsumer(d.Root) && shapes.ContainsKey(d.Id)
                && (lawFunctions || !skipPrefixes.Any(p => d.Name.StartsWith(p, StringComparison.Ordinal))))
            .Select(d => (Def: d, Sig: facts.SignatureOf(d.Id), File: facts.FileOf(d.FileId)))
            .Where(x => x.Sig != null && x.File != null)
            .Where(x => lawsFiles || !x.File!.Path.EndsWith(".laws.plato", StringComparison.Ordinal))
            .Where(x => !skipFiles.Any(f => x.File!.Path.Contains(f, StringComparison.Ordinal)))
            .Select(x => new M(x.Def, x.Sig!, shapes[x.Def.Id], Words(x.Def.Name), x.File!.Path.Split('/')[0], x.File.Path))
            .Where(m => m.Words.Length >= 1)
            .ToList();

        var sums = facts.Types.Where(t => t.IsSum)
            .Select(t => facts.CasesOf(t.DefinitionId).Select(c => Stem(c.Name)).ToHashSet())
            .Where(s => s.Count > 0).ToList();

        var typeCandidates = TypeFamilies(methods, maxSpan)
            .Where(c => !ClosedSum(c, sums, coverage))
            .SelectMany(c => SplitByBody(c, minMembers, minLarge, largeNodes, minTypeNodes, dupNodes, includeDup))
            .Select(c => (Candidate: c, Score: Score(c)))
            .OrderByDescending(x => x.Score).ToList();

        var taken = new HashSet<int>();
        var result = new List<Finding>();
        foreach (var (c, score) in typeCandidates)
        {
            var ids = c.Members.Select(m => m.Def.Id).Distinct().ToList();
            if (ids.Count(taken.Contains) * 2 > ids.Count) continue;
            ids.ForEach(i => taken.Add(i));
            result.Add(ToFinding(facts, c, score));
        }
        result.AddRange(AffixFamilies(methods, maxSpan, maxExtra, affix).Select(c => ToFinding(facts, c, Score(c))));
        return result.OrderByDescending(f => f.Score).ThenBy(f => f.Key, StringComparer.Ordinal).ToList();
    }

    private static IEnumerable<Candidate> TypeFamilies(List<M> methods, int maxSpan)
    {
        var groups = new Dictionary<string, List<(M Member, string Label, List<string> Hits, string Shape)>>();
        foreach (var m in methods)
            for (var len = 1; len <= maxSpan; len++)
                for (var start = 0; start + len <= m.Words.Length; start++)
                {
                    if (m.Words.Length == len) continue;
                    var span = m.Words[start..(start + len)];
                    var (shape, hits) = Abstract(m.Sig, span);
                    if (hits.Count == 0) continue;
                    var key = $"{string.Concat(m.Words[..start])}*{string.Concat(m.Words[(start + len)..])}/{shape}";
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new();
                    list.Add((m, string.Concat(span), hits, shape));
                }

        foreach (var (key, list) in groups)
        {
            var distinct = list.Select(x => x.Label).Distinct().Count();
            if (distinct < 2) continue;
            yield return new Candidate(key[..key.IndexOf('/')], 1, list.Select(x => x.Member).ToList(),
                list.Select(x => x.Label).ToList(), list.SelectMany(x => x.Hits).ToList(), list[0].Shape, distinct, 0, 0, 0, 1, false);
        }
    }

    /// <summary>A name family is evidence of duplication only where the bodies say so: members are grouped by
    /// loose hash, and each group of enough different types is a family of its own. Groups whose members are
    /// exact-hash twins are DUP's.</summary>
    private static IEnumerable<Candidate> SplitByBody(Candidate c, int minMembers, int minLarge, int largeNodes, int minNodes, int dupNodes, bool includeDup)
    {
        var rows = c.Members.Select((m, i) => (Member: m, Label: c.Labels[i])).Where(x => x.Member.Shape.LooseHash.Length > 0).ToList();
        foreach (var g in rows.GroupBy(x => x.Member.Shape.LooseHash))
        {
            var members = g.Select(x => x.Member).DistinctBy(m => m.Def.Id).ToList();
            var nodes = (int)members.Average(m => m.Shape.Nodes);
            var different = members.Select(m => string.Join(",", m.Sig.Parameters.Select(p => p.Type.Text))).Distinct().Count();
            if (nodes < minNodes || different < (nodes >= largeNodes ? minLarge : minMembers)) continue;
            // members named alike (overloads) are told apart by their first parameter's type
            var labels = g.Select(x => x.Label).Distinct().Count() >= different
                ? g.Select(x => x.Label).Distinct().ToList()
                : members.Select(m => m.Sig.Parameters.Count > 0 ? m.Sig.Parameters[0].Type.Text : m.Def.Name).Distinct().ToList();
            var duplicate = nodes >= dupNodes && members.Select(m => m.Shape.Hash).Distinct().Count() == 1;
            if (duplicate && !includeDup) continue;
            yield return c with { Members = members, Labels = labels, Variants = different, Weight = duplicate ? 0.3 : 1 };
        }
    }

    private static IEnumerable<Candidate> AffixFamilies(List<M> methods, int maxSpan, int maxExtra, AffixSettings s)
    {
        var byName = methods.ToLookup(m => string.Concat(m.Words), StringComparer.Ordinal);
        var pairs = new List<Pair>();
        foreach (var v in methods)
            for (var k = 1; k <= maxSpan && k < v.Words.Length; k++)
                foreach (var (baseWords, label) in new[]
                         {
                             (v.Words[..^k], string.Concat(v.Words[^k..])),
                             (v.Words[k..], string.Concat(v.Words[..k])),
                         })
                    foreach (var b in byName[string.Concat(baseWords)].Where(b => b.Def.Name != v.Def.Name && Extends(b.Sig, v.Sig, maxExtra)))
                        if (Judge(b, v, label, string.Concat(baseWords), s) is { } pair)
                            pairs.Add(pair);

        foreach (var g in pairs.GroupBy(p => (p.Ladder, p.Label, BaseFile: p.Base.File, VariantFile: p.Variant.File)))
        {
            var list = g.DistinctBy(p => (p.Base.Def.Id, p.Variant.Def.Id)).ToList();
            var members = list.SelectMany(p => new[] { p.Base, p.Variant }).DistinctBy(m => m.Def.Id).ToList();
            var family = list.Count == 1 ? list[0].Family : $"{g.Key.Label} variants";
            yield return new Candidate(family, 2, members, list.Select(_ => g.Key.Label).ToList(), new List<string>(), "", list.Count,
                list.Sum(p => p.Shared), list.Sum(p => p.Parallel), list.Sum(p => Math.Min(p.Base.Shape.Nodes, p.Variant.Shape.Nodes)),
                g.Key.Ladder ? 0.05 : 1, g.Key.Ladder, list.Average(p => p.Share), list.Count(p => p.LooseEqual));
        }
    }

    /// <summary>The callee names of a shape; facts written before callees were recorded have none.</summary>
    private static IReadOnlyList<string> CalleesOf(M m) => m.Shape.Callees ?? Array.Empty<string>();

    /// <summary>Classifies one base and variant: null when they are a different algorithm (or too small to matter),
    /// a ladder when one delegates to the other, a parallel copy otherwise.</summary>
    private static Pair? Judge(M b, M v, string label, string family, AffixSettings s)
    {
        var (small, large) = b.Shape.Nodes <= v.Shape.Nodes ? (b, v) : (v, b);
        var calls = CalleesOf(b).Contains(v.Def.Name) || CalleesOf(v).Contains(b.Def.Name);
        if (calls || small.Shape.Nodes <= s.WrapperNodes && CalleesOf(small).Contains(large.Def.Name))
            return s.Ladders ? new Pair(b, v, label, family, 0, 0, false, 0, true) : null;
        if (small.Shape.Nodes < s.MinNodes || (double)small.Shape.Nodes / large.Shape.Nodes < s.SizeRatio) return null;

        var bc = CalleesOf(b).Where(c => c != b.Def.Name).ToList();
        var vc = CalleesOf(v).Where(c => c != v.Def.Name).ToList();
        var shared = vc.Count(bc.Contains);
        var parallelV = vc.Count(c => !bc.Contains(c) && bc.Any(x => Related(x, c)));
        var parallelB = bc.Count(c => !vc.Contains(c) && vc.Any(x => Related(x, c)));
        var share = Math.Min((shared + parallelV) / Math.Max(1.0, vc.Count), (shared + parallelB) / Math.Max(1.0, bc.Count));
        var looseEqual = b.Shape.LooseHash.Length > 0 && b.Shape.LooseHash == v.Shape.LooseHash;
        var corresponds = share >= s.CalleeShare && (parallelV > 0 || shared >= s.MinShared);
        return looseEqual || corresponds ? new Pair(b, v, label, family, shared, parallelV, looseEqual, share, false) : null;
    }

    /// <summary>Two called names where one is the other plus an affix of whole words.</summary>
    private static bool Related(string a, string b)
    {
        if (a == b) return false;
        var (shortName, longName) = a.Length <= b.Length ? (a, b) : (b, a);
        if (shortName.Length < 3) return false;
        var rest = longName.StartsWith(shortName, StringComparison.Ordinal) ? longName[shortName.Length..]
            : longName.EndsWith(shortName, StringComparison.Ordinal) ? longName[..^shortName.Length] : null;
        return rest is { Length: > 0 } && char.IsUpper(rest[0]) && Words(rest).Length <= 3;
    }

    /// <summary>True when <paramref name="variant"/> is <paramref name="basis"/> with one to
    /// <paramref name="maxExtra"/> extra parameters: the base's types form a subsequence of the variant's, same return.</summary>
    private static bool Extends(SignatureFact basis, SignatureFact variant, int maxExtra)
    {
        var extra = variant.Parameters.Count - basis.Parameters.Count;
        if (basis.Parameters.Count == 0 || extra < 1 || extra > maxExtra || !ReturnsExtend(basis.Returns.Text, variant.Returns.Text)) return false;
        var i = 0;
        foreach (var p in variant.Parameters)
            if (i < basis.Parameters.Count && basis.Parameters[i].Type.Text == p.Type.Text) i++;
        return i == basis.Parameters.Count;
    }

    /// <summary>Same return, or the variant wraps the base's (<c>Fixability</c> and <c>Counted&lt;Fixability&gt;</c>).</summary>
    private static bool ReturnsExtend(string basis, string variant)
        => basis == variant || Ident.Matches(variant).Any(m => m.Value == basis) && variant.Contains('<');

    private static (string Shape, List<string> Hits) Abstract(SignatureFact sig, string[] span)
    {
        var hits = new List<string>();
        string Replace(string text) => Ident.Replace(text, m =>
        {
            if (m.Value.StartsWith('$') || !Corresponds(m.Value, span)) return m.Value;
            hits.Add(m.Value);
            return "#";
        });
        var parameters = string.Join(",", sig.Parameters.Select(p => Replace(p.Type.Text)));
        var inParameters = hits.Count;
        var shape = parameters + "->" + Replace(sig.Returns.Text);
        return (shape, inParameters == 0 ? new List<string>() : hits);
    }

    private static bool Corresponds(string ident, string[] span)
        => new[] { string.Concat(span), span[^1] }.Distinct().Any(c =>
        {
            var n = CommonPrefix(ident, c);
            return n >= 3 && n >= 0.6 * Math.Min(ident.Length, c.Length);
        });

    private static int CommonPrefix(string a, string b)
    {
        var n = 0;
        while (n < a.Length && n < b.Length && char.ToLowerInvariant(a[n]) == char.ToLowerInvariant(b[n])) n++;
        return n;
    }

    /// <summary>True when most members are named, or typed, after the cases of one sum type: that is the
    /// one-function-per-case dispatch the library's design asks for, not a reuse candidate.</summary>
    private static bool ClosedSum(Candidate c, List<HashSet<string>> sums, double coverage)
        => sums.Any(s =>
        {
            var viaName = c.Labels.Count(l => s.Contains(Stem(l)));
            var viaType = c.TypeHits.Count(h => s.Contains(Stem(h)));
            var best = Math.Max(viaName, viaType);
            return best >= 2 && best >= coverage * Math.Max(c.Labels.Count, 1);
        });

    private static string Stem(string s)
    {
        var l = s.ToLowerInvariant();
        return l.EndsWith("ies", StringComparison.Ordinal) ? l[..^3] + "y" : l.EndsWith('s') ? l[..^1] : l;
    }

    private static double Score(Candidate c)
    {
        var layers = c.Members.Select(m => m.Layer).Distinct().Count();
        var files = c.Members.Select(m => m.File).Distinct().Count();
        var spread = 1 + 0.3 * (layers - 1) + 0.1 * (files - 1);
        if (c.Kind == 1)
        {
            var nodes = c.Members.Sum(m => m.Shape.Nodes);
            return c.Weight * Math.Log(1 + c.Members.Count) * Math.Log(2 + nodes) * spread;
        }
        var correspondence = 1 + (double)(c.ParallelCallees + c.SharedCallees) / Math.Max(1, c.Variants * 8);
        return c.Weight * Math.Log(2 + c.OtherNodes) * Math.Log(1 + c.Variants) * Math.Min(2, correspondence) * (0.5 + c.Share + (c.LooseEqual > 0 ? 0.5 : 0)) * 2 * spread;
    }

    private static Finding ToFinding(Facts facts, Candidate c, double score)
    {
        var labels = c.Labels.Distinct().ToList();
        var shown = string.Join(", ", labels.Take(6)) + (labels.Count > 6 ? $", +{labels.Count - 6}" : "");
        var nodes = c.Members.Sum(m => m.Shape.Nodes);
        var ids = c.Members.Select(m => m.Def.Id).Distinct().ToList();
        string Message()
        {
            if (c.Kind == 1)
                return $"{c.Family.Replace("*", "{" + shown + "}")}: {c.Members.Count} functions with one signature shape ({c.Shape.Replace("#", "T")}) and the same body up to the type ({nodes} nodes)";
            var fileCount = c.Members.Select(m => m.File).Distinct().Count();
            if (c.Ladder)
                return $"{c.Family}: ladder of {c.Members.Count} levels delegating to each other ({nodes} nodes in {fileCount} file{(fileCount == 1 ? "" : "s")})";
            var names = string.Join(", ", c.Members.Select(m => m.Def.Name).Distinct().Take(8));
            return $"{c.Variants} parallel cop{(c.Variants == 1 ? "y" : "ies")} ({c.Family}; {c.OtherNodes} nodes, {c.ParallelCallees + c.SharedCallees} corresponding callees, neither calls the other): {names}";
        }
        return Finding.Create(facts, "FAM", ids, score, Message(),
            Finding.Counts(("members", ids.Count), ("variants", c.Variants), ("kind", c.Kind),
                ("files", c.Members.Select(m => m.File).Distinct().Count()),
                ("layers", c.Members.Select(m => m.Layer).Distinct().Count()), ("nodes", nodes),
                ("otherNodes", c.OtherNodes), ("sharedCallees", c.SharedCallees), ("parallelCallees", c.ParallelCallees),
                ("sharePct", (int)Math.Round(100 * c.Share)), ("looseEqual", c.LooseEqual), ("alsoDup", c.Weight < 1 && c.Kind == 1 ? 1 : 0), ("ladder", c.Ladder ? 1 : 0)),
            c.Members.Take(10).Select(m => facts.SiteOf(m.Def.Id)).OfType<FindingSite>());
    }

    private static string[] Split(string list)
        => list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string[] Words(string name) => WordBreak.Split(name).Where(w => w.Length > 0).ToArray();
}
