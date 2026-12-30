// Gives each function a key that is the same exactly when its compiled code would be.
using System.Security.Cryptography;
using System.Text;
using Ara3D.Geometry.FlatIr;

namespace Ara3D.Geometry.LlvmWriter;

/// <summary>
/// The key of a function is a hash of its text with the names of its callees replaced by their keys, and of everything
/// else that decides the code: the target, the passes, the tools, and this printer. Functions are pure and hold no global
/// state, so nothing else can. An edit therefore changes the keys of the function and of all that call it, and no others.
/// </summary>
public static class FunctionKeys
{
    /// <summary>The key of every function of a module, by name.</summary>
    /// <param name="settings">All that decides the code besides the program.</param>
    public static IReadOnlyDictionary<string, string> Of(FlatModule module, string settings)
    {
        // Every build of an assembly has its own id, so a change of the printer, or of the effects it prints, needs no version number to
        // be raised.
        var context = Hash($"{typeof(FunctionKeys).Module.ModuleVersionId}\n{typeof(FlatModule).Module.ModuleVersionId}\n{settings}");
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in FlatCallGraph.Groups(module))
        {
            // Functions that call each other have no key yet when they are hashed. They stand for each other by position.
            var position = group.Functions.Select((f, i) => (f.Name, i)).ToDictionary(p => p.Name, p => p.i, StringComparer.Ordinal);
            var text = string.Concat(group.Functions.Select(f => f.ToText(
                f.IsEntry ? "entry" : "function", callee => position.TryGetValue(callee, out var i) ? $"${i}" : keys[callee])));
            var shared = Hash(context + text);
            foreach (var (name, i) in position)
                keys.Add(name, Hash($"{shared}{i}"));
        }
        return keys;
    }

    public static string Hash(string text)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)), 0, 16).ToLowerInvariant();
}
