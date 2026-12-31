// Remembers which library a program became, so that a program that did not change is not even read by the compiler.
using System.Text;

namespace Ara3D.Geometry.LlvmWriter;

/// <summary>
/// Records in a function cache's folder: for each program that was built, the name of its library. A record holds for ever, because its key
/// has everything that decides the library. Several builds may read and add records at once.
/// </summary>
public sealed class ProgramRecords(string cacheFolder)
{
    /// <summary>The key of a program.</summary>
    /// <param name="settings">All that decides the library besides the program: the compiler, the tools and their options.</param>
    /// <param name="sources">The texts of the files, in the order in which the compiler gets them.</param>
    public static string Key(string settings, IReadOnlyList<string> roots, IReadOnlyList<string> sources)
        // Each part is hashed first, so that text cannot move from one part to the next and leave the key as it was.
        => FunctionKeys.Hash(string.Join("\n", new[] { settings, string.Join("\n", roots) }.Concat(sources).Select(FunctionKeys.Hash)));

    /// <summary>Stands for a compiler: the names, sizes and times of the assemblies in its folder, and the version of .NET.</summary>
    public static string CompilerIn(string folder)
        => string.Join("\n", new DirectoryInfo(folder).GetFiles("*.dll").OrderBy(f => f.Name, StringComparer.Ordinal)
            .Select(f => $"{f.Name} {f.Length} {f.LastWriteTimeUtc.Ticks}").Prepend(Environment.Version.ToString()));

    /// <summary>The library of the program, or null if there is no record or the library is gone.</summary>
    public string? Find(string key)
    {
        var record = FileOf(key);
        if (!File.Exists(record))
            return null;
        var library = Path.Combine(cacheFolder, File.ReadAllText(record, Encoding.UTF8));
        return File.Exists(library) ? Path.GetFullPath(library) : null;
    }

    /// <summary>Records a library. If another build holds the record at that moment, nothing is recorded, which costs one more build later.</summary>
    /// <param name="library">A library in the folder of the cache.</param>
    public void Add(string key, string library)
    {
        // Moved into place, so that nobody reads half a record.
        var temporary = $"{FileOf(key)}.{Guid.NewGuid():N}";
        File.WriteAllText(temporary, Path.GetFileName(library), Encoding.UTF8);
        try
        {
            File.Move(temporary, FileOf(key), true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            File.Delete(temporary);
        }
    }

    private string FileOf(string key) => Path.Combine(cacheFolder, key + ".program");
}
