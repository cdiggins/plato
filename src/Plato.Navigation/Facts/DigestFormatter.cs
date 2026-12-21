// Writes one compressed line per declaration from the fact tables, in the style of Plato.ContextExport.
using System.Text;
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Navigation;

/// <summary>Turns facts into digest lines: <c>type Name implements I{Field:Type;}</c>,
/// <c>type Shape=Circle(r:Number)|Square</c>, <c>interface I inherits J{Op(x:Self):R;}</c>,
/// <c>library Name{F(a:A):R;G(b:B):S;}</c> and, one per function, <c>Library.F(a:A):R</c>. Whitespace and
/// delimiter spacing go through <see cref="PlatoTextCompaction"/>, the pass the exporter uses.</summary>
public static class DigestFormatter
{
    private sealed record Entry(int Group, string Name, string Path, int Line, string Text, string Site);

    public static IReadOnlyList<string> Format(Facts facts, DigestOptions options)
    {
        var where = options.ShowWhere;
        var perFunction = options.PerFunction || where;
        var entries = Subjects(facts, options)
            .SelectMany(d => EntriesOf(facts, options, d, perFunction))
            .DistinctBy(e => (e.Group, e.Text, e.Site))
            .OrderBy(e => e.Group)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Name, StringComparer.Ordinal)
            .ThenBy(e => e.Path, StringComparer.Ordinal)
            .ThenBy(e => e.Line);
        return entries.Select(e => where ? e.Text + e.Site : e.Text).ToList();
    }

    // ----- selection -----

    private static IEnumerable<DefinitionFact> Subjects(Facts facts, DigestOptions options)
    {
        if (!options.Explicit)
            return new[] { DefKind.Type, DefKind.Primitive, DefKind.Interface, DefKind.Library }
                .SelectMany(facts.DefinitionsOfKind)
                .Where(d => !d.Synthetic && KindWanted(d, options.Kinds) && InScope(facts, d, options, true));

        var named = options.Names.SelectMany(n => ByName(facts, n));
        var ided = options.Ids.Select(facts.Definition).OfType<DefinitionFact>().Select(d => Declaration(facts, d));
        return named.Concat(ided).DistinctBy(d => d.Id).Where(d => InScope(facts, d, options, false));
    }

    private static IEnumerable<DefinitionFact> ByName(Facts facts, string name)
    {
        var dot = name.IndexOf('.');
        var owner = dot < 0 ? null : name[..dot];
        var simple = dot < 0 ? name : name[(dot + 1)..];
        return facts.DefinitionsNamed(simple)
            .Where(d => d.Kind is DefKind.Type or DefKind.Primitive or DefKind.Interface or DefKind.Library or DefKind.Method or DefKind.Function)
            .Where(d => owner == null || facts.Definition(d.Owner)?.Name == owner);
    }

    /// <summary>The definition a line is printed for: a field, case or parameter belongs to its owner.</summary>
    private static DefinitionFact Declaration(Facts facts, DefinitionFact d)
    {
        while (d.Kind is DefKind.Field or DefKind.SumCase or DefKind.SumCaseField or DefKind.Parameter or DefKind.TypeParameter
               && facts.Definition(d.Owner) is { } owner)
            d = owner;
        return d;
    }

    private static bool KindWanted(DefinitionFact d, DigestKinds kinds) => d.Kind switch
    {
        DefKind.Interface => kinds.HasFlag(DigestKinds.Interfaces),
        DefKind.Library => kinds.HasFlag(DigestKinds.Libraries),
        _ => kinds.HasFlag(DigestKinds.Types)
    };

    private static bool InScope(Facts facts, DefinitionFact d, DigestOptions options, bool bulk)
    {
        var file = facts.FileOf(d.FileId);
        if (file == null)
            return false;
        if (options.Roots.Count > 0 && !options.Roots.Contains(file.Root, StringComparer.OrdinalIgnoreCase))
            return false;
        if (options.Folder != null && !InFolder(file, options.Folder))
            return false;
        return !(bulk && !options.Laws && file.Path.EndsWith(".laws.plato", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A path prefix, either relative to the root (<c>05-face-meshing</c>) or led by the root label.</summary>
    private static bool InFolder(FileFact file, string folder)
    {
        var wanted = folder.Replace('\\', '/').Trim('/');
        return file.Path.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)
               || (file.Root + "/" + file.Path).StartsWith(wanted, StringComparison.OrdinalIgnoreCase);
    }

    // ----- lines -----

    private static IEnumerable<Entry> EntriesOf(Facts facts, DigestOptions options, DefinitionFact d, bool perFunction)
    {
        switch (d.Kind)
        {
            case DefKind.Method or DefKind.Function:
                if (facts.SignatureOf(d.Id) != null)
                    yield return FunctionEntry(facts, d);
                yield break;
            case DefKind.Library:
                var functions = FunctionsOf(facts, options, d);
                if (perFunction)
                    foreach (var f in functions)
                        yield return FunctionEntry(facts, f);
                else if (functions.Count > 0)
                    yield return LibraryEntry(facts, d, functions);
                yield break;
            default:
                yield return TypeEntry(facts, options, d);
                yield break;
        }
    }

    private static List<DefinitionFact> FunctionsOf(Facts facts, DigestOptions options, DefinitionFact library)
        => facts.DefinitionsOwnedBy(library.Id)
            .Where(f => f.Kind is DefKind.Method or DefKind.Function && facts.SignatureOf(f.Id) != null)
            .Where(f => options.Laws || options.Explicit || !f.Name.StartsWith("Law_", StringComparison.Ordinal))
            .OrderBy(f => f.BeginLine).ThenBy(f => f.Id)
            .ToList();

    private static Entry FunctionEntry(Facts facts, DefinitionFact f)
    {
        var owner = facts.Definition(f.Owner);
        var text = (owner == null ? "" : owner.Name + ".") + Signature(facts, f);
        return Make(facts, f, 2, owner?.Name ?? f.Name, Compact(text));
    }

    private static Entry LibraryEntry(Facts facts, DefinitionFact library, List<DefinitionFact> functions)
        => Make(facts, library, 2, library.Name,
            Compact("library " + library.Name + " { " + string.Join(" ", functions.Select(f => Signature(facts, f) + ";")) + " }"));

    private static Entry TypeEntry(Facts facts, DigestOptions options, DefinitionFact d)
    {
        var header = facts.TypeHeaderOf(d.Id);
        var sb = new StringBuilder(d.Kind switch
        {
            DefKind.Interface => "interface ",
            DefKind.Primitive => "primitive ",
            _ => "type "
        }).Append(d.Name);

        if (header != null)
        {
            if (header.TypeParameters.Count > 0)
                sb.Append('<').Append(string.Join(", ", header.TypeParameters.Select(Clean))).Append('>');
            if (header.Constraints.Count > 0)
                sb.Append(" where ").Append(string.Join(", ", header.Constraints.Select(Clean)));
            if (header.Inherits.Count > 0)
                sb.Append(" inherits ").Append(string.Join(", ", header.Inherits.Select(t => Clean(t.Text))));
            if (header.Implements.Count > 0)
                sb.Append(" implements ").Append(string.Join(", ", header.Implements.Select(t => Clean(t.Text))));
        }

        var cases = options.Cases && header is { IsSum: true } ? facts.CasesOf(d.Id) : new List<SumCaseFact>();
        if (cases.Count > 0)
            sb.Append('=').Append(string.Join("|", cases.Select(CaseText)));
        var members = MembersOf(facts, d);
        if (cases.Count == 0 || members.Length > 0)
            sb.Append(" { ").Append(members).Append('}');
        return Make(facts, d, d.Kind == DefKind.Interface ? 0 : 1, d.Name, Compact(sb.ToString()));
    }

    private static string CaseText(SumCaseFact c)
        => c.Fields.Count == 0
            ? c.Name
            : c.Name + "(" + string.Join(", ", c.Fields.Select(f => f.Name + ": " + Clean(f.Type.Text))) + ")";

    /// <summary>Fields and methods of a type or interface in source order, each ending in a semicolon.</summary>
    private static string MembersOf(Facts facts, DefinitionFact owner)
    {
        var fields = facts.FieldsOf(owner.Id).ToDictionary(f => f.DefinitionId);
        var sb = new StringBuilder();
        foreach (var m in facts.DefinitionsOwnedBy(owner.Id).Where(m => m.Kind is DefKind.Field or DefKind.Method or DefKind.Function)
                     .OrderBy(m => m.BeginLine).ThenBy(m => m.Id))
        {
            if (fields.TryGetValue(m.Id, out var field))
                sb.Append(field.Name).Append(": ").Append(Clean(field.Type.Text)).Append("; ");
            else if (facts.SignatureOf(m.Id) != null)
                sb.Append(Signature(facts, m)).Append("; ");
        }
        return sb.ToString();
    }

    /// <summary>The name, parameters, return type and constraints of a function, with no terminator.</summary>
    private static string Signature(Facts facts, DefinitionFact f)
    {
        var signature = facts.SignatureOf(f.Id)!;
        var text = f.Name + "(" + string.Join(", ", signature.Parameters.Select(p => p.Name + ": " + Clean(p.Type.Text))) + "): " + Clean(signature.Returns.Text);
        return signature.Constraints.Count == 0 ? text : text + " where " + string.Join(", ", signature.Constraints.Select(Clean));
    }

    private static Entry Make(Facts facts, DefinitionFact d, int group, string name, string text)
    {
        var file = facts.FileOf(d.FileId);
        var path = file?.Path ?? "";
        var site = " @" + (string.IsNullOrEmpty(file?.Root) ? "" : file!.Root + "/") + path + ":" + d.BeginLine;
        return new Entry(group, name, path, d.BeginLine, text, site);
    }

    private static string Clean(string text) => text.Replace("$", "");

    private static string Compact(string text) => PlatoTextCompaction.Apply(text, PlatoFormatOptions.CompactDefault);
}
