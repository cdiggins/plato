// A trivial detector that doubles as the template for new ones: types with no fields.
namespace Ara3D.Geometry.Navigation;

/// <summary>Reports plain types (not sum types or interfaces) declared in a consumer root
/// that have no fields, scored by how many references point at them. Option <c>ex.minRefs</c> (default 0)
/// drops the rarely used ones. Real, cheap and uninteresting: copy this file to start a detector.</summary>
public sealed class ExampleDetector : IDetector
{
    public string Code => "EX";

    public string Description => "Types with no fields declared in a consumer root (template detector)";

    public IEnumerable<Finding> Run(Facts facts, DetectorOptions options)
    {
        var minRefs = options.Int("ex.minRefs", 0);
        return facts.DefinitionsOfKind(DefKind.Type)
            .Where(t => options.IsConsumer(t.Root))
            .Where(t => facts.TypeHeaderOf(t.Id) is { IsSum: false })
            .Where(t => facts.FieldsOf(t.Id).Count == 0)
            .Select(t => (Type: t, Uses: facts.ReferencesTo(t.Id).Count))
            .Where(x => x.Uses >= minRefs)
            .Select(x => Finding.Create(facts, Code, new[] { x.Type.Id }, x.Uses,
                $"{x.Type.Name} has no fields",
                Finding.Counts(("references", x.Uses),
                    ("methods", facts.DefinitionsOwnedBy(x.Type.Id).Count(d => d.Kind == DefKind.Method)))));
    }
}
