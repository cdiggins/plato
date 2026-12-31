// Waits for the Plato files of a folder to change.
namespace Ara3D.Geometry.NativeBenchmarks;

/// <summary>Looks at the names, sizes and times of the files again and again. Windows can also announce changes, but it may drop some when
/// there are many, and announces one save several times.</summary>
public sealed class FolderWatch(string folder)
{
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(20);
    private string _seen = "";

    /// <summary>The files now. The next <see cref="WaitForChange"/> waits for a change after this moment.</summary>
    public IReadOnlyList<string> Files()
    {
        // Taken before anyone reads the files, so that a change during a build is seen after it.
        _seen = State();
        return Find().ToList();
    }

    /// <summary>Returns when the files differ from what they were at <see cref="Files"/> and have been still for a moment.</summary>
    public void WaitForChange()
    {
        while (State() == _seen)
            Thread.Sleep(Pause);
        for (var last = ""; last != State(); Thread.Sleep(Pause))
            last = State();
    }

    private IEnumerable<string> Find()
        => Directory.GetFiles(folder, "*.plato", SearchOption.AllDirectories).Order(StringComparer.Ordinal);

    // A folder that cannot be read has a state of its own, so that its loss and its return are changes.
    private string State()
    {
        try
        {
            return string.Join("\n", Find().Select(f => new FileInfo(f)).Select(f => f.Exists ? $"{f.FullName} {f.Length} {f.LastWriteTimeUtc.Ticks}" : f.FullName));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e.GetType().Name;
        }
    }
}
