// Keeps compiled functions on disk, by key.
namespace Ara3D.Geometry.LlvmWriter;

/// <summary>A function in an object file: its key, and those of the functions it calls.</summary>
public sealed record CachedFunction(string Key, IReadOnlyList<string> Callees);

/// <summary>
/// A folder of object files, and an index that says which functions each has. Nothing is ever changed or removed, so a build can be
/// interrupted at any point, and going back to an earlier program finds its functions still there. The folder is locked
/// until the cache is disposed.
/// </summary>
public sealed class FunctionCache : IDisposable
{
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    // Every key is in one file only, and every callee of a function in a file is in some file. So any files that hold what a program
    // needs, together with the files that those need, can be linked.
    private readonly Dictionary<string, IReadOnlyList<CachedFunction>> _files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _fileOf = new(StringComparer.Ordinal);
    private readonly FileStream _lock;

    public string Folder { get; }

    /// <summary>Opens a folder, which is made if it is not there. Waits if another build is using it.</summary>
    /// <exception cref="IOException">Another build used it for too long.</exception>
    public FunctionCache(string folder)
    {
        Folder = Directory.CreateDirectory(folder).FullName;
        _lock = Lock(Path.Combine(Folder, "lock"));
        if (!File.Exists(Index))
            return;
        // The newest first. An older file with a function that a newer one has as well was given up for some reason.
        foreach (var (file, functions) in File.ReadLines(Index).Select(Parse).Reverse())
            if (functions.Count > 0 && File.Exists(Path.Combine(Folder, file)) && !_files.ContainsKey(file) && functions.All(f => !_fileOf.ContainsKey(f.Key)))
                Enter(file, functions);
        while (_files.Where(f => f.Value.Any(x => x.Callees.Any(c => !_fileOf.ContainsKey(c)))).Select(f => f.Key).ToList() is { Count: > 0 } incomplete)
            foreach (var file in incomplete)
            {
                foreach (var f in _files[file])
                    _fileOf.Remove(f.Key);
                _files.Remove(file);
            }
    }

    private string Index => Path.Combine(Folder, "index.txt");

    private static FileStream Lock(string file)
    {
        for (var start = DateTime.UtcNow; ; Thread.Sleep(50))
            try
            {
                return new(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (DateTime.UtcNow - start > LongestWait)
                    throw new IOException($"Another build is still using the function cache {Path.GetDirectoryName(file)}. Give this one a folder of its own.", e);
            }
    }

    // A line is a file, its functions as key:callee,callee and a dot, which shows that the line was written whole. Of any other line nothing is used.
    private static (string File, IReadOnlyList<CachedFunction> Functions) Parse(string line)
        => line.Split(' ') is [var file, .. var functions, "."] && functions.All(f => f.Count(c => c == ':') == 1)
            ? (file, functions.Select(f => f.Split(':')).Select(f => new CachedFunction(f[0], f[1].Split(',', StringSplitOptions.RemoveEmptyEntries))).ToList())
            : ("", Array.Empty<CachedFunction>());

    private void Enter(string file, IReadOnlyList<CachedFunction> functions)
    {
        _files.Add(file, functions);
        foreach (var f in functions)
            _fileOf.Add(f.Key, file);
    }

    public bool Has(string key) => _fileOf.ContainsKey(key);

    /// <summary>The object files to link for some functions: those that hold them, and those that these files need.</summary>
    public IReadOnlyList<string> FilesFor(IEnumerable<string> keys)
    {
        var files = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>(keys);
        while (pending.TryPop(out var key))
            if (files.Add(_fileOf[key]))
                foreach (var callee in _files[_fileOf[key]].SelectMany(f => f.Callees))
                    pending.Push(callee);
        return files.Order(StringComparer.Ordinal).Select(f => Path.Combine(Folder, f)).ToList();
    }

    /// <summary>Adds an object file that <paramref name="write"/> makes at the path it is given. Several threads may add files.</summary>
    public void Add(IReadOnlyList<CachedFunction> functions, Action<string> write)
    {
        var name = $"{FunctionKeys.Hash(string.Concat(functions.Select(f => f.Key)))}.obj";
        var temporary = Path.Combine(Folder, $"{name}.{Guid.NewGuid():N}");
        write(temporary);
        File.Move(temporary, Path.Combine(Folder, name), true);
        lock (_files)
        {
            // The line break comes first, in case the last line was cut short.
            File.AppendAllText(Index, $"\n{name} {string.Join(" ", functions.Select(f => $"{f.Key}:{string.Join(",", f.Callees)}"))} .");
            Enter(name, functions);
        }
    }

    public void Dispose() => _lock.Dispose();
}
