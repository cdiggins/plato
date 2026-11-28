// Computes the body-shape fact tables: a normalised structural hash per method body and per large subtree.
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Navigation;

/// <summary>One method body. <see cref="Hash"/> is a 64-bit hash (16 hex digits) of the body with local
/// names (parameters, lambda parameters, variables, match binders) replaced by their binding order and
/// literals by their kind; called names, operators, field names and type names stay. Comments,
/// whitespace and parentheses do not matter. <see cref="Nodes"/> counts syntax nodes,
/// <see cref="DistinctCalls"/> the distinct names called (functions and operators). Lines are 1-based.</summary>
public sealed record BodyShape(int DefinitionId, string Hash, int Nodes, int DistinctCalls, int BeginLine, int EndLine);

/// <summary>A proper subtree of a method body with at least the floor's node count. The hash renames locals
/// by first occurrence inside the subtree, so the same fragment hashes alike in different functions.
/// <see cref="Ordinal"/> numbers the subtrees of one definition in source order from 0.</summary>
public sealed record BodySubtree(int DefinitionId, int Ordinal, int BeginLine, int EndLine, int Nodes, string Hash);

/// <summary>Settings of the body-shape build. <see cref="Floor"/> is the smallest subtree (in nodes) that
/// gets a row; with <see cref="OnlyRepeated"/> a subtree row is kept only when its hash occurs at least twice
/// in the corpus.</summary>
public sealed record BodyShapeOptions(int Floor = 12, bool OnlyRepeated = false);

/// <summary>The two contributors that write <c>bodyshapes.jsonl</c> and <c>bodysubtrees.jsonl</c>; they
/// share one pass over the parsed bodies.</summary>
public static class BodyShapes
{
    public const string ShapeTable = "bodyshapes";
    public const string SubtreeTable = "bodysubtrees";

    public static IReadOnlyList<IFactContributor> Contributors(BodyShapeOptions? options = null)
    {
        var shared = new SharedAnalysis(options ?? new BodyShapeOptions());
        return new IFactContributor[] { new Contributor(ShapeTable, shared, a => a.Shapes), new Contributor(SubtreeTable, shared, a => a.Subtrees) };
    }

    private sealed class Contributor(string table, SharedAnalysis shared, Func<Analysis, IReadOnlyList<object>> pick) : IFactContributor
    {
        public string Table => table;
        public IReadOnlyList<object> Compute(FactsBuildContext context) => pick(shared.For(context));
    }

    private sealed class SharedAnalysis(BodyShapeOptions options)
    {
        private BoundSnapshot? _bound;
        private Analysis? _analysis;

        public Analysis For(FactsBuildContext context)
        {
            if (_analysis == null || !ReferenceEquals(_bound, context.Bound))
                (_bound, _analysis) = (context.Bound, Analyse(context, options));
            return _analysis;
        }
    }

    private sealed record Analysis(IReadOnlyList<object> Shapes, IReadOnlyList<object> Subtrees);

    private static Analysis Analyse(FactsBuildContext context, BodyShapeOptions options)
    {
        var defAt = new Dictionary<(int File, int Begin), int>();
        foreach (var d in context.Index.Defs)
            defAt.TryAdd((d.FileId, d.NameSpan.Begin), d.Id);

        var shapes = new List<BodyShape>();
        var subtrees = new List<BodySubtree>();
        foreach (var file in context.Bound.Files.Where(f => f.Parsed))
        foreach (var type in file.Ast!.Types)
        foreach (var method in type.Members.OfType<AstMethodDeclaration>())
        {
            if (method.Body == null || !defAt.TryGetValue((file.File.Id, Span.From(method.Name).Begin), out var id))
                continue;
            var flat = Flattened.Of(method);
            shapes.Add(flat.Shape(id));
            subtrees.AddRange(flat.Subtrees(id, options.Floor));
        }

        if (options.OnlyRepeated)
        {
            var seen = subtrees.GroupBy(s => s.Hash).Where(g => g.Count() >= 2).Select(g => g.Key).ToHashSet();
            subtrees = subtrees.Where(s => seen.Contains(s.Hash)).ToList();
        }
        return new Analysis(shapes.Cast<object>().ToList(), subtrees.Cast<object>().ToList());
    }
}

/// <summary>A method body flattened to a preorder token sequence; every node owns the token range
/// [Start, End). Hashing a node is a pass over its range.</summary>
internal sealed class Flattened
{
    private const ulong Prime = 1099511628211UL;
    private static readonly ulong LocalTag = Fnv("$local");

    private sealed record Node(int Start, int End, bool Reported);

    private readonly List<ulong> _tokens = new();
    private readonly List<int> _locals = new();
    private readonly List<int> _lines = new();
    private readonly List<Node> _nodes = new();
    private readonly Dictionary<string, int> _localIds = new();
    private readonly HashSet<string> _called = new();

    private Flattened() { }

    public static Flattened Of(AstMethodDeclaration method)
    {
        var flat = new Flattened();
        foreach (var p in method.Parameters)
            flat.Bind(p.Name.Text);
        flat.Collect(method.Body);
        flat.Emit(method.Body);
        return flat;
    }

    public BodyShape Shape(int definitionId)
    {
        var (begin, end) = Lines(0, _tokens.Count);
        return new BodyShape(definitionId, Hex(Hash(0, _tokens.Count, firstOccurrence: false)), _tokens.Count, _called.Count, begin, end);
    }

    public IEnumerable<BodySubtree> Subtrees(int definitionId, int floor)
    {
        var ordinal = 0;
        foreach (var node in _nodes.Where(n => n.Reported && n.End - n.Start >= floor && n.End - n.Start < _tokens.Count))
        {
            var (begin, end) = Lines(node.Start, node.End);
            yield return new BodySubtree(definitionId, ordinal++, begin, end, node.End - node.Start,
                Hex(Hash(node.Start, node.End, firstOccurrence: true)));
        }
    }

    private void Bind(string name) => _localIds.TryAdd(name, _localIds.Count);

    /// <summary>The names bound anywhere in the body, in binding order, after the parameters.</summary>
    private void Collect(AstNode? node)
    {
        switch (node)
        {
            case null: return;
            case AstVarDef v: Bind(v.Name.Text); break;
            case AstLambda l: foreach (var p in l.Parameters) Bind(p.Name.Text); break;
            case AstMatchArm arm: foreach (var b in arm.Binders) Bind(b.Text); break;
        }
        foreach (var kid in Kids(node))
            Collect(kid);
    }

    private void Emit(AstNode? node)
    {
        if (node == null)
            return;
        if (node is AstParenthesized p)
        {
            Emit(p.Inner);
            return;
        }

        var start = _tokens.Count;
        var kids = Kids(node).Where(k => k != null).ToList();
        var local = node is AstIdentifier id && _localIds.TryGetValue(id.Text, out var n) ? n : -1;
        Add(local >= 0 ? LocalTag : Fnv(Tag(node, kids.Count)), local, node);
        NoteCall(node);
        foreach (var kid in kids)
            Emit(kid);
        _nodes.Add(new Node(start, _tokens.Count, node is not (AstIdentifier or AstExpressionStatement) && !(node is AstBlock { Statements.Count: 1 })));
    }

    private void Add(ulong token, int local, AstNode node)
    {
        _tokens.Add(token);
        _locals.Add(local);
        var line = Span.From(node).BeginLine;
        _lines.Add(line < 0 ? -1 : line + 1);
    }

    private void NoteCall(AstNode node)
    {
        if (node is AstBinaryOp op)
            _called.Add(op.Op);
        else if (node is AstInvoke { Function: AstIdentifier f } && !_localIds.ContainsKey(f.Text))
            _called.Add(f.Text);
    }

    private (int Begin, int End) Lines(int start, int end)
    {
        var lines = Enumerable.Range(start, end - start).Select(i => _lines[i]).Where(l => l > 0).ToList();
        return lines.Count == 0 ? (0, 0) : (lines.Min(), lines.Max());
    }

    private ulong Hash(int start, int end, bool firstOccurrence)
    {
        var rename = new Dictionary<int, int>();
        var h = 14695981039346656037UL;
        for (var i = start; i < end; i++)
        {
            var t = _tokens[i];
            if (_locals[i] >= 0)
            {
                var local = _locals[i];
                var renamed = local;
                if (firstOccurrence && !rename.TryGetValue(local, out renamed))
                    rename[local] = renamed = rename.Count;
                t ^= Fnv("#" + renamed);
            }
            h = (((h << 13) | (h >> 51)) ^ t) * Prime;
        }
        return h;
    }

    private static string Hex(ulong h) => h.ToString("x16");

    private static ulong Fnv(string text)
    {
        var h = 14695981039346656037UL;
        foreach (var c in text)
            h = (h ^ c) * Prime;
        return h;
    }

    /// <summary>What a node is, with the names that stay: operators, case names, type names (type
    /// variables are one name) and literal kinds. A name that is a child identifier is its own token.</summary>
    private static string Tag(AstNode node, int arity) => node switch
    {
        AstIdentifier i => "id:" + i.Text,
        AstNoop => "noop",
        AstConstant c => "lit:" + c.TypeEnum,
        AstLeaf l => "leaf:" + l.Text,
        AstBinaryOp op => $"op:{op.Op}/{arity}",
        AstInvoke inv => $"call{(inv.HasArgList ? "()" : "")}/{arity}",
        AstTypeNode t => $"type:{(t.Name.Text.StartsWith('$') ? "$" : t.Name.Text)}/{arity}",
        AstMatchArm arm => $"arm:{arm.CaseName.Text}/{arity}",
        AstParameterDeclaration => $"param/{arity}",
        _ => $"{node.GetType().Name}/{arity}"
    };

    /// <summary>Child nodes in source order. The AST's own <c>Children</c> omits several (binary operands,
    /// parenthesised and array contents), so it is not used.</summary>
    private static IEnumerable<AstNode?> Kids(AstNode node) => node switch
    {
        AstParenthesized p => new[] { p.Inner },
        AstReturn r => new[] { r.Value },
        AstArrayLiteral a => a.Nodes,
        AstLambda l => l.Parameters.Cast<AstNode?>().Append(l.Body),
        AstMulti m => m.Nodes,
        AstBlock b => b.Statements,
        AstLoop l => new[] { l.Condition, l.Body },
        AstConditional c => new[] { c.Condition, c.IfTrue, c.IfFalse },
        AstIfStatement c => new[] { c.Condition, c.IfTrue, c.IfFalse },
        AstVarDef v => new AstNode?[] { v.Name, v.Type, v.Value },
        AstAssign a => new AstNode?[] { a.Var, a.Value },
        AstBinaryOp o => new[] { o.Left, o.Right },
        AstNew n => n.Arguments.Prepend(n.Type),
        AstInvoke i => i.Arguments.Prepend(i.Function),
        AstMatch m => m.Arms.Cast<AstNode?>().Prepend(m.Scrutinee),
        AstMatchArm arm => arm.Binders.Cast<AstNode?>().Append(arm.Body),
        AstTypeNode t => t.TypeArguments,
        AstParameterDeclaration p => new AstNode?[] { p.Name, p.Type },
        AstExpressionStatement s => new[] { s.Expression },
        AstLeaf => Array.Empty<AstNode?>(),
        _ => node.Children
    };
}
