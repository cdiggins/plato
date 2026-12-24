// Reuses parsed syntax trees according to source path and content hash.
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler.Utilities;
using Ara3D.Parakeet.Grammars;

namespace Ara3D.Geometry.Navigation;

/// <summary>Per-file AST cache — the only optimization v2 needs (§6). Parsing is ~97% of a build
/// and is per-file and independent; binding is whole-program and is always rerun in full.
///
/// The key is (path, content hash), not the content hash alone. Every <see cref="AstNode"/> carries
/// a range whose file path comes from the <c>ParserInput</c> used at parse time, so reusing an AST
/// across two files with identical text would silently attribute every span to the wrong file.</summary>
public sealed class ParseCache
{
    private readonly Dictionary<Key, Entry> _entries = new();

    public int Hits { get; private set; }
    public int Misses { get; private set; }
    public int Count => _entries.Count;

    public ParsedFile Parse(SourceFile file)
    {
        var key = KeyOf(file);
        if (_entries.TryGetValue(key, out var entry))
        {
            Hits++;
            return new ParsedFile(file, entry.Ast, entry.ParseErrors);
        }

        Misses++;
        var parsed = BoundSnapshot.ParseFile(file);
        _entries[key] = new Entry(parsed.Ast, parsed.ParseErrors);
        return parsed;
    }

    /// <summary>Equal to calling <see cref="Parse"/> on each file in turn; the files the cache lacks are parsed on
    /// several threads.</summary>
    public IReadOnlyList<ParsedFile> ParseAll(IReadOnlyList<SourceFile> files)
    {
        var missing = files.Where(f => !_entries.ContainsKey(KeyOf(f))).ToList();
        if (missing.Count < 2)
            return files.Select(Parse).ToList();

        // The grammar fills a shared Dictionary with each rule on first use, which only one thread may do.
        _ = PlatoGrammar.Instance.GetRules().ToList();
        foreach (var parsed in OrderedParallel.Map(missing, BoundSnapshot.ParseFile))
        {
            Misses++;
            _entries[KeyOf(parsed.File)] = new Entry(parsed.Ast, parsed.ParseErrors);
        }
        Hits += files.Count - missing.Count;
        return files.Select(f => (File: f, Entry: _entries[KeyOf(f)]))
            .Select(x => new ParsedFile(x.File, x.Entry.Ast, x.Entry.ParseErrors)).ToList();
    }

    /// <summary>Drops every entry the snapshot no longer uses. Without it an editing session that
    /// rewrites one file repeatedly keeps every intermediate version alive.</summary>
    public void Retain(SourceSnapshot snapshot)
        => Retain(snapshot.Files);

    /// <summary>Drops every entry none of these files uses; the files may come from several
    /// programs, and the same path may appear with different texts.</summary>
    public void Retain(IEnumerable<SourceFile> files)
    {
        var live = files.Select(KeyOf).ToHashSet();
        foreach (var key in _entries.Keys.Where(k => !live.Contains(k)).ToList())
            _entries.Remove(key);
    }

    public void ResetCounters() => (Hits, Misses) = (0, 0);

    private static Key KeyOf(SourceFile file)
        => new(SourceSnapshot.PathKey(file.Path), file.ContentHash);

    private readonly record struct Key(string Path, string ContentHash);

    private sealed record Entry(AstFile? Ast, IReadOnlyList<string> ParseErrors);
}
