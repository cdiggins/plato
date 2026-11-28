// Finds families of functions whose names differ by a type-name part or a small affix and whose signatures line up.
using System.Text.RegularExpressions;

namespace Ara3D.Geometry.Navigation;

/// <summary>Two kinds of family among the consumer's methods. <b>Type family</b>: names equal but for one or
/// two camel-case words (<c>SameIntegers</c>, <c>SameTriangles</c>) whose signatures are identical once the
/// type spelled by the varying part is abstracted. <b>Affix family</b>: a base name and variants that add
/// one or two words (<c>X</c>, <c>XIn</c>, <c>XGiven</c>) with one or two extra parameters and the same
/// return type. Closed-sum dispatch (the varying part or type is a case of one sum type) is dropped.
/// Options: <c>fam.minMembers</c> (default 3), <c>fam.maxSpan</c> (2 words), <c>fam.maxExtra</c> (2 parameters),
/// <c>fam.lawFunctions</c> (0: functions named Law_* or Witness* are skipped), <c>fam.lawsFiles</c> (1: helpers in
/// *.laws.plato count), <c>fam.sumCoverage</c> (0.75: share of members naming cases of one sum that drops a family).</summary>
public sealed class FamiliesDetector : IDetector
{
    public string Code => "FAM";

    public string Description => "Families of functions that differ only by a type-name part or a small affix, with aligned signatures";

    private sealed record M(DefinitionFact Def, SignatureFact Sig, string[] Words, string Layer, string File);

    private sealed record Candidate(string Family, int Kind, List<M> Members, List<string> Labels, List<string> TypeHits, string Shape, int Variants);

    private static readonly Regex WordBreak = new(@"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])|_", RegexOptions.Compiled);
    private static readonly Regex Ident = new(@"\$?[A-Za-z_]\w*", RegexOptions.Compiled);

    public IEnumerable<Finding> Run(Facts facts, DetectorOptions options)
    {
        var minMembers = Math.Max(2, options.Int("fam.minMembers", 3));
        var maxSpan = Math.Max(1, options.Int("fam.maxSpan", 2));
        var maxExtra = Math.Max(1, options.Int("fam.maxExtra", 2));
        var lawFunctions = options.Int("fam.lawFunctions", 0) != 0;
        var lawsFiles = options.Int("fam.lawsFiles", 1) != 0;
        var coverage = options.Number("fam.sumCoverage", 0.75);

        var methods = facts.DefinitionsOfKind(DefKind.Method)
            .Where(d => !d.Synthetic && options.IsConsumer(d.Root) && (lawFunctions || !IsLawFixture(d.Name)))
            .Select(d => (Def: d, Sig: facts.SignatureOf(d.Id), File: facts.FileOf(d.FileId)))
            .Where(x => x.Sig != null && x.File != null)
            .Where(x => lawsFiles || !x.File!.Path.EndsWith(".laws.plato", StringComparison.Ordinal))
            .Select(x => new M(x.Def, x.Sig!, Words(x.Def.Name), x.File!.Path.Split('/')[0], x.File.Path))
            .Where(m => m.Words.Length >= 1)
            .ToList();

        var sums = facts.Types.Where(t => t.IsSum)
            .Select(t => facts.CasesOf(t.DefinitionId).Select(c => Stem(c.Name)).ToHashSet())
            .Where(s => s.Count > 0).ToList();

        var candidates = TypeFamilies(methods, minMembers, maxSpan)
            .Concat(AffixFamilies(methods, minMembers, maxSpan, maxExtra))
            .Where(c => !ClosedSum(c, sums, coverage))
            .Select(c => (Candidate: c, Score: Score(c)))
            .OrderByDescending(x => x.Score).ToList();

        var taken = new HashSet<(int Kind, int Id)>();
        var result = new List<Finding>();
        foreach (var (c, score) in candidates)
        {
            var ids = c.Members.Select(m => m.Def.Id).Distinct().ToList();
            if (ids.Count(i => taken.Contains((c.Kind, i))) * 2 > ids.Count) continue;
            ids.ForEach(i => taken.Add((c.Kind, i)));
            result.Add(ToFinding(facts, c, score));
        }
        return result;
    }

    private static IEnumerable<Candidate> TypeFamilies(List<M> methods, int minMembers, int maxSpan)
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
            if (distinct < minMembers) continue;
            yield return new Candidate(key[..key.IndexOf('/')], 1, list.Select(x => x.Member).ToList(),
                list.Select(x => x.Label).ToList(), list.SelectMany(x => x.Hits).ToList(), list[0].Shape, distinct);
        }
    }

    private static IEnumerable<Candidate> AffixFamilies(List<M> methods, int minMembers, int maxSpan, int maxExtra)
    {
        var byName = methods.ToLookup(m => string.Concat(m.Words), StringComparer.Ordinal);
        var found = new Dictionary<string, (List<M> Members, List<string> Labels)>();
        foreach (var v in methods)
            for (var k = 1; k <= maxSpan && k < v.Words.Length; k++)
                foreach (var (baseWords, label, prefix) in new[]
                         {
                             (v.Words[..^k], string.Concat(v.Words[^k..]), false),
                             (v.Words[k..], string.Concat(v.Words[..k]), true),
                         })
                    foreach (var b in byName[string.Concat(baseWords)].Where(b => b.Def.Name != v.Def.Name && Extends(b.Sig, v.Sig, maxExtra)))
                    {
                        var key = string.Concat(baseWords) + (prefix ? " (prefix variants)" : " (suffix variants)");
                        if (!found.TryGetValue(key, out var entry)) found[key] = entry = (new List<M>(), new List<string>());
                        if (!entry.Members.Contains(b)) entry.Members.Add(b);
                        if (!entry.Members.Contains(v)) { entry.Members.Add(v); entry.Labels.Add(label); }
                    }

        foreach (var (key, entry) in found)
        {
            var variants = entry.Labels.Distinct().Count();
            if (variants + 1 < minMembers) continue;
            yield return new Candidate(key, 2, entry.Members, entry.Labels, new List<string>(), "", variants);
        }
    }

    /// <summary>True when <paramref name="variant"/> is <paramref name="basis"/> with one to
    /// <paramref name="maxExtra"/> extra parameters: the base's types form a subsequence of the variant's, same return.</summary>
    private static bool Extends(SignatureFact basis, SignatureFact variant, int maxExtra)
    {
        var extra = variant.Parameters.Count - basis.Parameters.Count;
        if (basis.Parameters.Count == 0 || extra < 1 || extra > maxExtra || basis.Returns.Text != variant.Returns.Text) return false;
        var i = 0;
        foreach (var p in variant.Parameters)
            if (i < basis.Parameters.Count && basis.Parameters[i].Type.Text == p.Type.Text) i++;
        return i == basis.Parameters.Count;
    }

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
        var body = c.Members.Sum(m => m.Def.BodyLines);
        var layers = c.Members.Select(m => m.Layer).Distinct().Count();
        var files = c.Members.Select(m => m.File).Distinct().Count();
        var averageBody = (double)body / c.Members.Count;
        return Math.Log(1 + c.Members.Count) * Math.Log(2 + body) * (0.5 + Math.Min(averageBody, 5) / 5)
            * (1 + 0.3 * (layers - 1) + 0.1 * (files - 1));
    }

    private static Finding ToFinding(Facts facts, Candidate c, double score)
    {
        var labels = c.Labels.Distinct().ToList();
        var shown = string.Join(", ", labels.Take(6)) + (labels.Count > 6 ? $", +{labels.Count - 6}" : "");
        var body = c.Members.Sum(m => m.Def.BodyLines);
        var message = c.Kind == 1
            ? $"{c.Family.Replace("*", "{" + shown + "}")}: {c.Members.Count} functions with one signature shape ({c.Shape.Replace("#", "T")}), {body} body lines"
            : $"{c.Family}: base plus {c.Variants} variants ({shown}) each adding extra parameters, {body} body lines";
        var ids = c.Members.Select(m => m.Def.Id).Distinct().ToList();
        return Finding.Create(facts, "FAM", ids, score, message,
            Finding.Counts(("members", ids.Count), ("variants", c.Variants), ("kind", c.Kind),
                ("files", c.Members.Select(m => m.File).Distinct().Count()),
                ("layers", c.Members.Select(m => m.Layer).Distinct().Count()), ("bodyLines", body)),
            c.Members.Take(10).Select(m => facts.SiteOf(m.Def.Id)).OfType<FindingSite>());
    }

    /// <summary>Law_* functions and Witness* fixtures (laws' sample models) are test scaffolding, not library code.</summary>
    private static bool IsLawFixture(string name)
        => name.StartsWith("Law_", StringComparison.Ordinal) || name.StartsWith("Witness", StringComparison.Ordinal);

    private static string[] Words(string name) => WordBreak.Split(name).Where(w => w.Length > 0).ToArray();
}
