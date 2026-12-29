// A Plato program held in memory, whose function bodies can be edited without compiling it again.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Navigation;

namespace Ara3D.Geometry.IncrementalNative;

public sealed class PlatoSource
{
    private readonly ParseCache _parser = new();
    private readonly List<SourceFile> _files;
    private readonly List<AstNode> _trees;

    public Compilation Compilation { get; }

    public PlatoSource(IReadOnlyList<string> paths)
    {
        _files = paths.Select((p, i) => new SourceFile(i, p, File.ReadAllText(p))).ToList();
        _trees = _parser.ParseAll(_files).Select(TreeOf).ToList();
        Compilation = new Compilation(Ara3D.Logging.Logger.Null, _trees);
        if (!Compilation.CompletedCompilation)
            throw new InvalidOperationException("the program does not compile: " + Compilation.Diagnostics.FirstOrDefault());
    }

    /// <summary>Replaces the one occurrence of <paramref name="old"/> in the named file, in memory, and returns the
    /// functions whose source text changed. Throws when the edit reaches outside function bodies; the program is then
    /// unusable. The time grows with the edited file.</summary>
    public IReadOnlyList<FunctionDef> EditBody(string fileName, string old, string replacement)
    {
        var i = _files.FindIndex(f => Path.GetFileName(f.Path.ToString()) == fileName);
        var text = _files[i].Text;
        var at = text.IndexOf(old, StringComparison.Ordinal);
        if (at < 0 || text.IndexOf(old, at + 1, StringComparison.Ordinal) >= 0)
            throw new ArgumentException($"{fileName} does not contain this text exactly once: {old}");

        var file = new SourceFile(i, _files[i].Path, text[..at] + replacement + text[(at + old.Length)..]);
        var tree = TreeOf(_parser.Parse(file));
        if (Compilation.BodyOnlyObstacle(_trees[i], tree) is { } obstacle)
            throw new InvalidOperationException(obstacle);
        var before = BodyTexts();
        var resolved = Compilation.ReplaceBodies(_trees[i], tree)
            ?? throw new InvalidOperationException(Compilation.ReplaceBodiesObstacle ?? "the new bodies did not resolve");
        _files[i] = file;
        _trees[i] = tree;
        // Every body of the file was resolved again. One whose text is the same means the same: no signature changed.
        var after = BodyTexts();
        return resolved.Where(f => before[f] != after[f]).ToList();
    }

    // The compilation keeps the syntax node of a method, not of its function.
    private Dictionary<FunctionDef, string> BodyTexts()
        => Compilation.AllTypeAndLibraryDefinitions.SelectMany(t => t.Methods).Where(m => m.Function?.Body != null)
            .ToDictionary(m => m.Function, m => Compilation.GetAstNode(m).GetRange().Text);

    private static AstNode TreeOf(ParsedFile file)
        => file.Ast ?? throw new InvalidOperationException($"{file.File.Path}: {string.Join("; ", file.ParseErrors)}");
}
