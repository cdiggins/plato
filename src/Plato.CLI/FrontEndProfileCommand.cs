// Times the stages of the front end (read, parse, resolve, reify, lazy elaboration) on one program, for TKT-1261.
using System.Diagnostics;
using System.Runtime;
using System.Security.Cryptography;
using System.Text;
using Ara3D.Geometry.AST;
using Ara3D.Geometry.Compiler;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.Compiler.Utilities;
using Ara3D.Geometry.Interpreter;
using Ara3D.Geometry.Navigation;
using Ara3D.Parakeet;
using Ara3D.Parakeet.Cst;
using Ara3D.Parakeet.Grammars;
using Ara3D.Utils;

namespace Ara3D.Geometry.CLI
{
    // Plato.CLI profile-frontend <inputFolder>... [--recursive] [--exclude=<file name>] [--profile=cpu64]
    //                            --filter=<law>[,<law>...] [--edit=<file name>] [--no-whole-program]
    //
    // Runs the program three times in one process and prints one table per pass:
    //   pass 1  everything from disk, with a JIT that has compiled nothing (what `plato run` pays);
    //   pass 2  everything again (the same work with warm code and a warm file cache);
    //   pass 3  what the warm law server does after one file changed: every file read and hashed, one file
    //           parsed, the whole program compiled, a new interpreter, the laws.
    // Then the pieces an incremental front end would pay after a one-body edit, each in isolation: a
    // change scan, the parse of one file, the resolution of that file's declarations (from the per-type
    // times of pass 2), the check and elaboration of one body; and the whole-program passes the compiled
    // C# route adds (check of every body, elaboration, monomorphization).
    public static class FrontEndProfileCommand
    {
        private static readonly string[] ParseStageNames =
        {
            "parser input (line and column tables)",
            "grammar match (scannerless PEG: lexing and parsing are one pass)",
            "error list and flat node list",
            "parse tree",
            "concrete syntax tree",
            "abstract syntax tree",
        };

        private sealed class ParsedSource
        {
            public string Path = "";
            public string Text = "";
            public AstNode? Ast;
            public bool Succeeded;
            public long[] Ticks = new long[ParseStageNames.Length];
            public double TotalMs => Ticks.Sum() * 1000.0 / Stopwatch.Frequency;
        }

        private sealed class Pass
        {
            public List<ParsedSource> Sources = new();
            public Compilation? Compilation;
            public Interpreter.Interpreter? Interpreter;
        }

        public static int Run(string[] args, TimeSpan toMain)
        {
            var exit = 0;
            var thread = new Thread(() => exit = RunOnBigStack(args, toMain), 512 * 1024 * 1024);
            thread.Start();
            thread.Join();
            return exit;
        }

        private static int RunOnBigStack(string[] args, TimeSpan toMain)
        {
            var recursive = args.Contains("--recursive");
            var excluded = Flags(args, "--exclude=").ToList();
            var profile = NumberProfile.TryParse(Flags(args, "--profile=").LastOrDefault() ?? NumberProfile.Default.Name);
            var filters = LawSelection.FromArguments(Flags(args, "--filter="), Array.Empty<string>());
            var editName = Flags(args, "--edit=").LastOrDefault();
            var wholeProgram = !args.Contains("--no-whole-program");
            var folders = args.Where(a => !a.StartsWith("--")).ToList();
            if (folders.Count == 0 || filters == null || profile == null)
            {
                Console.Error.WriteLine("Usage: Plato.CLI profile-frontend <inputFolder>... --filter=<laws> [--recursive] [--exclude=<file>] [--profile=cpu64] [--edit=<file name>] [--no-whole-program]");
                return 1;
            }

            Console.WriteLine($"process start to Main: {toMain.TotalMilliseconds:F0} ms (runtime start, assembly load)");
            Console.WriteLine($"server GC: {GCSettings.IsServerGC}, processors: {System.Environment.ProcessorCount}, parse and check workers: {Math.Min(System.Environment.ProcessorCount, OrderedParallel.DefaultMaxWorkers)}");
            Console.WriteLine();

            // Pass 1's trees are dropped before pass 2, so pass 2's collections do not mark them.
            if (FullPass("pass 1: from disk, cold JIT", folders, recursive, excluded, profile, filters, null, null) == null) return 1;
            var second = FullPass("pass 2: again in the same process (warm JIT, warm file cache)", folders, recursive, excluded, profile, filters, null, null);
            if (second == null) return 1;

            var edit = editName == null
                ? second.Sources.OrderBy(s => s.Text.Length).ElementAt(second.Sources.Count / 2)
                : second.Sources.FirstOrDefault(s => s.Path.EndsWith(editName, StringComparison.OrdinalIgnoreCase));
            if (edit == null)
            {
                Console.Error.WriteLine($"--edit={editName} names no file of the program");
                return 1;
            }
            var third = FullPass($"pass 3: warm server after an edit to {System.IO.Path.GetFileName(edit.Path)} (all files read and hashed, one parsed, whole program compiled)",
                folders, recursive, excluded, profile, filters, second, edit.Path);
            if (third == null) return 1;

            Isolation(second, edit, profile, filters);
            if (wholeProgram)
                WholeProgram(second.Compilation!);
            Console.WriteLine($"process lifetime so far: {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds:F0} ms");
            return 0;
        }

        private static Pass? FullPass(string label, List<string> folders, bool recursive, List<string> excluded, NumberProfile profile,
            IReadOnlyList<string> filters, Pass? reuse, string? changedPath)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Console.WriteLine($"== {label}");
            var rows = new List<(string Stage, double Ms, string Note)>();
            var jit0 = JitInfo.GetCompilationTime();
            var methods0 = JitInfo.GetCompiledMethodCount();
            var gc0 = GC.GetTotalPauseDuration();
            var total = Stopwatch.StartNew();
            var sw = Stopwatch.StartNew();
            var gcLap = GC.GetTotalPauseDuration();
            var lastGc = 0.0;
            double Lap()
            {
                var ms = sw.Elapsed.TotalMilliseconds;
                var gc = GC.GetTotalPauseDuration();
                lastGc = (gc - gcLap).TotalMilliseconds;
                gcLap = gc;
                sw.Restart();
                return ms;
            }
            string Gc() => $"GC pauses {lastGc:F0} ms";

            var paths = LawProgram.SourceFiles(folders, recursive, excluded);
            rows.Add(("enumerate files", Lap(), $"{paths.Count} files"));

            // Read one after another, as the warm server does, so the slowest open is visible. (`plato run`
            // reads inside its parse workers, so there the reads overlap.)
            var texts = new string[paths.Count];
            var slowest = 0.0;
            var over20 = 0;
            for (var i = 0; i < paths.Count; i++)
            {
                var one = Stopwatch.GetTimestamp();
                texts[i] = File.ReadAllText(paths[i]);
                var ms = (Stopwatch.GetTimestamp() - one) * 1000.0 / Stopwatch.Frequency;
                slowest = Math.Max(slowest, ms);
                if (ms > 20) over20++;
            }
            var chars = texts.Sum(t => (long)t.Length);
            rows.Add(("read files (sequential)", Lap(), $"{chars / 1024.0 / 1024.0:F2} M chars, {texts.Sum(t => t.Count(c => c == '\n'))} lines, slowest open {slowest:F0} ms, {over20} opens over 20 ms"));

            foreach (var t in texts)
                SHA256.HashData(Encoding.UTF8.GetBytes(t));
            rows.Add(("hash contents (SHA-256, the warm server's change test)", Lap(), ""));

            // `plato run` builds every rule before its parallel parse; the warm server parses one file and does not.
            if (reuse == null)
                _ = PlatoGrammar.Instance.GetRules().ToList();
            var rule = PlatoGrammar.Instance.StartRule;
            rows.Add(("build grammar rules", Lap(), reuse == null ? "as `plato run` does before a parallel parse" : "start rule only"));

            var pass = new Pass();
            if (reuse == null)
            {
                var sources = OrderedParallel.Map(Enumerable.Range(0, paths.Count).ToList(), i => Parse(rule, paths[i], texts[i]));
                pass.Sources = sources.ToList();
                rows.Add(("parse every file (wall, on worker threads)", Lap(), $"{sources.Sum(s => s.TotalMs):F0} ms summed over files; {Gc()}"));
                for (var k = 0; k < ParseStageNames.Length; k++)
                    rows.Add(("    summed over files: " + ParseStageNames[k], sources.Sum(s => s.Ticks[k]) * 1000.0 / Stopwatch.Frequency, ""));
            }
            else
            {
                pass.Sources = reuse.Sources.ToList();
                var index = pass.Sources.FindIndex(s => s.Path == changedPath);
                pass.Sources[index] = Parse(rule, paths[index], texts[index]);
                rows.Add(("parse the changed file only", Lap(), $"{texts[index].Length} chars; {paths.Count - 1} trees reused"));
            }
            var failed = pass.Sources.Where(s => !s.Succeeded).ToList();
            if (failed.Count > 0)
            {
                foreach (var f in failed)
                    Console.Error.WriteLine($"Parsing failed: {f.Path}");
                return null;
            }
            sw.Restart();

            var compilation = new Compilation(Ara3D.Logging.Logger.Null, pass.Sources.Select(s => s.Ast));
            pass.Compilation = compilation;
            var errors = WarmLawRunner.CompileErrors(compilation);
            if (errors.Count > 0)
            {
                foreach (var e in errors.Take(20))
                    Console.Error.WriteLine(e);
                return null;
            }
            var bodied = compilation.FunctionDefinitions.Count(f => f.Body != null);
            rows.Add(("compile (Compilation constructor, wall)", Lap(),
                $"{compilation.TypeDeclarations.Count} type and library declarations ({compilation.LibraryDefinitionsByName.Count} libraries), {compilation.FunctionDefinitions.Count} functions, {bodied} with a body; {Gc()}"));
            foreach (var (name, ms) in compilation.Phases.Entries)
                rows.Add(("    " + name, ms, ""));
            sw.Restart();

            var interp = new Interpreter.Interpreter(compilation, profile);
            pass.Interpreter = interp;
            rows.Add(("interpreter constructor (functions grouped by name)", Lap(), ""));

            var runner = new LawRunner(new InterpreterBackend(interp), interp, new LawRunOptions { Filters = filters, BudgetSeconds = null });
            var lawClock = Stopwatch.StartNew();
            var firstVerdict = -1.0;
            var results = runner.RunAll(_ => { if (firstVerdict < 0) firstVerdict = lawClock.Elapsed.TotalMilliseconds; });
            var lawsMs = Lap();
            var elaboration = interp.ElaborationTime.TotalMilliseconds;
            rows.Add(("run the selected laws (wall)", lawsMs,
                $"{results.Count} laws ({string.Join(", ", results.GroupBy(r => r.Status).Select(g => $"{g.Count()} {g.Key.ToString().ToLowerInvariant()}"))}), {runner.Witnesses.Count} witnesses, first verdict after {firstVerdict:F0} ms; {Gc()}"));
            rows.Add(("    of which lazy check and elaboration of reached bodies", elaboration, $"{interp.ElaboratedCount} bodies of {bodied}"));
            rows.Add(("    of which evaluation and the rest", lawsMs - elaboration, ""));

            var all = total.Elapsed.TotalMilliseconds;
            foreach (var (stage, ms, note) in rows)
                Console.WriteLine($"{ms,9:F1} ms  {stage}{(note.Length > 0 ? "  [" + note + "]" : "")}");
            Console.WriteLine($"{all,9:F1} ms  TOTAL  [JIT {(JitInfo.GetCompilationTime() - jit0).TotalMilliseconds:F0} ms summed over threads for {JitInfo.GetCompiledMethodCount() - methods0} methods; GC pauses {(GC.GetTotalPauseDuration() - gc0).TotalMilliseconds:F0} ms; managed heap {GC.GetTotalMemory(false) / 1024 / 1024} MB]");
            Console.WriteLine();
            return pass;
        }

        private static ParsedSource Parse(Rule rule, string path, string text)
        {
            var r = new ParsedSource { Path = path, Text = text };
            var t = Stopwatch.GetTimestamp();
            void Lap(int k) { var now = Stopwatch.GetTimestamp(); r.Ticks[k] = now - t; t = now; }
            try
            {
                var input = new ParserInput(ModuleSyntax.Read(text, path).Text, new FilePath(path));
                Lap(0);
                var state = rule.Parse(input);
                Lap(1);
                if (state == null || !state.AtEnd())
                    return r;
                var errors = state.AllErrors().ToList();
                var nodes = state.AllEndNodes().ToList();
                Lap(2);
                if (errors.Count > 0)
                    return r;
                var tree = state.Node?.ToParseTree();
                Lap(3);
                if (tree == null)
                    return r;
                var cst = AllCstFactories.Plato(tree);
                Lap(4);
                r.Ast = cst.ToAst();
                Lap(5);
                r.Succeeded = r.Ast != null;
                GC.KeepAlive(nodes);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"{path}: {e.Message}");
            }
            return r;
        }

        /// <summary>The pieces of a one-body edit, each timed alone with warm code.</summary>
        private static void Isolation(Pass pass, ParsedSource edit, NumberProfile profile, IReadOnlyList<string> filters)
        {
            Console.WriteLine("== pieces of a one-body edit, in isolation (warm code)");
            var compilation = pass.Compilation!;
            var rule = PlatoGrammar.Instance.StartRule;

            var sw = Stopwatch.StartNew();
            long stamp = 0;
            foreach (var s in pass.Sources)
                stamp ^= File.GetLastWriteTimeUtc(s.Path).Ticks ^ new FileInfo(s.Path).Length;
            Console.WriteLine($"{sw.Elapsed.TotalMilliseconds,9:F1} ms  change scan by modification time and length, {pass.Sources.Count} files (no file opened)");
            GC.KeepAlive(stamp);

            // Every file parsed alone on this thread: the per-file cost a parse cache saves or pays.
            var gcBefore = GC.GetTotalPauseDuration();
            var alone = pass.Sources.Select(s => (Source: s, Parsed: Parse(rule, s.Path, s.Text))).ToList();
            var gcDuring = (GC.GetTotalPauseDuration() - gcBefore).TotalMilliseconds;
            var parseMs = alone.Select(a => a.Parsed.TotalMs).OrderBy(x => x).ToList();
            Console.WriteLine($"{parseMs.Sum(),9:F1} ms  parse of every file, one after another on one thread  [{Distribution(parseMs)}; GC pauses {gcDuring:F0} ms]");
            for (var k = 0; k < ParseStageNames.Length; k++)
                Console.WriteLine($"{alone.Sum(a => a.Parsed.Ticks[k]) * 1000.0 / Stopwatch.Frequency,9:F1} ms      {ParseStageNames[k]}");
            var slow = alone.OrderByDescending(a => a.Parsed.TotalMs).Take(3);
            Console.WriteLine("            slowest: " + string.Join("; ", slow.Select(a => $"{System.IO.Path.GetFileName(a.Source.Path)} {a.Parsed.TotalMs:F0} ms for {a.Source.Text.Length} chars")));
            Console.WriteLine($"{parseMs.Sum() / (pass.Sources.Sum(s => (long)s.Text.Length) / 1024.0),9:F3} ms  parse per 1024 chars");
            var editParse = alone.First(a => a.Source.Path == edit.Path).Parsed;
            Console.WriteLine($"{editParse.TotalMs,9:F1} ms  parse of the edited file {System.IO.Path.GetFileName(edit.Path)} ({edit.Text.Length} chars): "
                + string.Join(", ", ParseStageNames.Select((n, k) => $"{n.Split(' ')[0]} {n.Split(' ')[1]} {editParse.Ticks[k] * 1000.0 / Stopwatch.Frequency:F1}")));

            // Resolution of declarations and bodies, by the file that declares them (from the compile of pass 2).
            string FileOf(Symbol s) => compilation.GetAstNode(s)?.GetRange()?.FilePath.ToString() ?? "";
            var byFile = compilation.SymbolFactory.BodyResolveTimes
                .GroupBy(x => FileOf(x.Type), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => (Ms: g.Sum(x => x.Ms), Types: g.Count(), Bodies: g.Sum(x => x.Type.Methods.Count(m => m.Function?.Body != null))), StringComparer.OrdinalIgnoreCase);
            var resolveMs = byFile.Values.Select(v => v.Ms).OrderBy(x => x).ToList();
            Console.WriteLine($"{resolveMs.Sum(),9:F1} ms  resolution of parameters and bodies, summed by declaring file  [{Distribution(resolveMs)}]");
            var editKey = byFile.Keys.FirstOrDefault(k => string.Equals(System.IO.Path.GetFullPath(k), System.IO.Path.GetFullPath(edit.Path), StringComparison.OrdinalIgnoreCase));
            if (editKey != null)
                Console.WriteLine($"{byFile[editKey].Ms,9:F1} ms  resolution of the edited file's declarations ({byFile[editKey].Types} types and libraries, {byFile[editKey].Bodies} bodies)");
            else
                Console.WriteLine("            the edited file declares nothing the resolver timed");

            // Check and elaboration of single bodies: every seventh bodied function, on a fresh interpreter.
            var interp = new Interpreter.Interpreter(compilation, profile);
            _ = compilation.NormalizedFunctions;
            var sample = compilation.FunctionDefinitions.Where(f => f.Body != null).Where((_, i) => i % 7 == 0).ToList();
            var bodyMs = new List<double>();
            var faults = 0;
            foreach (var f in sample)
            {
                var one = Stopwatch.GetTimestamp();
                try { interp.GetTir(f); }
                catch (Exception) { faults++; }
                bodyMs.Add((Stopwatch.GetTimestamp() - one) * 1000.0 / Stopwatch.Frequency);
            }
            bodyMs.Sort();
            Console.WriteLine($"{bodyMs.Sum(),9:F1} ms  check and elaboration of {sample.Count} bodies (every seventh), one at a time  [{Distribution(bodyMs)}; {faults} faulted]");
            var editBodies = compilation.FunctionDefinitions.Where(f => f.Body != null
                && string.Equals(FileOf(f.OwnerType), editKey ?? "", StringComparison.OrdinalIgnoreCase)).ToList();
            var fresh = new Interpreter.Interpreter(compilation, profile);
            var editBodyMs = new List<double>();
            foreach (var f in editBodies)
            {
                var one = Stopwatch.GetTimestamp();
                try { fresh.GetTir(f); }
                catch (Exception) { }
                editBodyMs.Add((Stopwatch.GetTimestamp() - one) * 1000.0 / Stopwatch.Frequency);
            }
            editBodyMs.Sort();
            if (editBodyMs.Count > 0)
                Console.WriteLine($"{editBodyMs.Sum(),9:F1} ms  check and elaboration of the edited file's {editBodies.Count} bodies  [{Distribution(editBodyMs)}]");

            // The laws again on the interpreter that already elaborated them: what an unchanged run costs.
            var runner = new LawRunner(new InterpreterBackend(pass.Interpreter!), pass.Interpreter!, new LawRunOptions { Filters = filters, BudgetSeconds = null });
            sw.Restart();
            runner.RunAll();
            Console.WriteLine($"{sw.Elapsed.TotalMilliseconds,9:F1} ms  the selected laws again on the kept interpreter (bodies already elaborated, call memo warm)");
            Console.WriteLine();
        }

        /// <summary>The passes the compiled C# route runs over every body before it emits.</summary>
        private static void WholeProgram(Compilation compilation)
        {
            Console.WriteLine("== whole-program passes of the compiled route (warm code, compilation of pass 2)");
            var sw = Stopwatch.StartNew();
            try
            {
                var checker = new TypeChecker(compilation);
                var results = checker.CheckAll();
                Console.WriteLine($"{sw.Elapsed.TotalMilliseconds,9:F1} ms  type check of every body, on worker threads  [{results.Count} bodies, {results.Count(r => !r.Succeeded)} with errors]");
                sw.Restart();
                var elaborator = new Elaborator(compilation);
                var elaborated = new Dictionary<FunctionDef, TirFunction>();
                foreach (var r in results)
                    if (r?.Function != null)
                        elaborated[r.Function] = elaborator.Elaborate(r);
                Console.WriteLine($"{sw.Elapsed.TotalMilliseconds,9:F1} ms  elaboration of every body to TIR, one thread");
                sw.Restart();
                var mono = new Monomorphizer(compilation);
                var all = mono.MonomorphizeAll(elaborated);
                Console.WriteLine($"{sw.Elapsed.TotalMilliseconds,9:F1} ms  monomorphization  [{all.Count} instances, {all.Count(m => m.HasBody)} with a body]");
                sw.Restart();
                _ = compilation.Libraries;
                Console.WriteLine($"{sw.Elapsed.TotalMilliseconds,9:F1} ms  writer table: LibraryFunctions");
                sw.Restart();
                var concrete = compilation.ConcreteTypes;
                Console.WriteLine($"{sw.Elapsed.TotalMilliseconds,9:F1} ms  writer table: ConcreteTypes  [{concrete.Count} types]");
            }
            catch (Exception e)
            {
                Console.WriteLine($"            stopped after {sw.Elapsed.TotalMilliseconds:F0} ms: {e.GetType().Name}: {e.Message}");
            }
            Console.WriteLine();
        }

        private static string Distribution(List<double> sorted)
            => sorted.Count == 0
                ? "none"
                : $"n {sorted.Count}, median {sorted[sorted.Count / 2]:F2}, p90 {sorted[(int)(sorted.Count * 0.9)]:F2}, p99 {sorted[(int)(sorted.Count * 0.99)]:F2}, max {sorted[^1]:F2} ms";

        private static IEnumerable<string> Flags(string[] args, string prefix)
            => args.Where(a => a.StartsWith(prefix)).Select(a => a.Substring(prefix.Length));
    }
}
