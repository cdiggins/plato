// Collects the declared types and functions that the compact-form rules look names up in.
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Navigation;

/// <summary>What the whole corpus declares, by name: the fields of each concrete type and the parameter counts of
/// each function. It needs parsed files only, no compilation.</summary>
public sealed class Declarations
{
    private readonly Dictionary<string, IReadOnlyList<string>> _fields;
    private readonly HashSet<(string Name, int Parameters)> _functions;
    private readonly HashSet<int> _tuples;

    public Declarations(IReadOnlyList<ParsedFile> files)
    {
        var types = files.Where(f => f.Ast != null).SelectMany(f => f.Ast!.Types).ToList();
        var concrete = types.Where(t => t.Kind == TypeKind.ConcreteType)
            .GroupBy(t => t.Name.Text).Select(g => g.First()).ToList();
        _fields = concrete.ToDictionary(t => t.Name.Text,
            t => (IReadOnlyList<string>)t.Members.OfType<AstFieldDeclaration>().Select(f => f.Name.Text).ToList());
        _functions = types.SelectMany(t => t.Members.OfType<AstMethodDeclaration>())
            .Select(m => (m.Name.Text, m.Parameters.Count)).ToHashSet();
        _tuples = concrete.Where(t => t.Name.Text == $"Tuple{t.TypeParameters.Count}"
                && Fields(t.Name.Text)?.Count == t.TypeParameters.Count)
            .Select(t => t.TypeParameters.Count).ToHashSet();
    }

    public IReadOnlyList<string>? Fields(string? type) => type == null ? null : _fields.GetValueOrDefault(type);
    public bool HasFunction(string name, int parameters) => _functions.Contains((name, parameters));

    /// <summary>True when a tuple of this many values can be written, so that it can stand for a constructor call.</summary>
    public bool HasTuple(int values) => _tuples.Contains(values);
}
