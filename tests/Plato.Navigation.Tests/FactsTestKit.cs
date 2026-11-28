// Builds small synthetic source trees into Facts so a detector test needs no files on disk.
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;

namespace Plato.Navigation.Tests;

/// <summary>The test helper the "Adding a detector" walkthrough points to. Source text goes through the
/// same parse, bind, index and facts build as the facts verb, with no disk access.</summary>
public static class FactsTestKit
{
    /// <summary>A minimal standard library: the primitives the other sources name. Put it in a root
    /// labelled "std" so it is not mistaken for the consumer's code.</summary>
    public const string Primitives = """
        primitive Number { }
        primitive Boolean { }
        """;

    /// <summary>Each file is (path, text) where the path's first segment is its root label:
    /// <c>("lib/shapes.plato", "...")</c> is file <c>shapes.plato</c> of root <c>lib</c>. A path with no
    /// folder goes to root "src". Roots are the distinct first segments, each with the path of its label.
    /// The body-shape contributors are on, so <c>facts.Table&lt;BodyShape&gt;(BodyShapes.ShapeTable)</c> and the
    /// subtree table are filled as the facts verb fills them.</summary>
    public static Facts FromSources(params (string Path, string Text)[] files)
    {
        var normalized = files.Select(f => (Path: f.Path.Contains('/') ? f.Path : "src/" + f.Path, f.Text)).ToList();
        var roots = normalized.Select(f => f.Path.Split('/')[0]).Distinct().Select(l => new FactsRoot(l, l)).ToList();
        return FromSources(roots, normalized.ToArray());
    }

    /// <summary>Explicit roots, for a test of how files are assigned to nested or overlapping roots.</summary>
    public static Facts FromSources(IReadOnlyList<FactsRoot> roots, params (string Path, string Text)[] files)
    {
        var snapshot = SourceSnapshot.FromTexts(files.ToDictionary(f => new FilePath(f.Path), f => f.Text));
        return FactsBuilder.Build(BoundSnapshot.Create(snapshot), roots, null, BodyShapes.Contributors());
    }

    /// <summary>Options that treat the given root labels as the consumer's and "std" as the standard library.</summary>
    public static DetectorOptions Options(params string[] consumerRoots)
        => new(consumerRoots, new[] { "std" }, new Dictionary<string, string>());

    /// <summary>Options with explicit consumer and standard-library root labels, for sources whose stdlib
    /// root is not called "std".</summary>
    public static DetectorOptions Options(IEnumerable<string> consumerRoots, IEnumerable<string> stdlibRoots)
        => new(consumerRoots.ToArray(), stdlibRoots.ToArray(), new Dictionary<string, string>());

    /// <summary>The definition with this name (and kind, when given); throws unless there is exactly one.</summary>
    public static DefinitionFact Def(this Facts facts, string name, DefKind? kind = null)
        => facts.DefinitionsNamed(name).Single(d => kind == null || d.Kind == kind);
}
