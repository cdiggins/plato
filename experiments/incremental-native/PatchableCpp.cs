// The C++ side: a base DLL of the whole program, and one small DLL per edit that replaces entries of its function table.
using System.Runtime.InteropServices;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.CppWriter;

namespace Ara3D.Geometry.IncrementalNative;

/// <summary>Not thread-safe: nothing may run in the program while a patch goes in. A patch DLL is never unloaded, since
/// a value may hold code of it, and each has its own file name, since Windows locks a loaded DLL.</summary>
public sealed unsafe class PatchableCpp
{
    private const string Workload = "plato_workload.cpp";
    private readonly MsvcToolchain _tools = new();
    private readonly CppWriter.CppWriter _writer;
    private readonly string _folder;
    private readonly string _flags;
    private void** _table;
    private delegate* unmanaged<int, double> _workload;
    private int _patches;

    public PatchableCpp(Compilation compilation, string folder, string optimization, Stages stages)
    {
        _folder = folder;
        _flags = $"/nologo /std:c++17 /EHsc /bigobj /MD {optimization}";
        Directory.CreateDirectory(folder);
        _writer = new CppWriter.CppWriter(compilation, folder, CppDialect.Cpu) { CpuOptions = CppCpuOptions.Default with { InlineCalls = false } };
        stages.Time("emit", () => _writer.WritePatchable());
        foreach (var (name, text) in _writer.Files)
            File.WriteAllText(Path.Combine(folder, name), text.ToString());
        File.WriteAllText(Path.Combine(folder, Workload), $$"""
            #include "{{CppWriter.CppWriter.PatchableHeader}}"
            extern "C" __declspec(dllexport) double plato_workload(int n) { const double sum = plato::NoiseSum(n); plato::arena_reset(); return sum; }
            """);
        File.WriteAllText(Path.Combine(folder, "pch.cpp"), $"#include \"{CppWriter.CppWriter.PatchableHeader}\"\n");

        stages.Time("precompile header", () => _tools.Run("cl", $"{_flags} /c /Yc{CppWriter.CppWriter.PatchableHeader} /Fpprogram.pch pch.cpp", folder));
        var units = _writer.Files.Keys.Where(f => f.EndsWith(".cpp") && !f.StartsWith("plato_json")).Append(Workload).ToList();
        stages.Time("compile", () => _tools.Run("cl", $"{_flags} /MP6 /c /Yu{CppWriter.CppWriter.PatchableHeader} /Fpprogram.pch {string.Join(" ", units)}", folder));
        stages.Time("link", () => _tools.Run("link", $"/nologo /DLL /INCREMENTAL:NO /OUT:base.dll pch.obj {string.Join(" ", units.Select(u => Path.ChangeExtension(u, ".obj")))}", folder));
        stages.Time("load", () =>
        {
            var library = NativeLibrary.Load(Path.Combine(folder, "base.dll"));
            _table = ((delegate* unmanaged<void**>)NativeLibrary.GetExport(library, "plato_base"))();
            _workload = (delegate* unmanaged<int, double>)NativeLibrary.GetExport(library, "plato_workload");
        });
    }

    public int FunctionsEmitted => _writer.FunctionsEmitted;
    public double Run(int n) => _workload(n);

    /// <summary>Puts the new bodies into the running program, or returns why it cannot.</summary>
    public string? Patch(IReadOnlyList<FunctionDef> changed, Stages stages)
    {
        var patch = stages.Time("emit", () => _writer.WritePatch(changed));
        if (patch.Obstacle != null)
            return patch.Obstacle;
        var name = $"patch{++_patches}";
        File.WriteAllText(Path.Combine(_folder, name + ".cpp"), patch.Source);
        stages.Time("compile", () => _tools.Run("cl", $"{_flags} /c /Yu{CppWriter.CppWriter.PatchableHeader} /Fpprogram.pch {name}.cpp", _folder));
        stages.Time("link", () => _tools.Run("link", $"/nologo /DLL /INCREMENTAL:NO /OUT:{name}.dll pch.obj {name}.obj", _folder));
        stages.Time("load", () =>
        {
            var library = NativeLibrary.Load(Path.Combine(_folder, name + ".dll"));
            ((delegate* unmanaged<void**, void>)NativeLibrary.GetExport(library, "plato_patch"))(_table);
        });
        return null;
    }
}
