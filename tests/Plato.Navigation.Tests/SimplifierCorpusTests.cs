// Checks simplification over representative source programs.
using System.Text.Json;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

/// <summary>The rewrite is only worth anything if it is meaning-preserving, so the gate is the
/// forward stdlib itself: apply every edit the <see cref="Simplifier"/> proposes across the whole
/// corpus, re-parse and re-resolve, and require that nothing got worse. A rule that ever produces
/// unparseable or unresolvable source fails here rather than in someone's editor.</summary>
[TestFixture]
public static class SimplifierCorpusTests
{
    /// <summary>Collapse guard, not a file count: it replaces the old "the corpus must hold
    /// something simplifiable" assertion, which stopped being true once every edit the rules propose
    /// had been applied by hand. An empty edit set is the healthy state for a tidy library; an empty
    /// CORPUS is the failure this test has to notice. Sits far below the real corpus so ordinary
    /// growth or consolidation never trips it.</summary>
    private const int MinCorpusFiles = 100;

    private static readonly Lazy<IReadOnlyList<ParsedFile>> Parsed
        = new(() => CheckSupport.Parse(Corpus.Index.Snapshot, new ParseCache()));

    private static IReadOnlyList<ParsedFile> Fixed(params string[] codes)
    {
        var texts = Simplifier.Fix(Parsed.Value, (e, _) => codes.Length == 0 || codes.Contains(e.Code));
        return new ParseCache().ParseAll(Parsed.Value.Select(f => texts.TryGetValue(f.File.Path.ToString()!, out var text)
            ? new SourceFile(f.File.Id, f.File.Path, text) : f.File).ToList());
    }

    private static IReadOnlyList<string> Problems(IReadOnlyList<ParsedFile> files)
    {
        var compilation = CheckSupport.Compile(files);
        return compilation.SymbolFactory.Errors.Select(e => e.Message)
            .Concat(compilation.CompletedCompilation
                ? TypeFindings.Check(compilation).Select(t => $"{t.File} {t.Function} {t.Code} {t.Message}")
                : new[] { "the compilation did not complete" }).ToList();
    }

    /// <summary>Applies every edit until none is left, then resolves and type-checks the result.</summary>
    [Test, Category("Slow")]
    public static void SimplifiedCorpusStillCompiles()
    {
        Assert.That(Parsed.Value.Count, Is.GreaterThan(MinCorpusFiles), "the corpus collapsed; every assertion below would pass vacuously");
        var after = Fixed();
        Assert.That(Problems(after), Is.EqualTo(Problems(Parsed.Value)));
        Assert.That(Simplifier.Check(after).Where(e => e.Applicable), Is.Empty, "a second run must find nothing to apply");
    }

    /// <summary>The stdlib's ratchet: new code adds no text the simplifier would shorten.</summary>
    [Test]
    public static void CompactEditsDoNotGrow()
    {
        using var policy = JsonDocument.Parse(File.ReadAllText(Path.Combine(Corpus.RepoRoot.Value, "stdlib", "verification.json")));
        var allowed = policy.RootElement.GetProperty("ratchets").GetProperty("compact").GetProperty("ceiling").GetInt32();
        var edits = Simplifier.Check(Parsed.Value).Where(e => e.Applicable).ToList();
        Assert.That(edits.Count, Is.LessThanOrEqualTo(allowed),
            "The simplifier can shorten more than stdlib/verification.json allows. Run 'simplify --write --changed --root stdlib'; see docs/plato-style.md.");
    }

    /// <summary>An operator and its name parse to the same call, and parentheses are not part of the program, so
    /// these two rules must leave the syntax tree as it was. This also holds <see cref="ExprReader"/> to the
    /// compiler's own grouping of operators.</summary>
    [Test]
    public static void OperatorsAndTablesKeepTheSyntaxTree()
    {
        var after = Fixed(Simplifier.NamedOperator, Simplifier.NestedLastBranch);
        foreach (var (a, b) in after.Zip(Parsed.Value))
            Assert.That(Bodies(a), Is.EqualTo(Bodies(b)), a.File.Path);
    }

    private static IReadOnlyList<string> Bodies(ParsedFile file)
        => file.Ast!.Types.SelectMany(t => t.Members.OfType<AstMethodDeclaration>()).Select(m => $"{m.Name.Text}: {Shape(m.Body)}").ToList();

    /// <summary>The tree as text, without parentheses, with operators as the calls they stand for, and with the
    /// identities the rules rely on taken: `!(a == b)` is `a != b`, `!!a` is `a`, and `0 - n` is `-n`.</summary>
    private static string Shape(AstNode? node)
        => node switch
        {
            null => "",
            AstParenthesized p => Shape(p.Inner),
            AstBinaryOp { Op: "-", Left: AstConstant { TypeEnum: LiteralTypesEnum.Integer } zero } b when $"{zero.Value}" == "0" => $"Negative({Shape(b.Right)})",
            AstBinaryOp b => Call(Operators.BinaryOperatorToName(b.Op), Shape(b.Left), Shape(b.Right)),
            AstInvoke i => Call(Shape(i.Function), i.Arguments.Select(Shape).ToArray()),
            AstArrayLiteral a => Call("[]", a.Nodes.Select(Shape).ToArray()),
            AstLeaf l => l.Text,
            AstConstant c => c.ToString()!,
            _ => $"{node.GetType().Name}({string.Join(",", node.Children.Select(Shape))})"
        };

    private static string Call(string name, params string[] arguments)
        => name == "Not" && arguments[0].StartsWith("Equals(") ? "Not" + arguments[0]
            : name == "Not" && arguments[0].StartsWith("NotEquals(") ? arguments[0][3..]
            : name == "Not" && arguments[0].StartsWith("Not(") ? arguments[0][4..^1]
            : $"{name}({string.Join(",", arguments)})";

    /// <summary>plato-404: SIM001 once stripped the type name from tuples in match arms and
    /// conditional branches, which type-check against their SIBLINGS rather than against the declared
    /// return type — six CHK101 errors in three functions. The corpus is the regression test: no
    /// SIM001 edit anywhere in it may land inside a branch. (SIM002 may and does — a named constant
    /// carries the type wherever it stands.)</summary>
    [Test]
    public static void ConstructorNamesAreOnlyDroppedInResultPosition()
    {
        var parsed = Parsed.Value;
        var branches = parsed.Where(f => f.Ast != null)
            .ToDictionary(f => f.File.Path.ToString()!, f => Branches(f.Ast!).ToList());

        var inside = Simplifier.Check(parsed)
            .Where(e => e.Code == Simplifier.RedundantConstructor)
            .Where(e => branches[e.File].Any(b => e.Begin >= b.Begin && e.End <= b.End))
            .Select(e => $"{e.File}:{e.Line} {e.Before}")
            .ToList();

        Assert.That(inside, Is.Empty, "a tuple in a branch does not unify with the named type its siblings carry");
    }

    /// <summary>Every expression whose type comes from unification with a sibling rather than from
    /// the enclosing signature: a match arm's body and both arms of a conditional.</summary>
    private static IEnumerable<Span> Branches(AstNode node)
        => node.GetAllDescendants().SelectMany(n => n switch
        {
            AstMatchArm arm => new[] { Span.From(arm.Body) },
            AstConditional c => new[] { Span.From(c.IfTrue), Span.From(c.IfFalse) },
            _ => Array.Empty<Span>()
        }).Where(s => s.HasValue);
}
