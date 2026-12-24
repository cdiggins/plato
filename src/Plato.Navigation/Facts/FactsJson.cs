// Reads and writes fact tables as JSON lines, one table per file, plus a header file.
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ara3D.Geometry.Navigation;

/// <summary>Raised when a facts directory was written by a newer schema than this reader knows.</summary>
public sealed class FactsVersionException : Exception
{
    public FactsVersionException(int found, int supported)
        : base($"Facts schema version {found} is newer than the supported version {supported}; rebuild the reader.") { }
}

/// <summary>The schema version and file names of a facts directory. The reader ignores files it does
/// not know and properties it does not know, so a later chunk may add a table or a property without
/// raising <see cref="Version"/>; raise it only when an existing record changes meaning.</summary>
public static class FactsSchema
{
    public const int Version = 1;

    public const string HeaderFile = "header.json";
    public const string Files = "files";
    public const string Definitions = "definitions";
    public const string Signatures = "signatures";
    public const string Fields = "fields";
    public const string SumCases = "sumcases";
    public const string Types = "types";
    public const string References = "references";

    public static string TablePath(string directory, string table) => Path.Combine(directory, table + ".jsonl");
}

/// <summary>JSON lines and the one set of serializer options every facts and findings file uses:
/// camelCase names, enums as strings, nulls omitted, unknown properties ignored on read.</summary>
public static class JsonLines
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static void Write<T>(string path, IEnumerable<T> rows)
        => WriteObjects(path, rows.Select(r => (object)r!));

    /// <summary>Rows are written with their run-time type, so a table of mixed subclasses round trips.</summary>
    public static void WriteObjects(string path, IEnumerable<object> rows)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(false)) { NewLine = "\n" };
        foreach (var row in rows)
            writer.WriteLine(JsonSerializer.Serialize(row, row.GetType(), Options));
    }

    public static IEnumerable<T> Read<T>(string path)
    {
        foreach (var line in File.ReadLines(path))
            if (line.Length > 0)
                yield return JsonSerializer.Deserialize<T>(line, Options)
                             ?? throw new FormatException($"Empty row in {path}");
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
}
