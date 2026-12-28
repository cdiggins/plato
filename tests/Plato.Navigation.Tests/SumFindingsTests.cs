// Checks that TypeFindings reports malformed sum types and matches, each at its line in the source.
using System.Text.RegularExpressions;
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class SumFindingsTests
{
    private static string Corpus([System.Runtime.CompilerServices.CallerFilePath] string source = "")
        => Path.Combine(Path.GetDirectoryName(source)!, "..", "plato-test-sum");

    private static IReadOnlyList<TypeFinding> SumErrors(string fixture)
    {
        var path = Path.GetFullPath(Path.Combine(Corpus(), fixture));
        var snapshot = SourceSnapshot.FromTexts(new Dictionary<FilePath, string> { [new FilePath(path)] = File.ReadAllText(path) });
        return TypeFindings.Check(CheckSupport.Compile(snapshot, new ParseCache())).Where(t => t.Code.StartsWith("CHK3")).ToList();
    }

    [TestCase("missing-case", "First")]
    [TestCase("unknown-case", "Describe")]
    [TestCase("duplicate-case", "Describe")]
    [TestCase("wrong-binder-arity", "ControlOf")]
    [TestCase("match-non-sum", "ComponentSum")]
    [TestCase("duplicate-case-names", "Bad")]
    public void Each_malformed_fixture_gives_its_code_at_the_declaration_it_names(string fixture, string name)
    {
        var file = Path.Combine("negatives", fixture + ".plato");
        var lines = File.ReadAllLines(Path.Combine(Corpus(), file));
        var error = SumErrors(file).Single();
        Assert.That(error.Code, Is.EqualTo(Regex.Match(lines[0], @"CHK\d+").Value));
        Assert.That(error.Function, Is.EqualTo(name));
        Assert.That(error.File, Does.EndWith(fixture + ".plato"));
        Assert.That(lines[error.Line - 1], Does.Contain(error.Code == "CHK305" ? "type Bad" : "match"));
    }

    [TestCase("nested-match.plato")]
    [TestCase("match-expression.plato")]
    [TestCase("option.plato")]
    public void A_well_formed_fixture_gives_none(string file)
        => Assert.That(SumErrors(file), Is.Empty);
}
