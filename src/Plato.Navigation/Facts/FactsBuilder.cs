// Computes the fact tables from a bound snapshot and its navigation index.
using System.Diagnostics;
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Navigation;

/// <summary>What a contributor sees: the parsed and bound snapshot (the AST is only here), the index
/// and the core facts already built.</summary>
public sealed record FactsBuildContext(BoundSnapshot Bound, NavigationIndex Index, Facts Core);

/// <summary>The extension point for a record kind computed from the parsed bodies in the same build
/// (for example a body-shape table). The rows are written to <c>Table.jsonl</c> and read back with
/// <see cref="Facts.Table{T}"/>.</summary>
public interface IFactContributor
{
    string Table { get; }
    IReadOnlyList<object> Compute(FactsBuildContext context);
}

/// <summary>Build-time inputs that are not source: the commits to record in the header.</summary>
public sealed record FactsBuildInfo(string PlatoCommit = "", string ConsumerCommit = "");

/// <summary>Turns a <see cref="BoundSnapshot"/> into <see cref="Facts"/>. Declaration structure comes
/// from the AST (so it survives a failed bind), type resolution and references from the index.</summary>
public static class FactsBuilder
{
    public static Facts Build(BoundSnapshot bound, IReadOnlyList<FactsRoot> roots, FactsBuildInfo? info = null,
        IReadOnlyList<IFactContributor>? contributors = null)
        => Build(bound, NavigationIndex.Build(bound), roots, info, contributors);

    public static Facts Build(BoundSnapshot bound, NavigationIndex index, IReadOnlyList<FactsRoot> roots,
        FactsBuildInfo? info = null, IReadOnlyList<IFactContributor>? contributors = null)
    {
        var timer = Stopwatch.StartNew();
        info ??= new FactsBuildInfo();

        var rootOf = RootAssigner.For(roots);
        var files = BuildFiles(index, rootOf);
        var fileRoot = files.ToDictionary(f => f.Id, f => f.Root);

        var structure = new StructureReader(bound, index);
        var bodies = structure.Read();

        var definitions = index.Defs.Select(d => ToDefinition(d, fileRoot, bodies, index)).ToList();
        var references = new EnclosureSweep(index, bodies.BodyBegin).Facts();

        FactsHeader Header(Dictionary<string, int> counts) => new(FactsSchema.Version, info.PlatoCommit, info.ConsumerCommit,
            roots, index.Generation, counts, Math.Round(timer.Elapsed.TotalSeconds, 2), DateTime.UtcNow.ToString("O"));

        var counts = new Dictionary<string, int>
        {
            [FactsSchema.Files] = files.Count,
            [FactsSchema.Definitions] = definitions.Count,
            [FactsSchema.Signatures] = structure.Signatures.Count,
            [FactsSchema.Fields] = structure.Fields.Count,
            [FactsSchema.SumCases] = structure.SumCases.Count,
            [FactsSchema.Types] = structure.Types.Count,
            [FactsSchema.References] = references.Count,
        };

        var facts = new Facts(Header(counts), files, definitions, structure.Signatures, structure.Fields,
            structure.SumCases, structure.Types, references);

        foreach (var c in contributors ?? Array.Empty<IFactContributor>())
            facts = AddTable(facts, c, new FactsBuildContext(bound, index, facts));

        return facts.WithHeader(h => h with { BuildSeconds = Math.Round(timer.Elapsed.TotalSeconds, 2) });
    }

    private static Facts AddTable(Facts facts, IFactContributor contributor, FactsBuildContext context)
        => facts.WithTable(contributor.Table, contributor.Compute(context));

    private static List<FileFact> BuildFiles(NavigationIndex index, Func<string, (string Label, string Relative)> rootOf)
    {
        var firstDiagnostic = index.Diagnostics
            .Where(d => d.FileId >= 0)
            .GroupBy(d => d.FileId)
            .ToDictionary(g => g.Key, g => g.First().Message);

        return index.Files.Select(f =>
        {
            var (label, relative) = rootOf(f.Path);
            var state = f.State;
            var text = index.Snapshot.Files[f.FileId].Text;
            var diagnostic = state == FileState.Bound ? null
                : firstDiagnostic.TryGetValue(f.FileId, out var message) ? Clip(message)
                : index.Diagnostics.FirstOrDefault(d => d.Kind == DiagnosticKind.BindAbort)?.Message;
            return new FileFact(f.FileId, label, relative, state, diagnostic, text.Count(c => c == '\n') + 1);
        }).ToList();
    }

    private static string Clip(string text)
    {
        var line = text.Split((char)10)[0].TrimEnd((char)13);
        return line.Length <= 300 ? line : line[..300];
    }

    private static DefinitionFact ToDefinition(DefRecord d, Dictionary<int, string> fileRoot, StructureReader.Bodies bodies,
        NavigationIndex index)
    {
        var span = d.DeclSpan;
        var hasSpan = span.HasValue && d.FileId >= 0;
        var endLine = hasSpan ? TrueEndLine(index.Snapshot.Files[d.FileId].Text, span) : -1;
        var bodyLines = bodies.SignatureEndLine.TryGetValue(d.Id, out var signatureEnd)
            ? Math.Max(1, endLine - signatureEnd)
            : hasSpan && d.Kind is DefKind.Type or DefKind.Interface or DefKind.Library or DefKind.Primitive or DefKind.SumCase
                ? endLine - span.BeginLine + 1
                : 0;
        return new DefinitionFact(d.Id, d.Kind, d.Name, d.Owner, d.FileId,
            hasSpan ? span.BeginLine + 1 : 0, hasSpan ? endLine + 1 : 0, bodyLines,
            fileRoot.GetValueOrDefault(d.FileId, ""), d.Signature, d.Synthetic);
    }

    /// <summary>A declaration's range swallows the blank and comment lines up to the next declaration,
    /// so its last line is found by trimming those off the end (0-based).</summary>
    private static int TrueEndLine(string text, Span span)
    {
        var end = Math.Min(span.End, text.Length);
        while (true)
        {
            while (end > span.Begin && char.IsWhiteSpace(text[end - 1]))
                end--;
            var lineStart = end == 0 ? 0 : text.LastIndexOf((char)10, end - 1) + 1;
            var first = lineStart;
            while (first < end && text[first] is ' ' or (char)9)
                first++;
            if (lineStart > span.Begin && first + 1 < end && text[first] == '/' && text[first + 1] == '/')
                end = lineStart;
            else
                break;
        }
        var removed = 0;
        for (var i = end; i < Math.Min(span.End, text.Length); i++)
            if (text[i] == (char)10)
                removed++;
        return Math.Max(span.BeginLine, span.EndLine - removed);
    }
}

/// <summary>Maps a file path to its root: the longest root path that is a prefix of it.</summary>
internal static class RootAssigner
{
    public static Func<string, (string Label, string Relative)> For(IReadOnlyList<FactsRoot> roots)
    {
        var keyed = roots
            .Select(r => (r.Label, Key: Normalize(r.Path).TrimEnd('/') + "/"))
            .OrderByDescending(r => r.Key.Length)
            .ToList();

        return path =>
        {
            var slashed = path.Replace('\\', '/');
            var key = slashed.ToLowerInvariant();
            foreach (var (label, prefix) in keyed)
                if (key.StartsWith(prefix, StringComparison.Ordinal))
                    return (label, slashed[prefix.Length..]);
            return ("", slashed);
        };
    }

    private static string Normalize(string path) => path.Replace('\\', '/').ToLowerInvariant();
}

/// <summary>Reads the declaration structure out of the AST: signatures, fields, sum cases, type
/// headers, and where each method or field body begins.</summary>
internal sealed class StructureReader
{
    /// <summary>Where each method or field body starts: the character offset just after the signature
    /// (return type and constraints) and that signature's last line, 0-based. The body node's own
    /// range is not used: a binary-operator body reports only its tail.</summary>
    public sealed record Bodies(Dictionary<int, int> BodyBegin, Dictionary<int, int> SignatureEndLine);

    private readonly BoundSnapshot _bound;
    private readonly NavigationIndex _index;
    private readonly Dictionary<(int File, int Begin), int> _defAt = new();
    private readonly Dictionary<(int File, int Begin), int> _typeAt = new();

    public List<SignatureFact> Signatures { get; } = new();
    public List<FieldFact> Fields { get; } = new();
    public List<SumCaseFact> SumCases { get; } = new();
    public List<TypeFact> Types { get; } = new();

    public StructureReader(BoundSnapshot bound, NavigationIndex index)
    {
        _bound = bound;
        _index = index;
        foreach (var d in index.Defs)
            _defAt.TryAdd((d.FileId, d.NameSpan.Begin), d.Id);
        foreach (var r in index.Refs.Where(r => r.Kind == RefKind.Type))
            _typeAt.TryAdd((r.FileId, r.Span.Begin), r.Targets.Count > 0 ? r.Targets[0] : -1);
    }

    public Bodies Read()
    {
        var begin = new Dictionary<int, int>();
        var lines = new Dictionary<int, int>();

        foreach (var file in _bound.Files.Where(f => f.Parsed))
        foreach (var type in file.Ast!.Types)
            ReadType(type, file.File.Id, begin, lines);

        return new Bodies(begin, lines);
    }

    private void ReadType(AstTypeDeclaration type, int fileId, Dictionary<int, int> begin, Dictionary<int, int> lines)
    {
        var typeId = DefOf(fileId, type.Name);
        if (typeId < 0)
            return;

        Types.Add(new TypeFact(typeId,
            type.TypeParameters.Select(tp => tp.Name.Text).ToList(),
            type.Constraints.Select(c => Constraint(c, fileId)).ToList(),
            type.Inherits.Select(t => UseOf(t, fileId)).ToList(),
            type.Implements.Select(t => UseOf(t, fileId)).ToList(),
            type.Cases.Count > 0, type.IsUnique));

        var ordinal = 0;
        foreach (var member in type.Members)
        {
            var id = DefOf(fileId, member.Name);
            if (id < 0)
                continue;

            if (member is AstFieldDeclaration field)
            {
                Fields.Add(new FieldFact(typeId, id, field.Name.Text, ordinal++, UseOf(field.Type, fileId)));
                NoteBody(id, field.Node, new[] { field.Type }, begin, lines);
            }
            else if (member is AstMethodDeclaration method)
            {
                Signatures.Add(new SignatureFact(id,
                    method.Parameters.Select(p => new ParameterFact(p.Name.Text, DefOf(fileId, p.Name), UseOf(p.Type, fileId))).ToList(),
                    UseOf(method.Type, fileId),
                    method.Constraints.Select(c => Constraint(c, fileId)).ToList()));
                NoteBody(id, method.Body, method.Constraints.Cast<AstNode>().Append(method.Type).ToList(), begin, lines);
            }
        }

        var caseOrdinal = 0;
        foreach (var sumCase in type.Cases)
        {
            var caseId = DefOf(fileId, sumCase.Name);
            if (caseId < 0)
                continue;
            SumCases.Add(new SumCaseFact(typeId, caseId, sumCase.Name.Text, caseOrdinal++,
                sumCase.Fields.Select(f => new SumCaseFieldFact(f.Name.Text, DefOf(fileId, f.Name), UseOf(f.Type, fileId))).ToList()));
        }
    }

    private static void NoteBody(int id, AstNode? body, IReadOnlyList<AstNode?> signature,
        Dictionary<int, int> begin, Dictionary<int, int> signatureEndLine)
    {
        if (body == null)
            return;
        var ends = signature.Select(Span.From).Where(s => s.HasValue).ToList();
        if (ends.Count == 0)
            return;
        var last = ends.MaxBy(s => s.End);
        begin[id] = last.End;
        // A node's range swallows trailing whitespace, so its end can sit on the next line; its begin cannot.
        signatureEndLine[id] = ends.Max(s => s.BeginLine);
    }

    private int DefOf(int fileId, AstNode name)
        => _defAt.GetValueOrDefault((fileId, Span.From(name).Begin), -1);

    private string Constraint(AstConstraint c, int fileId) => $"{c.Name.Text}: {TypeText(c.Constraint)}";

    private TypeUse UseOf(AstTypeNode? type, int fileId)
        => type == null
            ? TypeUse.None
            : new TypeUse(TypeText(type), ResolvedId(type, fileId),
                type.TypeArguments.Select(a => ResolvedId(a, fileId)).ToList());

    /// <summary>The Type reference at the type's identifier; a type variable's span begins one
    /// character earlier (at its sigil), see ReferenceExtractor.WithSigil.</summary>
    private int ResolvedId(AstTypeNode type, int fileId)
    {
        var begin = Span.From(type.Name).Begin;
        return _typeAt.TryGetValue((fileId, begin), out var id) ? id
            : _typeAt.GetValueOrDefault((fileId, begin - 1), -1);
    }

    private static string TypeText(AstTypeNode type)
        => type.TypeArguments.Count == 0
            ? type.Name.Text
            : $"{type.Name.Text}<{string.Join(", ", type.TypeArguments.Select(TypeText))}>";
}

/// <summary>Finds each reference's innermost enclosing definition with one sorted sweep per file
/// (a stack of open declarations), not a scan of every definition per reference.</summary>
internal sealed class EnclosureSweep
{
    private static readonly HashSet<DefKind> Enclosers = new()
    {
        DefKind.Type, DefKind.Interface, DefKind.Library, DefKind.Primitive, DefKind.Method, DefKind.Field, DefKind.SumCase
    };

    private readonly NavigationIndex _index;
    private readonly Dictionary<int, int> _bodyBegin;

    public EnclosureSweep(NavigationIndex index, Dictionary<int, int> bodyBegin) => (_index, _bodyBegin) = (index, bodyBegin);

    public List<ReferenceFact> Facts()
    {
        var result = new ReferenceFact[_index.Refs.Count];
        var defsByFile = _index.Defs.Where(d => Enclosers.Contains(d.Kind) && d.DeclSpan.HasValue)
            .ToLookup(d => d.FileId);

        foreach (var group in _index.Refs.GroupBy(r => r.FileId))
        {
            var candidates = defsByFile[group.Key]
                .OrderBy(d => d.DeclSpan.Begin).ThenByDescending(d => d.DeclSpan.End).ThenBy(d => d.Id).ToList();
            var open = new Stack<DefRecord>();
            var next = 0;

            foreach (var r in group.OrderBy(r => r.Span.Begin).ThenBy(r => r.Id))
            {
                var position = r.Span.Begin;
                for (; next < candidates.Count && candidates[next].DeclSpan.Begin <= position; next++)
                {
                    while (open.Count > 0 && open.Peek().DeclSpan.End <= candidates[next].DeclSpan.Begin)
                        open.Pop();
                    open.Push(candidates[next]);
                }
                while (open.Count > 0 && open.Peek().DeclSpan.End <= position)
                    open.Pop();

                var enclosing = open.Count > 0 ? open.Peek().Id : -1;
                var site = enclosing >= 0 && _bodyBegin.TryGetValue(enclosing, out var body) && position >= body
                    ? SiteKind.Body
                    : SiteKind.Signature;
                result[r.Id] = new ReferenceFact(r.Id, r.Kind, r.Name, r.Targets, enclosing, site, r.FileId,
                    r.Span.HasValue ? r.Span.BeginLine + 1 : 0);
            }
        }

        return result.Where(r => r != null).OrderBy(r => r.Id).ToList();
    }
}
