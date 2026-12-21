// Checks the flags of a command line against the ones a verb knows.
namespace Ara3D.Geometry.Navigation;

/// <summary>Rejects what a verb would otherwise ignore: an unknown flag (a misspelling) and a valued flag with
/// no value after it. Arguments that are not flags, such as the value of a valued flag, pass.</summary>
public static class CommandFlags
{
    /// <summary>Throws <see cref="ArgumentException"/> naming the first bad flag and the known ones.</summary>
    public static void Check(string verb, IReadOnlyList<string> args, IReadOnlyCollection<string> valued, IReadOnlyCollection<string> switches)
    {
        for (var i = 1; i < args.Count; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--"))
                continue;
            if (valued.Contains(arg))
            {
                if (i + 1 >= args.Count)
                    throw new ArgumentException($"{verb}: {arg} needs a value.");
                i++;
            }
            else if (!switches.Contains(arg))
                throw new ArgumentException($"{verb}: unknown flag {arg}. Known: {string.Join(" ", valued.Concat(switches).Order())}");
        }
    }
}
