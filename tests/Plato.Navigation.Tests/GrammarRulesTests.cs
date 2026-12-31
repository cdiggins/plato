// The rules that are made before files are parsed on several threads are all that parsing uses.
using Ara3D.Geometry.AST;
using Ara3D.Parakeet;
using Ara3D.Parakeet.Grammars;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

public class GrammarRulesTests
{
    [Test]
    public void ParsingMakesNoRuleAfterThePreparation()
    {
        var grammar = new PlatoGrammar();
        GrammarRules.Reachable(grammar.StartRule);
        var made = grammar.Lookup.Count;
        var files = Directory.GetFiles(Path.Combine(Corpus.RepoRoot, "stdlib", "foundation"), "*.plato");
        foreach (var file in files)
            Assert.That(grammar.StartRule.Parse(new ParserInput(File.ReadAllText(file), file))?.AtEnd(), Is.True, file);
        Assert.That(files, Is.Not.Empty);
        Assert.That(grammar.Lookup, Has.Count.EqualTo(made));
    }

    [Test]
    public void RecursiveReferencesAreFollowed()
    {
        var grammar = new PlatoGrammar();
        var reached = GrammarRules.Reachable(grammar.StartRule).OfType<NamedRule>().Select(r => r.Name).ToList();
        Assert.That(reached, Is.SupersetOf(new[] { nameof(grammar.InnerExpression), nameof(grammar.InnerStatement), nameof(grammar.InnerTypeExpr) }));
    }
}
