// The digest verb: reads a facts directory and prints the compressed declaration listing.
using System.Text;

namespace Ara3D.Geometry.Navigation;

/// <summary>Argument parsing and output for <c>Plato.Navigation.CLI digest --facts &lt;dir&gt;</c>. The one-line
/// count summary (lines, characters, estimated tokens = characters / 4) goes to the error writer.</summary>
public static class DigestVerb
{
    public const string Usage = """
        digest --facts <dir> [--root-label L,...] [--folder PREFIX] [--kinds types,libraries,interfaces]
               [--ids 1,2] [--names A,B.F] [--where | --no-where] [--laws | --no-laws] [--no-cases]
               [--per-function] [--out file]
        """;

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        var rest = args.Length > 0 && args[0] == "digest" ? args[1..] : args;
        var values = new Dictionary<string, string>();
        var flags = new HashSet<string>();
        string[] valued = { "--facts", "--root-label", "--folder", "--kinds", "--ids", "--names", "--out" };
        string[] boolean = { "--where", "--no-where", "--laws", "--no-laws", "--no-cases", "--per-function" };
        for (var i = 0; i < rest.Length; i++)
        {
            if (valued.Contains(rest[i]) && i + 1 < rest.Length)
                values[rest[i]] = rest[++i];
            else if (boolean.Contains(rest[i]))
                flags.Add(rest[i]);
            else
                return Fail(error, $"Unknown or incomplete option: {rest[i]}");
        }

        if (!values.TryGetValue("--facts", out var directory))
            return Fail(error, "digest needs --facts <dir> (made by the facts verb).");

        DigestOptions options;
        try
        {
            options = Parse(values, flags);
        }
        catch (FormatException e)
        {
            return Fail(error, e.Message);
        }

        var lines = DigestFormatter.Format(Facts.Load(directory), options);
        var text = lines.Count == 0 ? "" : string.Join("\n", lines) + "\n";
        if (values.TryGetValue("--out", out var path))
            File.WriteAllText(path, text, new UTF8Encoding(false));
        else
            output.Write(text);
        error.WriteLine(Summary(lines.Count, text.Length));
        return 0;
    }

    public static string Summary(int lines, int characters)
        => $"digest: {lines} lines, {characters} characters, ~{characters / 4} tokens";

    private static DigestOptions Parse(IReadOnlyDictionary<string, string> values, ISet<string> flags)
    {
        var kinds = values.TryGetValue("--kinds", out var k) ? ParseKinds(k) : DigestKinds.All;
        bool? where = flags.Contains("--where") ? true : flags.Contains("--no-where") ? false : null;
        return DigestOptions.Default with
        {
            Roots = Split(values, "--root-label"),
            Folder = values.GetValueOrDefault("--folder"),
            Kinds = kinds,
            Ids = Split(values, "--ids").Select(s => int.TryParse(s, out var id) ? id : throw new FormatException($"Not an id: {s}")).ToList(),
            Names = Split(values, "--names"),
            Where = where,
            Laws = flags.Contains("--laws") && !flags.Contains("--no-laws"),
            Cases = !flags.Contains("--no-cases"),
            PerFunction = flags.Contains("--per-function")
        };
    }

    private static List<string> Split(IReadOnlyDictionary<string, string> values, string key)
        => values.TryGetValue(key, out var text)
            ? text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
            : new List<string>();

    private static DigestKinds ParseKinds(string text)
        => text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToLowerInvariant() switch
            {
                "types" or "type" => DigestKinds.Types,
                "interfaces" or "interface" => DigestKinds.Interfaces,
                "libraries" or "library" => DigestKinds.Libraries,
                _ => throw new FormatException($"Unknown kind: {s} (types, libraries, interfaces).")
            })
            .Aggregate((DigestKinds)0, (a, b) => a | b);

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine(message);
        error.WriteLine(Usage);
        return 1;
    }
}
