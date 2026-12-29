// Maps the folders of a program to their modules and checks the declarations against each other.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ara3D.Geometry.AST;

namespace Ara3D.Geometry.Compiler.Modules
{
    /// <summary>The modules of one program: which folder belongs to which, and what each lists. A folder without a
    /// declaration belongs to none.</summary>
    public sealed class ModuleGraph
    {
        private readonly Dictionary<string, ModuleDeclaration> _byFolder = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ModuleDeclaration> _byName = new();

        /// <summary>What is wrong with the declarations themselves: MOD004 and MOD006.</summary>
        public IReadOnlyList<ModuleFinding> Findings { get; }

        public int Count => _byFolder.Count;

        /// <summary>Of two declarations for one folder, or two of one name, the first counts and the other is reported.</summary>
        public ModuleGraph(IEnumerable<ModuleDeclaration> declarations)
        {
            var findings = new List<ModuleFinding>();
            foreach (var m in declarations)
            {
                if (!_byFolder.TryAdd(FolderOf(m.File), m))
                    findings.Add(At(m, ModuleCodes.Declaration, $"this folder is already module {_byFolder[FolderOf(m.File)].Name}; the declaration of {m.Name} is ignored"));
                else if (!_byName.TryAdd(m.Name, m))
                    findings.Add(At(m, ModuleCodes.Declaration, $"module {m.Name} is already declared in {_byName[m.Name].File}"));
            }
            foreach (var m in _byFolder.Values)
                // A program without laws leaves out what only the laws need, so a name after `laws use` may be missing.
                foreach (var used in m.Uses.Distinct().Where(u => !_byName.ContainsKey(u)))
                    findings.Add(At(m, ModuleCodes.Declaration, $"module {m.Name} uses {used}, which no folder of this program declares"));
            findings.AddRange(Cycles());
            Findings = findings;
        }

        /// <summary>The module of a source file, or null when its folder declares none.</summary>
        public ModuleDeclaration ModuleOf(string file)
            => string.IsNullOrEmpty(file) ? null : _byFolder.GetValueOrDefault(FolderOf(file));

        /// <summary>The shortest chain of <c>uses</c> from one module to another, both included; null when there is none.</summary>
        public IReadOnlyList<string> Path(string from, string to)
        {
            var paths = new Queue<List<string>>(new[] { new List<string> { from } });
            var seen = new HashSet<string>();
            while (paths.TryDequeue(out var path))
            {
                foreach (var next in UsesOf(path[^1]))
                {
                    if (next == to)
                        return path.Append(next).ToList();
                    if (seen.Add(next))
                        paths.Enqueue(path.Append(next).ToList());
                }
            }
            return null;
        }

        private static string FolderOf(string file)
            => System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file));

        private IReadOnlyList<string> UsesOf(string module)
            => _byName.TryGetValue(module, out var m) ? m.Uses : Array.Empty<string>();

        // Each circle once, from its first module in declaration order: modules on a circle already reported are not
        // started from again. `laws use` may close a circle, since laws come after all code.
        private IEnumerable<ModuleFinding> Cycles()
        {
            var reported = new HashSet<string>();
            foreach (var m in _byName.Values)
            {
                if (reported.Contains(m.Name) || Path(m.Name, m.Name) is not { } circle)
                    continue;
                reported.UnionWith(circle);
                yield return At(m, ModuleCodes.Cycle, $"modules use each other in a circle: {string.Join(" -> ", circle)}");
            }
        }

        private static ModuleFinding At(ModuleDeclaration m, string code, string message)
            => new(code, m.File, m.Line, message);
    }
}
