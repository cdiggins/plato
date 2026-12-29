// Patchable Cpu output: every function is called through a table, so one edited body is replaced by loading a small DLL.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.CppWriter.Policies;

namespace Ara3D.Geometry.CppWriter
{
    /// <summary>The C++ of an edit: one translation unit to build as a DLL, or why the edit cannot be one.</summary>
    /// <param name="Source">Exports <c>plato_patch(void** table)</c>, which puts the new bodies in the running program's
    /// table. Null when there is an <paramref name="Obstacle"/>.</param>
    /// <param name="Functions">The C++ prototypes whose bodies it replaces.</param>
    /// <param name="Obstacle">Why the program must be built whole instead; null when there is a patch.</param>
    public sealed record CppPatch(string Source, IReadOnlyList<string> Functions, string Obstacle);

    public partial class CppWriter
    {
        // The layout. Entry 0 of the table is the base program's arena; entry n >= 1 is the current body of function n.
        // Each DLL has its own `slot_table` pointer to the one table. The functions header defines each function as a jump
        // through its entry, so a patch needs neither an import library nor the base program's exports, and every caller,
        // in any DLL, reaches the newest body.
        //
        // A template has no entry: its callers hold their own copies, so a change to one needs a whole build.

        /// <summary>The file a patch must include first: a build precompiles it once and reuses it for every patch.</summary>
        public const string PatchableHeader = "plato_functions.hpp";

        private const string ArenaAccessor = "    inline ArenaState& arena_state()\n";
        private const string OwnArenaAccessor = "    inline ArenaState& own_arena_state()\n";

        private readonly Dictionary<Emitted, int> _slots = new Dictionary<Emitted, int>();
        private string _patchObstacle; // why the last patch was refused; this writer no longer matches the running program

        /// <summary>
        /// Writes the whole program in patchable form: headers, function units, and <c>plato_base.cpp</c>, which exports
        /// <c>void** plato_base()</c>, the filled table. Requires the Cpu dialect with
        /// <see cref="CppCpuOptions.Default"/> options and <see cref="CppCpuOptions.InlineCalls"/> off: several optimizations
        /// copy a body into its callers, and a copy would go on running after a patch. An option may be allowed here once it
        /// is known to make no copies. Keep the writer: <see cref="WritePatch"/> emits against its state.
        /// </summary>
        public CppWriter WritePatchable()
        {
            // Unit size and code shape are the two choices that cannot put one function's body into another.
            if (!IsCpu || CpuOptions with { UnitLines = CppCpuOptions.DefaultUnitLines, Policies = null } != CppCpuOptions.Default with { InlineCalls = false })
                throw new InvalidOperationException("Patchable output needs the Cpu dialect with default options and InlineCalls off.");
            WriteAll();
            var live = _emitted.Where(e => !e.Pruned && !e.Provided).ToList();
            foreach (var e in live.Where(e => !e.IsTemplate))
                _slots.Add(e, _slots.Count + 1);

            foreach (var name in Files.Keys.Where(IsFunctionUnit).ToList())
                Files.Remove(name);
            RedirectArena();
            Files[PatchableHeader] = new StringBuilder(PatchableFunctionsHeader(live));

            var units = Policies.Units.Partition(_slots.Keys.Select(PatchableDefinition), Banner + $"#include \"{PatchableHeader}\"\n\nnamespace plato {{\n\n",
                "} // namespace plato\n", UnitKind.Functions).ToList();
            for (var i = 0; i < units.Count; i++)
                Files[FunctionUnit(i)] = new StringBuilder(units[i]);
            Files["plato_base.cpp"] = new StringBuilder(BaseUnit());
            return this;
        }

        /// <summary>
        /// The patch for functions whose bodies <c>Compilation.ReplaceBodies</c> has replaced since
        /// <see cref="WritePatchable"/> or the last patch. An obstacle means the running program lacks the edit; later
        /// calls throw, and the caller writes the program whole with a new writer. The time grows with the edited functions and with
        /// the program's signatures, not with its bodies.
        /// </summary>
        public CppPatch WritePatch(IReadOnlyCollection<FunctionDef> replaced)
        {
            if (_slots.Count == 0 || _patchObstacle != null)
                throw new InvalidOperationException(_patchObstacle == null ? "WritePatchable has not run." : $"An earlier patch was refused: {_patchObstacle}");
            CppPatch Refuse(string why) => new CppPatch(null, Array.Empty<string>(), _patchObstacle = why);

            _mayAllocate.Clear();
            _reachesHeavy.Clear();
            var (byKey, byName) = CalleeIndex();
            var errors = TirSource.Refresh(replaced);
            if (errors.Count > 0)
                return Refuse($"type error: {errors[0].Message}");
            var patched = new List<(Emitted Function, int Slot)>();
            foreach (var function in replaced)
            {
                var emissions = _emitted.Where(e => e.Source == function && !e.Pruned).ToList();
                if (emissions.Count == 0)
                    return Refuse($"{function.Name} was not written in the running program");
                foreach (var old in emissions)
                {
                    if (old.IsTemplate)
                        return Refuse($"{function.Name} is a C++ template, which its callers have copied: {old.Prototype}");
                    var count = _emitted.Count;
                    var skipped = Skipped.Count;
                    old.Reemit();
                    if (_emitted.Count == count)
                        return Refuse(Skipped.Count > skipped ? Skipped[^1] : $"{function.Name} is no longer written");
                    var renewed = _emitted[^1];
                    _emitted.RemoveAt(_emitted.Count - 1);
                    if (renewed.Prototype != old.Prototype)
                        return Refuse($"{function.Name} has another C++ signature: {old.Prototype} became {renewed.Prototype}");
                    if (MissingCallee(renewed, byKey, byName) is { } missing)
                        return Refuse($"{function.Name} calls '{missing}', which the running program does not contain");
                    old.Definition = renewed.Definition;
                    old.Callees = renewed.Callees;
                    patched.Add((old, _slots[old]));
                }
            }

            var sb = new StringBuilder();
            sb.Append(Banner).Append($"#include \"{PatchableHeader}\"\n\nnamespace plato {{\n\n");
            foreach (var (function, _) in patched)
                sb.Append(PatchableDefinition(function)).Append('\n');
            sb.Append("} // namespace plato\n\nextern \"C\" __declspec(dllexport) void plato_patch(void** table)\n{\n    using namespace plato;\n    slot_table = table;\n");
            foreach (var (function, slot) in patched)
                sb.Append("    ").Append(FillSlot(function, slot));
            sb.Append("}\n");
            return new CppPatch(sb.ToString(), patched.Select(p => p.Function.Prototype).ToList(), null);
        }

        private static bool IsFunctionUnit(string file) => file.StartsWith("plato_functions_") && file.EndsWith(".cpp");
        private static string FunctionUnit(int i) => $"plato_functions_{i}.cpp";

        /// <summary>An array crosses DLLs, so all of them must allocate from one arena: the accessor asks the base program's.</summary>
        private void RedirectArena()
        {
            var text = Files["plato_arena.hpp"].ToString().Replace("\r\n", "\n");
            if (!text.Contains(ArenaAccessor))
                throw new InvalidOperationException("plato_arena.hpp no longer declares arena_state() as CppWriter.Patchable.cs expects.");
            var end = text.IndexOf("#endif\n", text.LastIndexOf(ArenaAccessor, StringComparison.Ordinal), StringComparison.Ordinal) + "#endif\n".Length;
            Files["plato_arena.hpp"] = new StringBuilder(text.Substring(0, end).Replace(ArenaAccessor, OwnArenaAccessor)
                + "\n    // The program's function table (CppWriter.Patchable.cs); entry 0 is the accessor of the base program's arena.\n"
                + "    inline void** slot_table = nullptr;\n"
                + "    inline ArenaState& arena_state() { return reinterpret_cast<ArenaState& (*)()>(slot_table[0])(); }\n"
                + text.Substring(end));
        }

        private string PatchableFunctionsHeader(List<Emitted> live)
        {
            var sb = new StringBuilder();
            sb.Append(Banner).Append("#pragma once\n#include \"plato_types.hpp\"\n\nnamespace plato {\n\n// ---- Prototypes ----\n");
            foreach (var e in live)
                sb.Append(e.IsTemplate ? "" : "inline ").Append(e.Prototype).Append(";\n");
            sb.Append("\n// ---- Template definitions (a template must be defined where it is instantiated) ----\n");
            foreach (var e in live.Where(e => e.IsTemplate))
                sb.Append(e.Definition.TrimEnd('\r', '\n')).Append("\n\n");
            sb.Append("// ---- Calls through the table ----\n");
            foreach (var (e, slot) in _slots)
            {
                var (result, name, parameters) = SplitPrototype(e.Prototype);
                sb.Append($"inline {result} {name}({string.Join(", ", parameters.Select((p, i) => $"{p} a{i}"))}) ")
                    .Append($"{{ return reinterpret_cast<{FunctionPointer(e)}>(slot_table[{slot}])({string.Join(", ", parameters.Select((_, i) => $"a{i}"))}); }}\n");
            }
            sb.Append("} // namespace plato\n");
            return sb.ToString();
        }

        /// <summary>The function under a name of its own, so that the plain name stays the call through the table.</summary>
        private string PatchableDefinition(Emitted e)
        {
            if (!e.Definition.StartsWith(e.Prototype, StringComparison.Ordinal))
                throw new InvalidOperationException($"{e.Label}: the definition does not start with the prototype");
            var open = ParameterListStart(e.Prototype);
            var name = DeclaredName(e.Prototype);
            var at = e.Prototype.LastIndexOf(name, open, StringComparison.Ordinal);
            return $"{e.Definition.Substring(0, at)}{BodyName(e)}{e.Definition.Substring(open).TrimEnd()}\n";
        }

        private string BodyName(Emitted e) => $"{DeclaredName(e.Prototype)}__body{_slots[e]}";

        private string FillSlot(Emitted e, int slot)
            => $"table[{slot}] = reinterpret_cast<void*>(static_cast<{FunctionPointer(e)}>(&{BodyName(e)}));\n";

        private string BaseUnit()
        {
            var sb = new StringBuilder();
            sb.Append(Banner).Append($"#include \"{PatchableHeader}\"\n\nnamespace plato {{\n\n");
            foreach (var e in _slots.Keys)
            {
                var (result, _, parameters) = SplitPrototype(e.Prototype);
                sb.Append($"{result} {BodyName(e)}({string.Join(", ", parameters)});\n");
            }
            sb.Append($"\nstatic void* table[{_slots.Count + 1}];\n\n}} // namespace plato\n\n")
                // One statement per function of the program: MSVC's optimizer takes minutes over it and has nothing to gain.
                .Append("#ifdef _MSC_VER\n#pragma optimize(\"\", off)\n#endif\n")
                .Append("extern \"C\" __declspec(dllexport) void** plato_base()\n{\n    using namespace plato;\n    slot_table = table;\n")
                .Append("    table[0] = reinterpret_cast<void*>(&own_arena_state);\n");
            foreach (var (e, slot) in _slots)
                sb.Append("    ").Append(FillSlot(e, slot));
            sb.Append("    return table;\n}\n");
            return sb.ToString();
        }

        private static string FunctionPointer(Emitted e)
        {
            var (result, _, parameters) = SplitPrototype(e.Prototype);
            return $"{result} (*)({string.Join(", ", parameters)})";
        }

        /// <summary>A prototype's return type, name and parameter types; the parameter names are dropped.</summary>
        private static (string Result, string Name, IReadOnlyList<string> Parameters) SplitPrototype(string prototype)
        {
            var open = ParameterListStart(prototype);
            var name = DeclaredName(prototype);
            var result = prototype.Substring(0, prototype.LastIndexOf(name, open, StringComparison.Ordinal)).Trim();
            var parameters = KeyParameters(name + prototype.Substring(open)).Select(p => p.Substring(0, p.LastIndexOfAny(new[] { ' ', '&' }) + 1).Trim()).ToList();
            if (result.Length == 0 || parameters.Any(p => p.Length == 0))
                throw new InvalidOperationException($"cannot read the prototype {prototype}");
            return (result, name, parameters);
        }
    }
}
