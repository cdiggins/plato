using System.Diagnostics;
using Ara3D.Geometry.Navigation;
using Ara3D.Utils;

namespace PlatoNavigationMcp;

/// <summary>Holds the roots and the current index. Reload builds a whole new index and swaps the
/// reference — the index is immutable, so in-flight tool calls keep reading a consistent snapshot
/// and nothing needs a lock. This is the v2 update contract, exercised by the first consumer.
///
/// Reload goes through an <see cref="IncrementalIndexer"/>, so an agent that edits one file pays
/// for reparsing that file and rebinding, not for reparsing the corpus. The indexer is guaranteed
/// to produce the same index a full rebuild would, so nothing downstream changes.</summary>
public sealed class PlatoNavigationContext
{
    private readonly IncrementalIndexer _indexer = new();
    private readonly object _reloadLock = new();
    private volatile State _state;

    public PlatoNavigationContext(IReadOnlyList<DirectoryPath> roots)
    {
        Roots = roots;
        _state = Build();
    }

    public IReadOnlyList<DirectoryPath> Roots { get; }

    public NavigationIndex Index => _state.Index;
    public long BuildMilliseconds => _state.BuildMilliseconds;
    public DateTime BuiltUtc => _state.BuiltUtc;
    public UpdateStats LastUpdate => _state.Update;

    public int ParseCacheHits => _indexer.Cache.Hits;
    public int ParseCacheMisses => _indexer.Cache.Misses;
    public int ParseCacheSize => _indexer.Cache.Count;

    /// <summary>Two concurrent reloads would otherwise interleave inside the shared parse cache.
    /// Readers are unaffected — they hold the old index until the swap.</summary>
    public NavigationIndex Reload()
    {
        lock (_reloadLock)
        {
            var next = Build();
            _state = next;
            return next.Index;
        }
    }

    /// <summary>The staleness guard (plato_check plan P2): every tool handler calls this before
    /// answering, so an agent edit is picked up without a mandatory plato_reload round trip.
    /// The disk fingerprint (path + mtime + length of every *.plato under the roots) costs a few
    /// milliseconds against ~400 files; a triggered reload is sub-second on the parse cache.
    /// Returns true when it reloaded. mtime granularity is why length rides along; a missed edge
    /// still has <see cref="Reload"/> as the manual override, and content hashes guard correctness
    /// at the ParseCache level either way.</summary>
    public bool EnsureFresh()
    {
        if (Fingerprint() == _state.Fingerprint)
            return false;
        lock (_reloadLock)
        {
            if (Fingerprint() == _state.Fingerprint)
                return false;
            _state = Build();
            return true;
        }
    }

    /// <summary>Runs work that touches the shared (non-thread-safe) parse cache under the same
    /// lock reloads take, so a check never interleaves with a rebuild inside the cache. Warm work
    /// is milliseconds; a concurrent query keeps reading the old immutable index meanwhile.</summary>
    public T WithParseCache<T>(Func<ParseCache, T> work)
    {
        lock (_reloadLock)
            return work(_indexer.Cache);
    }

    /// <summary>Accepts an absolute path, a path relative to any root, or a bare file name when it
    /// is unambiguous — an agent should not have to know how the server was launched.</summary>
    public SourceFile? ResolveFile(string path)
    {
        var direct = Index.Snapshot.Find(new FilePath(path));
        if (direct != null)
            return direct;

        var needle = path.Replace('\\', '/').TrimStart('.', '/');
        var matches = Index.Snapshot.Files
            .Where(f => f.Path.ToString()!.Replace('\\', '/').EndsWith(needle, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>Paths as an agent should see them: relative to whichever root contains them, with
    /// forward slashes, so results stay stable and short across machines.</summary>
    public string Display(int fileId)
    {
        if (fileId < 0 || fileId >= Index.Snapshot.Files.Count)
            return "";

        return Display(Index.Snapshot.Files[fileId].Path.ToString()!);
    }

    /// <summary>Same relativization for a path that arrives as text (lint/check findings carry
    /// full paths, not file ids).</summary>
    public string Display(string fullPath)
    {
        var full = fullPath.Replace('\\', '/');
        foreach (var root in Roots)
        {
            var prefix = root.FullPath.Replace('\\', '/').TrimEnd('/') + "/";
            if (full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return full[(prefix.Length - root.GetFolderName().Length - 1)..];
        }
        return full;
    }

    private State Build()
    {
        var timer = Stopwatch.StartNew();
        var fingerprint = Fingerprint();
        var index = _indexer.Update(SourceSnapshot.FromDirectories(Roots));
        timer.Stop();
        return new State(index, timer.ElapsedMilliseconds, DateTime.UtcNow, _indexer.LastUpdate, fingerprint);
    }

    /// <summary>One string over the ordered (path, mtime, length) of every *.plato under the
    /// roots. Taken BEFORE the snapshot is read in <see cref="Build"/>, so a save landing during
    /// the build makes the next query look stale (a cheap spurious reload) rather than fresh
    /// (a wrong answer).</summary>
    private string Fingerprint()
        => string.Join("\n", Roots
            .SelectMany(r => r.GetFiles("*.plato", recurse: true))
            .Select(p =>
            {
                var info = new FileInfo(p);
                return $"{SourceSnapshot.PathKey(p)}|{info.LastWriteTimeUtc.Ticks}|{info.Length}";
            })
            .OrderBy(s => s, StringComparer.Ordinal));

    private sealed record State(
        NavigationIndex Index, long BuildMilliseconds, DateTime BuiltUtc, UpdateStats Update, string Fingerprint);
}
