// Computes the body-shape fact tables: a normalised structural hash per method body and per large subtree.
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Navigation;

/// <summary>One method body. <see cref="Hash"/> is a 64-bit hash (16 hex digits) of the body with local
/// names (parameters, lambda parameters, variables, match binders) replaced by their binding order and
/// literals by their kind; called names, operators, field names and type names stay. Comments,
/// whitespace and parentheses do not matter. <see cref="Nodes"/> counts syntax nodes,
/// <see cref="DistinctCalls"/> the distinct names called (functions and operators). Lines are 1-based.
/// <see cref="LooseHash"/> is the second, looser family: the same normalisation, but every called function name
/// (a call written with an argument list) is replaced by the number of its first occurrence among the called
/// names of the body, and likewise every type name and every match case name, so two bodies that differ only
/// in which helpers or types they use (a consistent renaming) share it; operators, field names (accesses
/// without an argument list), match structure and literals stay. <see cref="Callees"/> and <see cref="Types"/>
/// list those names in first-occurrence order (at most 16 each), which is
/// what a reader needs to say "identical except F becomes G". Two functions with equal <see cref="Hash"/> have
/// equal <see cref="LooseHash"/>. Boolean literals keep their value in both hashes, and <c>c ? true : e</c> and
/// <c>c ? e : false</c> hash as <c>c || e</c> and <c>c &amp;&amp; e</c>.</summary>
public sealed record BodyShape(int DefinitionId, string Hash, int Nodes, int DistinctCalls, int BeginLine, int EndLine,
    string LooseHash = "", IReadOnlyList<string>? Callees = null, IReadOnlyList<string>? Types = null);

/// <summary>A proper subtree of a method body with at least the floor's node count. The hash renames locals
/// by first occurrence inside the subtree, so the same fragment hashes alike in different functions.
/// <see cref="Ordinal"/> numbers the subtrees of one definition in pre-order from 0: a subtree comes
/// before every subtree inside it, and otherwise in source order. <see cref="LooseHash"/>,
/// <see cref="Callees"/> and <see cref="Types"/> are as in <see cref="BodyShape"/>, numbered inside the subtree
/// (at most 6 names each).</summary>
public sealed record BodySubtree(int DefinitionId, int Ordinal, int BeginLine, int EndLine, int Nodes, string Hash,
    string LooseHash = "", IReadOnlyList<string>? Callees = null, IReadOnlyList<string>? Types = null);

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

    public const int ShapeNameLimit = 16;
    public const int SubtreeNameLimit = 6;

    private sealed record Node(int Start, int End, bool Reported);

    /// <summary>A token that has a loose form: Kind is 'c' (called function), 't' (type) or 'a' (match case);
    /// Pattern is the token text with {0} where the number goes.</summary>
    private sealed record Named(char Kind, string Name, string Pattern);

    private readonly List<ulong> _tokens = new();
    private readonly List<int> _locals = new();
    private readonly List<int> _lines = new();
    private readonly List<Named?> _named = new();
    private string? _pendingCallee;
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
        return new BodyShape(definitionId, Hex(Hash(0, _tokens.Count, firstOccurrence: false, loose: false)), _tokens.Count, _called.Count, begin, end,
            Hex(Hash(0, _tokens.Count, firstOccurrence: false, loose: true)),
            NamesIn(0, _tokens.Count, 'c', ShapeNameLimit), NamesIn(0, _tokens.Count, 't', ShapeNameLimit));
    }

    public IEnumerable<BodySubtree> Subtrees(int definitionId, int floor)
    {
        var ordinal = 0;
        // _nodes is in post-order (a node follows its children); outer first among equal starts gives pre-order.
        var preorder = _nodes.Select((n, i) => (n, i))
            .Where(t => t.n.Reported && t.n.End - t.n.Start >= floor && t.n.End - t.n.Start < _tokens.Count)
            .OrderBy(t => t.n.Start).ThenByDescending(t => t.n.End).ThenByDescending(t => t.i)
            .Select(t => t.n);
        foreach (var node in preorder)
        {
            var (begin, end) = Lines(node.Start, node.End);
            yield return new BodySubtree(definitionId, ordinal++, begin, end, node.End - node.Start,
                Hex(Hash(node.Start, node.End, firstOccurrence: true, loose: false)),
                Hex(Hash(node.Start, node.End, firstOccurrence: true, loose: true)),
                NamesIn(node.Start, node.End, 'c', SubtreeNameLimit), NamesIn(node.Start, node.End, 't', SubtreeNameLimit));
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
        var (tag, kids) = Canonical(node);
        var local = node is AstIdentifier id && _localIds.TryGetValue(id.Text, out var n) ? n : -1;
        Add(local >= 0 ? LocalTag : Fnv(tag ?? Tag(node, kids.Count)), local, node, local >= 0 ? null : NamedOf(node, kids.Count));
        NoteCall(node, tag);
        foreach (var kid in kids)
            Emit(kid);
        _nodes.Add(new Node(start, _tokens.Count, node is not (AstIdentifier or AstExpressionStatement) && !(node is AstBlock { Statements.Count: 1 })));
    }

    /// <summary>The tag and children a node hashes as. A conditional with a literal arm is the Boolean operator
    /// it spells (<c>c ? true : e</c> is <c>c || e</c>, <c>c ? e : false</c> is <c>c &amp;&amp; e</c>); every other
    /// node keeps its own tag (null here) and children.</summary>
    private static (string? Tag, List<AstNode> Kids) Canonical(AstNode node)
    {
        if (node is AstConditional { Condition: { } c, IfTrue: { } t, IfFalse: { } f })
        {
            if (IsBoolean(t, true))
                return ("op:||/2", new List<AstNode> { c, f });
            if (IsBoolean(f, false))
                return ("op:&&/2", new List<AstNode> { c, t });
        }
        return (null, Kids(node).Where(k => k != null).Select(k => k!).ToList());
    }

    private static bool IsBoolean(AstNode node, bool value)
    {
        while (node is AstParenthesized p)
            node = p.Inner;
        return node is AstConstant { TypeEnum: LiteralTypesEnum.Boolean, Value: bool b } && b == value;
    }

    /// <summary>The loose form of a node's token, when it has one: a called function name (the head of a call
    /// with an argument list), a type name other than a type variable's, or a match case name.</summary>
    private Named? NamedOf(AstNode node, int arity)
    {
        if (node is AstIdentifier && _pendingCallee != null)
        {
            var name = _pendingCallee;
            _pendingCallee = null;
            return new Named('c', name, "callee#{0}");
        }
        return node switch
        {
            AstTypeNode t when !t.Name.Text.StartsWith('$') => new Named('t', t.Name.Text, $"type#{{0}}/{arity}"),
            AstMatchArm arm => new Named('a', arm.CaseName.Text, $"arm#{{0}}/{arity}"),
            _ => null
        };
    }

    private void Add(ulong token, int local, AstNode node, Named? named)
    {
        _tokens.Add(token);
        _locals.Add(local);
        _named.Add(named);
        var line = Span.From(node).BeginLine;
        _lines.Add(line < 0 ? -1 : line + 1);
    }

    /// <summary>The distinct names of one kind inside [start, end), in first-occurrence order, at most
    /// <paramref name="limit"/> of them.</summary>
    private IReadOnlyList<string> NamesIn(int start, int end, char kind, int limit)
        => Enumerable.Range(start, end - start).Select(i => _named[i]).Where(x => x != null && x.Kind == kind)
            .Select(x => x!.Name).Distinct().Take(limit).ToList();

    private void NoteCall(AstNode node, string? canonicalTag)
    {
        if (canonicalTag != null)
            _called.Add(canonicalTag.Substring(3, 2));
        else if (node is AstBinaryOp op)
            _called.Add(op.Op);
        else if (node is AstInvoke { Function: AstIdentifier f } inv && !_localIds.ContainsKey(f.Text))
        {
            _called.Add(f.Text);
            if (inv.HasArgList)
                _pendingCallee = f.Text;
        }
    }

    private (int Begin, int End) Lines(int start, int end)
    {
        var lines = Enumerable.Range(start, end - start).Select(i => _lines[i]).Where(l => l > 0).ToList();
        return lines.Count == 0 ? (0, 0) : (lines.Min(), lines.Max());
    }

    private ulong Hash(int start, int end, bool firstOccurrence, bool loose)
    {
        var rename = new Dictionary<int, int>();
        var numbers = new Dictionary<(char Kind, string Name), int>();
        var h = 14695981039346656037UL;
        for (var i = start; i < end; i++)
        {
            var t = _tokens[i];
            if (loose && _named[i] is { } named)
            {
                if (!numbers.TryGetValue((named.Kind, named.Name), out var number))
                    numbers[(named.Kind, named.Name)] = number = numbers.Count(x => x.Key.Kind == named.Kind);
                t = Fnv(named.Pattern.Replace("{0}", number.ToString()));
            }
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
        AstConstant { TypeEnum: LiteralTypesEnum.Boolean } c => "lit:Boolean:" + c.Value,
        AstConstant c => "lit:" + c.TypeEnum,
        AstLeaf l => "leaf:" + l.Text,
        AstBinaryOp op => $"op:{op.Op}/{arity}",
        AstInvoke inv => $"call{(inv.HasArgList ? "()" : "")}/{arity}{Names(inv.ArgumentNames)}",
        AstNew { ArgumentNames: not null } n => $"{nameof(AstNew)}/{arity}{Names(n.ArgumentNames)}",
        AstTypeNode t => $"type:{(t.Name.Text.StartsWith('$') ? "$" : t.Name.Text)}/{arity}",
        AstMatchArm arm => $"arm:{arm.CaseName.Text}/{arity}",
        AstParameterDeclaration => $"param/{arity}",
        _ => $"{node.GetType().Name}/{arity}"
    };

    private static string Names(IReadOnlyList<AstIdentifier?>? names)
        => names == null ? "" : ":" + string.Join(",", names.Select(n => n?.Text));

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
        AstForEach f => new[] { f.Element, f.Collection, f.Body },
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
