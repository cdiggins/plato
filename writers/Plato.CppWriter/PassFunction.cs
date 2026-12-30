using System.Collections.Generic;
using System.Linq;

namespace Ara3D.Geometry.CppWriter;

/// <summary>
/// The callback of a pass (<see cref="CppCpuOptions.Passes"/>), written as a C++ struct that holds what the callback uses, so that the
/// program can copy it to a graphics card. prelude/plato_passes.hpp says how the program calls it.
/// </summary>
public sealed record PassFunction(
    string Name,
    IReadOnlyList<(string Type, string Name)> Captures,
    string Signature,
    string Body,
    IReadOnlyList<CppWriter.CallSite> Callees,
    string HostReason)
{
    /// <summary>The definition. A pass for a card carries the mark of functions that both machines run.</summary>
    public string Definition(bool onCard)
        => $"struct {Name}\n{{\n    static constexpr bool on_card = {(onCard ? "true" : "false")};\n"
           + string.Concat(Captures.Select(c => $"    {c.Type} {c.Name};\n"))
           + $"    {(onCard ? "PLATO_CELL " : "")}{Signature} const{Body.Replace("\n", "\n    ").TrimEnd()}\n}};\n"
           + $"template <class V> inline void visit_arrays(V& v, {Name}& x) {{ {string.Concat(Captures.Select(c => $"visit_arrays(v, x.{c.Name}); "))}(void)v; (void)x; }}\n\n";

    /// <summary>The expression that makes the value where the pass runs: the captures have the same names there.</summary>
    public string Construction
        => $"{Name}{{ {string.Join(", ", Captures.Select(c => c.Name))} }}";
}
