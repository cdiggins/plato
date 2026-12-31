// Runs the shared optimizer passes on one function's TIR for the Cpu dialect: the C++ pass list, by name.
using System.Collections.Generic;
using Ara3D.Geometry.Compiler.Checking;
using Ara3D.Geometry.Compiler.Symbols;

namespace Ara3D.Geometry.CppWriter
{
    /// <summary>
    /// The Cpu dialect's optimizer pipeline. <see cref="PassOrder"/> names the shared passes (Plato.Optimizer) the C++
    /// writer runs, in the C# writer's relative order; each pass gates itself on its switch, so the list can name a
    /// pass whose switch is off. The switches are <see cref="CppCpuOptions.Switches"/> (the CLI table's resolved set,
    /// whose C++ rows name the Cpu target) with the four loop options of <see cref="CppCpuOptions"/> on top.
    /// Porting a shared pass to C++ is adding its name here and the Cpu target to its switch's row.
    /// </summary>
    public sealed class CppTirPipeline
    {
        public static bool IsCpu(CppWriter w) => w.Dialect == CppDialect.Cpu;

        /// <summary>The passes the Cpu dialect runs, in order.</summary>
        public static readonly IReadOnlyList<string> PassOrder = new[]
        {
            SharedPasses.Inline, SharedPasses.RefineSums, SharedPasses.BindComponentReceivers, SharedPasses.ConstantCounts, SharedPasses.Fuse, SharedPasses.FuseConsumers, SharedPasses.SinkBindings, SharedPasses.ShareCalls,
            SharedPasses.LowerLoops, SharedPasses.HoistInvariants,
        };

        private static readonly IReadOnlyList<ITirPass> Passes = PassRegistry.Shared.Resolve(PassOrder);

        /// <summary>A pass the tests run after <see cref="PassOrder"/> to inject a fault (TKT-1209); null in every real
        /// generation, so the list above is the whole pipeline.</summary>
        internal ITirPass ProbePass { get; set; }

        private PassContext _context;
        private Compiler.Compilation _contextCompilation;
        private CppCpuOptions _contextOptions;

        /// <summary>The switches the options select: the resolved set they came from, if any, with the loop options as given.</summary>
        public static SwitchSet SwitchesOf(CppCpuOptions options)
        {
            var s = options.Switches?.Copy() ?? new SwitchSet();
            s.Set("loops", options.Loops);
            s.Set("fuse", options.Fuse);
            s.Set("fuse-consumers", options.FuseConsumers);
            s.Set("exact-output", options.ExactOutput);
            s.Set("share-calls", options.ShareCalls);
            s.Set("scalar-arrays", options.ScalarArrays);
            return s;
        }

        /// <summary>The pass context for the writer's current compilation and options; rebuilt when either changes.</summary>
        internal PassContext Context(CppWriter w)
        {
            var options = w.CpuOptions;
            if (_context != null && ReferenceEquals(_contextCompilation, w.Compilation) && _contextOptions == options)
                return _context;
            _context = new PassContext(w.Compilation, SwitchesOf(options), new InlineHost(w), new PassStats(), w);
            _contextCompilation = w.Compilation;
            _contextOptions = options;
            return _context;
        }

        /// <summary>
        /// Returns the TIR after the passes of <see cref="PassOrder"/>. Exact output is decided by the body writer from the
        /// lowered loops. The pass counters restart for this body and the caller's are restored after it, so another
        /// writer on this thread cannot affect emitted names. Other dialects: the identity.
        /// </summary>
        public static TirFunction Run(TirFunction tir, CppWriter w, string ownerTypeName, IReadOnlyList<Ara3D.Geometry.Optimizer.SumFact> seed = null)
        {
            if (tir == null || !IsCpu(w))
                return tir;
            var pipeline = w.CpuPipeline;
            var ctx = pipeline.Context(w).ForBody(ownerTypeName, null, seed);
            var probe = pipeline.ProbePass;
            var passes = probe == null ? Passes : new List<ITirPass>(Passes) { probe };
            using (PassCounters.Scope())
                return PassRegistry.Run(tir, passes, ctx);
        }

        /// <summary>
        /// The inliner's view of the C++ writer. TIR lookups go to the writer's own <c>TirEmitSource</c>, so the library is
        /// type-checked and monomorphized once per generation (TKT-1172). The type-name answers are the ones the
        /// pipeline's former private C# host gave (it never built extension plans): only the C# scalar names are
        /// concrete, and member names are not known. Kept for byte-identical output; whether the writer's own answers
        /// (<see cref="CppWriter.IsConcreteTypeName"/>) should replace them is a measured change of its own.
        /// </summary>
        private sealed class InlineHost : ITirInlineHost
        {
            private static readonly HashSet<string> ScalarNames = new() { "Number", "Integer", "Boolean", "Character", "String" };
            private readonly CppWriter _writer;

            public InlineHost(CppWriter writer) => _writer = writer;

            public bool InlineCalls => _writer.CpuOptions.InlineCalls;
            public bool InlineScalarBodies => false;
            // Null, and this host is not an IStatementInlineHost: both are sequential-only state the prepass's worker
            // threads must not reach (the ITirPass contract, TKT-1209).
            public InlineReport InlineReport => null;
            public Compiler.Compilation Compilation => _writer.Compilation;

            public TirFunction TryGetGroundTirByTypeName(FunctionDef original, string concreteTypeName)
                => _writer.TryGetGroundTirByTypeName(original, concreteTypeName);

            // With passes on, the body writer carries out ParallelRevise in place, which it cannot recognize once inlined.
            public TirFunction TryGetStaticTir(FunctionDef original)
                => _writer.CpuOptions.Passes && original?.Name == CppWriter.ReviseName ? null : _writer.TryGetStaticTir(original);

            public bool IsConcreteTypeName(string name) => name != null && ScalarNames.Contains(name);

            public bool IsScalarPrimitiveName(string name) => name != null && ScalarNames.Contains(name);

            public ISet<string> TryGetKnownMemberNames(string typeName) => null;

            public bool KeepsCall(TirCall call) => _writer.KeepsCall(call);
        }
    }
}
