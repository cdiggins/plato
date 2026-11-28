// Finds small helper functions written several times under different names, below the size floor of DUP.
namespace Ara3D.Geometry.Navigation;

/// <summary>Groups Method bodies by normalised hash among those with <c>tiny.minNodes</c> (default 6) to
/// <c>tiny.maxNodes</c> (default 19) nodes, at least <c>tiny.minCalls</c> (default 2) distinct calls and
/// <c>tiny.minParams</c> (default 2) parameters, so that trivial accessors and constants stay out.
/// A group is reported when it has at least <c>tiny.minNames</c> (default 2) different function names and
/// spreads over at least two files of a consumer root, or one consumer file and one stdlib file.
/// Score is copies plus twice the files.</summary>
public sealed class TinyDetector : IDetector
{
    public string Code => "TINY";

    public string Description => "Small helper bodies (below the DUP floor) written under several names in several files";

    public IEnumerable<Finding> Run(Facts facts, DetectorOptions options)
    {
        var minNodes = options.Int("tiny.minNodes", 6);
        var maxNodes = options.Int("tiny.maxNodes", 19);
        var minCalls = options.Int("tiny.minCalls", 2);
        var minParams = options.Int("tiny.minParams", 2);
        var minNames = options.Int("tiny.minNames", 2);

        var members = facts.Table<BodyShape>(BodyShapes.ShapeTable)
            .Where(s => s.Nodes >= minNodes && s.Nodes <= maxNodes && s.DistinctCalls >= minCalls)
            .Select(s => (Shape: s, Def: facts.Definition(s.DefinitionId)))
            .Where(x => x.Def is { Kind: DefKind.Method, Synthetic: false })
            .Where(x => options.IsConsumer(x.Def!.Root) || options.IsStdlib(x.Def.Root))
            .Where(x => (facts.SignatureOf(x.Def!.Id)?.Parameters.Count ?? 0) >= minParams)
            .ToList();

        foreach (var group in members.GroupBy(x => x.Shape.Hash))
        {
            var list = group.ToList();
            var names = list.Select(x => x.Def!.Name).Distinct().Count();
            var consumerFiles = list.Where(x => options.IsConsumer(x.Def!.Root)).Select(x => x.Def!.FileId).Distinct().Count();
            var stdlibFiles = list.Where(x => options.IsStdlib(x.Def!.Root)).Select(x => x.Def!.FileId).Distinct().Count();
            if (names < minNames) continue;
            if (consumerFiles < 2 && !(consumerFiles >= 1 && stdlibFiles >= 1)) continue;

            var files = consumerFiles + stdlibFiles;
            var ordered = list.OrderBy(x => facts.QualifiedName(x.Def!.Id), StringComparer.Ordinal).ToList();
            yield return Finding.Create(facts, Code, ordered.Select(x => x.Def!.Id).ToList(), list.Count + 2 * files,
                $"{list.Count} copies of a {list[0].Shape.Nodes}-node helper under {names} names: "
                + string.Join(", ", ordered.Take(4).Select(x => x.Def!.Name).Distinct()),
                Finding.Counts(("copies", list.Count), ("names", names), ("files", files), ("nodes", list[0].Shape.Nodes)));
        }
    }
}
