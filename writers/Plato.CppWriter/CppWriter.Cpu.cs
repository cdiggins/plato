// The Cpu dialect (cpu64i32, TKT-1097): double/int32_t/std::string types, split output files, JSON readers and the reachable-set check.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Geometry.CppWriter.Policies;
using Ara3D.Utils;

namespace Ara3D.Geometry.CppWriter
{
    /// <summary>
    /// Flags the Cpu dialect reads (CLI: --loops --fuse --fuse-consumers --exact-output --cpp-roots=A,B).
    /// <see cref="CppTirPipeline.Run"/> consults the first four; the writer checks <see cref="Roots"/>.
    /// </summary>
    public sealed record CppCpuOptions(bool Loops, bool Fuse, bool FuseConsumers, bool ExactOutput, IReadOnlyList<string> Roots)
    {
        public bool ShareCalls { get; init; }
        /// <summary>Whether the inlining pass copies small callees into their callers. On in every generation; off for patchable
        /// output (<see cref="CppWriter.WritePatchable"/>), where a copy would go on running a replaced body. Other
        /// options, such as loop hoisting, make copies of their own.</summary>
        public bool InlineCalls { get; init; } = true;
        /// <summary>--cpp-borrow-params (on by default for Cpu since 2026-11-04): <c>ReadOnlyParameter</c> spells unassigned record parameters at or
        /// over the borrow threshold as <c>const T&amp;</c>.</summary>
        public bool BorrowLargeParameters { get; init; }
        /// <summary>--cpp-borrow-reads (on by default for Cpu since 2026-11-04): array reads return <c>const T&amp;</c> (arrays are immutable
        /// arena views), lowered-loop elements bind by <c>const auto&amp;</c>, and a record or String local that copies an
        /// array read or a name neither side of which is written again in the body binds by <c>const T&amp;</c>.</summary>
        public bool BorrowReads { get; init; }
        /// <summary>--cpp-borrow-min-bytes=N: <c>ReadOnlyParameter</c> borrows records of at least N bytes (256 here; the CLI defaults Cpu to 32).</summary>
        public int BorrowMinBytes { get; init; } = 256;
        /// <summary>--cpp-borrow-nontrivial (on by default for Cpu since 2026-11-04): <c>ReadOnlyParameter</c> also borrows every record that is
        /// not trivially copyable, whatever its size. A record holding a String was one while String owned its text; String
        /// is a view now, so such a record is borrowed by its size alone.</summary>
        public bool BorrowNonTrivial { get; init; }
        /// <summary>--cpp-sum-switch (on by default for Cpu since 2026-11-04): sum dispatch: a chain of case predicates on one
        /// value in a returned expression is written as <c>switch (value.Kind)</c>.</summary>
        public bool SwitchSumDispatch { get; init; }
        /// <summary>--cpp-sum-compact (on by default for Cpu since 2026-11-04): compact sums: a sum is an <c>int32_t Kind</c> and one
        /// union of per-case structs instead of every case's fields side by side.</summary>
        public bool CompactSums { get; init; }
        /// <summary>--cpp-unit-lines=N: the most lines of definitions in one function unit (<see cref="DefaultUnitLines"/> when absent; 5000 since 2026-11-04: runtime unchanged with LTCG, one-unit rebuild 62 to 32 s).</summary>
        public int UnitLines { get; init; } = DefaultUnitLines;
        public const int DefaultUnitLines = 5000;
        /// <summary>--cpp-static-strings (TKT-1159, on by default for Cpu since 2026-11-04): static string literals: each constant is built once per use site.</summary>
        public bool StaticStringLiterals { get; init; }
        /// <summary>--cpp-string-pool (TKT-1223, on by default for Cpu since 2026-11-07): the program's distinct string constants are one namespace-scope table
        /// (plato_strings.cpp), each entry a view of a UTF-16 literal, and each use site is an index into it (<c>PLATO_SP(i)</c>);
        /// takes precedence over <see cref="StaticStringLiterals"/>.</summary>
        public bool StringPool { get; init; }
        /// <summary>--cpp-prune-to-roots=A,B: when non-null, only what <see cref="Roots"/> and these names reach is written; the names are functions or types a host calls directly.</summary>
        public IReadOnlyList<string> PruneRoots { get; init; }
        /// <summary>--cpp-demand-bodies: with <see cref="PruneRoots"/>, a body is optimized when something kept first names it. Without it every
        /// body of the program is, which costs the same for one root as for all. Which clones the sum refinement grants depends on the
        /// bodies seen so far, so a kept body may be specialized differently from the whole program's; its value is the same.</summary>
        public bool DemandBodies { get; init; }
        /// <summary>--scalar-arrays (TKT-1186; on for Cpu since timing window 2, 2026-11-04): a fixed-arity struct's Count is folded and its component arrays unrolled.</summary>
        public bool ScalarArrays { get; init; }
        /// <summary>--cpp-scalar-regions (TKT-1211, on for Cpu since 2026-11-06): scalar regions: a call whose result holds no arena memory
        /// (<see cref="CppWriter.HoldsNoArenaMemory"/>), made where the enclosing result does hold some or inside a loop, is written between
        /// <c>plato::arena_mark</c> and <c>plato::arena_rollback</c>, so the scratch beneath it is reclaimed at once.</summary>
        public bool ScalarRegions { get; init; }
        /// <summary>--cpp-scalar-region-heavy=A,B,...: with scalar regions on, wrap only calls whose callee is, or transitively calls, one of
        /// these functions (the size-threshold form: the names a tally showed to allocate most); null wraps every callee that may allocate.</summary>
        public IReadOnlyList<string> ScalarRegionHeavy { get; init; }
        /// <summary>--cpp-literal-calls (TKT-1208): an array literal is one call to <c>plato::make_literal&lt;T&gt;(a, b, ...)</c>, which
        /// allocates in the arena and stores the elements in order, instead of an immediately invoked <c>[&amp;]() -> Array&lt;T&gt; {...}()</c>
        /// lambda; the output is the same, the linked program has one lambda <c>operator()</c> fewer per literal.</summary>
        public bool LiteralCalls { get; init; }
        /// <summary>--cpp-simd-kernels (2026-11-07, off by default): the functions of <see cref="Policies.SimdKernels"/> are also written as
        /// calls into the AVX2 kernels of prelude/plato_simd.hpp under <c>#if PLATO_SIMD</c>; the scalar body stays in the <c>#else</c>.</summary>
        public bool SimdKernels { get; init; }
        /// <summary>--cpp-passes (compiler-665): the callback of a ParallelMapRange is a struct that a graphics card can run when <c>nvcc</c> compiles the
        /// program, a loop revises an array in place where it can, and a loop with passes releases the memory of each turn.</summary>
        public bool Passes { get; init; }
        /// <summary>--cpp-number=float: Number is a 32-bit number in the generated code and its runtime.</summary>
        public bool FloatNumbers { get; init; }
        /// <summary>The code-shape decisions; null means <see cref="CppPolicies.For"/> of these options.</summary>
        public CppPolicies Policies { get; init; }
        public static readonly CppCpuOptions Default = new CppCpuOptions(false, false, false, false, Array.Empty<string>());
        /// <summary>--cpp-stream-flatmap: a FlatMap whose callback keeps or drops one element, as a fused
        /// Filter does, appends the kept ones to a growing buffer and copies it to the arena once. On by default in the CLI.</summary>
        public bool StreamFlatMap { get; init; }

        /// <summary>The resolved switch set these options came from (<see cref="From"/>), or null for options built by hand;
        /// the C++ pass list reads it (see <see cref="CppTirPipeline"/>).</summary>
        public Ara3D.Geometry.Optimizer.SwitchSet Switches { get; init; }

        /// <summary>The options a resolved switch set selects (the CLI's table; C++ rows name the Cpu target).</summary>
        public static CppCpuOptions From(Ara3D.Geometry.Optimizer.SwitchSet s)
            => new CppCpuOptions(s.On("loops"), s.On("fuse"), s.On("fuse-consumers"), s.On("exact-output"),
                (s.Value("cpp-roots") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                ShareCalls = s.On("share-calls"),
                BorrowLargeParameters = s.On("cpp-borrow-params"),
                BorrowReads = s.On("cpp-borrow-reads"),
                BorrowNonTrivial = s.On("cpp-borrow-nontrivial"),
                BorrowMinBytes = s.Int("cpp-borrow-min-bytes", 256),
                SwitchSumDispatch = s.On("cpp-sum-switch"),
                CompactSums = s.On("cpp-sum-compact"),
                StaticStringLiterals = s.On("cpp-static-strings"),
                StringPool = s.On("cpp-string-pool"),
                ScalarArrays = s.On("scalar-arrays"),
                ScalarRegions = s.On("cpp-scalar-regions"),
                LiteralCalls = s.On("cpp-literal-calls"),
                ScalarRegionHeavy = s.Value("cpp-scalar-region-heavy")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                StreamFlatMap = s.On("cpp-stream-flatmap"),
                SimdKernels = s.On("cpp-simd-kernels"),
                Passes = s.On("cpp-passes"),
                FloatNumbers = s.Value("cpp-number") == "float",
                UnitLines = s.Int("cpp-unit-lines", DefaultUnitLines),
                PruneRoots = s.Value("cpp-prune-to-roots")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                DemandBodies = s.On("cpp-demand-bodies"),
                Switches = s,
            };
    }

    /// <summary>One data field of an emitted struct: a record field, or the Kind/flattened field of a closed sum.</summary>
    public sealed class CppField
    {
        public CppField(string name, TypeExpression type, string cppOverride = null, string access = null)
        {
            Name = name;
            Type = type;
            CppOverride = cppOverride;
            Access = access;
        }
        public string Name { get; }
        /// <summary>The member path that reads the field from a value of its struct; null means the escaped <see cref="Name"/>.</summary>
        public string Access { get; }
        public TypeExpression Type { get; }
        public string CppOverride { get; }
    }

    public partial class CppWriter
    {
        public CppCpuOptions CpuOptions { get; set; } = CppCpuOptions.Default;

        private CppCpuOptions _policiesFor;
        private CppPolicies _policies;

        /// <summary>The code-shape decisions in force for <see cref="CpuOptions"/>.</summary>
        public CppPolicies Policies
        {
            get
            {
                if (CpuOptions.Policies != null)
                    return CpuOptions.Policies;
                if (!ReferenceEquals(_policiesFor, CpuOptions))
                {
                    _policies = CppPolicies.For(CpuOptions);
                    _policiesFor = CpuOptions;
                }
                return _policies;
            }
        }

        /// <summary>The sum layout in force for <see cref="CpuOptions"/>.</summary>
        public ISumLayout Sums
        {
            get
            {
                var policies = Policies;
                if (!ReferenceEquals(_sumsFor, policies))
                {
                    _sums = policies.Sums.BindStorage(MayShareSumStorage);
                    _sumsFor = policies;
                }
                return _sums;
            }
        }

        private ISumLayout _sums;
        private CppPolicies _sumsFor;

        private Dictionary<string, IReadOnlyList<SumCaseDef>> _sumCases;

        /// <summary>The cases of the non-generic sum type named <paramref name="platoTypeName"/>, or null when it is not one.</summary>
        public IReadOnlyList<SumCaseDef> SumCasesOf(string platoTypeName)
        {
            _sumCases ??= Compilation.ConcreteTypes
                .Where(ct => ct.TypeDef.IsSum && ct.TypeDef.TypeParameters.Count == 0)
                .GroupBy(ct => ct.TypeDef.Name)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<SumCaseDef>)g.First().TypeDef.Cases);
            return platoTypeName != null && _sumCases.TryGetValue(platoTypeName, out var cases) ? cases : null;
        }

        internal CppTirPipeline CpuPipeline { get; } = new CppTirPipeline();

        public bool IsCpu => Dialect == CppDialect.Cpu;

        public static readonly Dictionary<string, string> CpuPrimitives = new Dictionary<string, string>
        {
            { "Number", "double" },
            { "Integer", "int32_t" },
            { "Boolean", "bool" },
            { "Character", "char16_t" },
        };

        /// <summary>C++ spelling of Number / Integer in this dialect ("float"/"int" in Cpp and Cuda).</summary>
        public string NumberCpp => IsCpu && !CpuOptions.FloatNumbers ? "double" : "float";
        public string IntegerCpp => IsCpu ? "int32_t" : "int";

        /// <summary>A Number literal of this dialect: its suffix keeps a 32-bit program from computing in 64 bits.</summary>
        public string CpuNumberLiteral(string text)
            => CpuOptions.FloatNumbers ? TirCppBodyWriter.FloatLiteral(text) : TirCppBodyWriter.DoubleLiteral(text);

        public bool IsNumberCpp(string cpp) => cpp == NumberCpp;
        public bool IsIntegerCpp(string cpp) => cpp == IntegerCpp;
        public bool IsScalarCpp(string cpp)
            => cpp == NumberCpp || cpp == IntegerCpp || cpp == "bool" || cpp == "char" || cpp == "char16_t";

        /// <summary>Vector2D/3D/4D are native float2/3/4 in Cpp and Cuda, ordinary structs in Cpu.</summary>
        public bool IsNativeVectorName(string name) => !IsCpu && NativeVectors.ContainsKey(name);

        /// <summary>Owners whose bodiless functions the prelude defines under the same names (plato-brep Intrinsics/*.cs).</summary>
        private static readonly HashSet<string> CpuPreludeOwners = new HashSet<string>
        {
            "Number", "Integer", "Boolean", "Character", "String", "Bytes",

        };

        // ---- fields -------------------------------------------------------------

        /// <summary>
        /// The data fields of a struct. A closed sum lays out as CSharpConcreteTypeWriter.WriteSumType does:
        /// an <c>int32_t Kind</c> (0-based, declaration order) and every case's fields flattened as
        /// <c>Case_Field</c>. Only the Cpu dialect emits sums.
        /// </summary>
        private List<CppField> StructFieldsOf(ConcreteType c)
        {
            if (IsCpu && c.TypeDef.IsSum)
                return Sums.Fields(c.TypeDef.Cases).ToList();
            return c.TypeDef.Fields.Select(f => new CppField(f.Name, f.Type)).ToList();
        }

        private string FieldCppOrNull(CppField f)
            => f.CppOverride ?? CppTypeNameOrNull(f.Type);

        // ---- generic record types (TKT-1097 B1b) ----------------------------------
        //
        // Rule: a generic concrete type is ONE C++ template struct, emitted once with its type
        // parameters (template<class T> struct Counted { T Value; WorkBudget Work; };). An instance is
        // spelled Counted<Vector3D> in signatures, locals and constructor calls; List<T> and Buffer<T> are
        // the prelude's PlatoList/PlatoBuffer aliases. Because C++17 does not deduce aggregate template
        // arguments, each template gets a deduction guide from its fields so the body writer's bare
        // Counted{ a, b } still compiles.

        /// <summary>Type parameters in scope while a generic struct's fields are being spelled; null elsewhere.</summary>
        private HashSet<string> _typeParamScope;

        private sealed class ScopeGuard : IDisposable
        {
            private readonly CppWriter _w;
            private readonly HashSet<string> _prev;
            public ScopeGuard(CppWriter w, HashSet<string> next) { _w = w; _prev = w._typeParamScope; w._typeParamScope = next; }
            public void Dispose() => _w._typeParamScope = _prev;
        }

        private IDisposable ParamScope(ConcreteType c)
            => new ScopeGuard(this, c == null || c.TypeDef.TypeParameters.Count == 0
                ? null
                : new HashSet<string>(c.TypeDef.TypeParameters.Select(p => p.Name)));

        private string FieldCppIn(ConcreteType c, CppField f)
        {
            using (ParamScope(c))
                return FieldCppOrNull(f);
        }

        private static IReadOnlyList<string> GenericParamNames(ConcreteType c)
            => c == null ? Array.Empty<string>() : c.TypeDef.TypeParameters.Select(p => p.Name).ToList();

        private static string TemplatePrefix(ConcreteType c)
        {
            var ps = GenericParamNames(c);
            return ps.Count == 0 ? "" : $"template <{ps.Select(p => "class " + p).JoinStringsWithComma()}> ";
        }

        /// <summary>The struct's own name as a type: Counted&lt;T&gt; inside its template, Name otherwise.</summary>
        private static string SelfTypeName(string name, ConcreteType c)
        {
            var ps = GenericParamNames(c);
            return ps.Count == 0 ? name : $"{name}<{ps.JoinStringsWithComma()}>";
        }

        // ---- type variables as template parameters ------------------------------------
        //
        // A generic function ($T, or the zonked _T0, or the T of a generic type such as Array<T>) is a
        // function template: every type variable the signature or body names becomes a template parameter
        // (T of the generic type keeps its name, $T/_T0 become TV0, TV1, ...). A call site resolves against
        // the template by matching its argument types to the parameter types (FindCpu).

        private Dictionary<string, string> _tvMap;
        private List<string> _tvOrder;
        private HashSet<string> _tvFixed;
        private ConcreteType _tvOwner;

        private void BeginCpuTemplateVars(ConcreteType ct)
        {
            if (!IsCpu)
                return;
            _tvMap = new Dictionary<string, string>();
            _tvOrder = new List<string>();
            _tvFixed = new HashSet<string>(GenericParamNames(ct));
            _tvOwner = ct;
        }

        private void EndCpuTemplateVars()
        {
            _tvMap = null;
            _tvOrder = null;
            _tvFixed = null;
            _tvOwner = null;
        }

        /// <summary>Array2D written without arguments inside Array2D's own member functions means Array2D&lt;T&gt;.</summary>
        private string OwnerSelfName(TypeInstance ti)
        {
            if (_tvOwner == null || ti.Args.Count != 0 || ti.Name != _tvOwner.TypeDef.Name || _tvOwner.TypeDef.TypeParameters.Count == 0)
                return null;
            var ps = GenericParamNames(_tvOwner);
            foreach (var p in ps)
                if (!_tvMap.ContainsKey(p))
                {
                    _tvMap[p] = p;
                    _tvOrder.Add(p);
                }
            return $"{ti.Name}<{ps.JoinStringsWithComma()}>";
        }

        private List<string> CpuTemplateVarsInUse() => _tvOrder == null ? new List<string>() : _tvOrder.ToList();

        private static bool IsTypeVariableName(string n)
            => n.StartsWith("$") || (n.Length > 2 && n[0] == '_' && n[1] == 'T' && n.Skip(2).All(char.IsDigit));

        private string TemplateVarFor(TypeInstance ti)
        {
            if (_tvMap == null || ti.Args.Count != 0)
                return null;
            var n = ti.Name;
            var isVar = ti.Def.Kind == Ara3D.Geometry.AST.TypeKind.TypeVariable || IsTypeVariableName(n);
            var isOwnerParam = ti.Def.Kind == Ara3D.Geometry.AST.TypeKind.TypeParameter && _tvFixed.Contains(n);
            if (!isVar && !isOwnerParam)
                return null;
            if (!_tvMap.TryGetValue(n, out var cpp))
            {
                cpp = isOwnerParam ? n : "TV" + _tvMap.Count;
                _tvMap[n] = cpp;
                _tvOrder.Add(cpp);
            }
            return cpp;
        }

        private bool IsIgnoredType(string name)
            => IgnoredTypes.Contains(name) && !(IsCpu && (name == "Array2D" || name == "Array3D"));

        private bool IsExcludedTupleOrFunction(string name)
            => IsCpu
                ? name.StartsWith("Function") && name.Length > 8 && char.IsDigit(name[name.Length - 1])
                : IsTupleOrFunctionType(name);

        /// <summary>Counted&lt;Vector3D&gt;, List&lt;T&gt; and friends; null when this is not a generic instance or an argument is not representable.</summary>
        private string CpuGenericInstanceName(TypeInstance ti)
        {
            var name = ti.Name;
            var tv = TemplateVarFor(ti) ?? OwnerSelfName(ti);
            if (tv != null)
                return tv;
            if (_typeParamScope != null && ti.Def.Kind == Ara3D.Geometry.AST.TypeKind.TypeParameter && ti.Args.Count == 0 && _typeParamScope.Contains(name))
                return name;
            var isBuilder = (name == "List" || name == "Buffer") && ti.Args.Count == 1;
            if (!isBuilder && !(ti.Def.TypeParameters.Count > 0 && StructNames.Contains(name)))
                return null;
            if (ti.Args.Count == 0 || (!isBuilder && ti.Args.Count != ti.Def.TypeParameters.Count))
                return null;
            var args = ti.Args.Select(CppNameForInstance).ToList();
            return args.Any(a => a == null) ? null : $"{name}<{args.JoinStringsWithComma()}>";
        }

        private string CpuDefaultValueExpr(string cppType)
        {
            if (cppType == NumberCpp)
                return CpuNumberLiteral("0.0");
            switch (cppType)
            {
                case "int32_t": return "0";
                case "bool": return "false";
                case "char16_t": return "'\\0'";
                case "String": return "String()";
                default: return $"{cppType}{{}}";
            }
        }

        // ---- signatures ---------------------------------------------------------

        private static string StripQualifier(string text)
        {
            var i = text.IndexOf("PLATO_FN ", StringComparison.Ordinal);
            return i < 0 ? text : text.Remove(i, "PLATO_FN ".Length);
        }

        private static string TemplateHeader(IReadOnlyList<string> names)
            => names.Count == 0 ? "" : $"template<{names.Select(n => "class " + n).JoinStringsWithComma()}> ";

        /// <summary>
        /// Parameter types for a Cpu function. A function-typed parameter becomes a template parameter
        /// (F0, F1, ...), so the body writer can pass lambdas at call sites with no std::function.
        /// </summary>
        private List<string> CpuParameterTypes(List<(string Plato, Func<string> Cpp, bool Interface, TypeInstance Type)> ps, List<string> templateNames, ConcreteType owner)
        {
            var result = new List<string>();
            foreach (var (plato, cpp, isInterface, paramType) in ps)
            {
                if (plato != null && plato.StartsWith("Function") && plato.Length > 8 && char.IsDigit(plato[plato.Length - 1]))
                {
                    var name = "F" + templateNames.Count;
                    templateNames.Add(name);
                    result.Add(name);
                }
                else if (isInterface && result.Count == 0 && OwnerSelfForInterface(owner, plato) is string self)
                {
                    // The receiver of an interface member: one concrete overload per implementing type
                    // (Plato's own dispatch), so overloads of one name over different interfaces never collide.
                    BindInterfaceTypeArguments(owner, paramType);
                    result.Add(self);
                }
                else if (isInterface && _tvMap != null)
                {
                    // An interface-typed parameter is one template parameter; At, Count and the rest the
                    // interface promises resolve on the argument's concrete type by overload.
                    var name = "TV" + _tvMap.Count;
                    _tvMap["#interface" + _tvMap.Count] = name;
                    _tvOrder.Add(name);
                    result.Add(name);
                }
                else
                {
                    result.Add(cpp());
                }
            }
            return result;
        }

        /// <summary>
        /// The receiver of <c>First(self: IIndexable&lt;$T&gt;): $T</c> on Array&lt;T&gt;: the interface's type variable
        /// is the owner's own argument for that interface (T), not a template parameter of its own.
        /// </summary>
        private void BindInterfaceTypeArguments(ConcreteType owner, TypeInstance iface)
        {
            if (owner == null || iface == null || _tvMap == null || iface.Args.Count == 0)
                return;
            var impl = owner.AllInterfaces.FirstOrDefault(i => i.Name == iface.Name && i.TypeExpression.TypeArgs.Count == iface.Args.Count);
            if (impl == null)
                return;
            for (var k = 0; k < iface.Args.Count; k++)
            {
                var arg = iface.Args[k];
                if (arg.Args.Count != 0 || !(arg.Def.Kind == Ara3D.Geometry.AST.TypeKind.TypeVariable || IsTypeVariableName(arg.Name)) || _tvMap.ContainsKey(arg.Name))
                    continue;
                var bound = CppTypeName(impl.TypeExpression.TypeArgs[k]);
                if (bound == null)
                    continue;
                _tvMap[arg.Name] = bound;
            }
        }

        /// <summary>The owner as a C++ type when it implements the named interface; null otherwise.</summary>
        private string OwnerSelfForInterface(ConcreteType owner, string iface)
        {
            if (owner == null || _tvMap == null)
                return null;
            if (!owner.AllInterfaces.Any(i => { var t = i.ToString(); return t == iface || t.StartsWith(iface + "<"); }))
                return null;
            var ps = GenericParamNames(owner);
            if (ps.Count == 0)
                return CppNameFor(owner.TypeDef.Name);
            foreach (var p in ps)
                if (!_tvMap.ContainsKey(p))
                {
                    _tvMap[p] = p;
                    _tvOrder.Add(p);
                }
            return SelfTypeName(owner.TypeDef.Name, owner);
        }

        /// <summary>True for a parameter type that is an interface other than Array/IArray (those are plato::Array).</summary>
        private static bool IsInterfaceParameter(TypeInstance ti)
            => ti != null && ti.Def != null && ti.Def.Kind == Ara3D.Geometry.AST.TypeKind.Interface
               && ti.Name != "Array" && ti.Name != "IArray";

        private static bool IsTemplateParamType(string t)
            => t != null && t.Length >= 2 && t[0] == 'F' && t.Skip(1).All(char.IsDigit);

        /// <summary>Array operations plato_cpu.hpp defines as templates on Array&lt;T&gt;; emitting the Plato body would collide.</summary>
        private static readonly HashSet<string> CpuPreludeArrayNames = new HashSet<string>
        {
            "Slice", "Zip", "IndexOf", "Freeze", "Take", "Skip", "Reverse", "Reduce", "Range", "Prepend", "MapRange", "ParallelMapRange", "Map", "ParallelMap",
            "GetHashCode", "FlatMap", "EmptyList", "Count", "Contains", "Concatenate", "At", "Append", "Any", "All", "AddRange",
        };

        /// <summary>Bodiless functions whose first parameter is an Array of a primitive but whose result is not: the prelude defines them.</summary>
        private static readonly HashSet<string> CpuPreludeArrayIntrinsics = new HashSet<string>
        {
            "FromCharacters", "FromIntegers", "JoinBytes", "Int32sToBytes", "Float64sToBytes",
        };

        internal static bool IsPreludeArrayTemplate(string name, IReadOnlyList<string> paramTypes)
            => CpuPreludeArrayNames.Contains(name)
               && (paramTypes.Any(t => t.StartsWith("Array<")) || name == "Range" || name == "MapRange" || name == "ParallelMapRange" || name == "EmptyList");

        // ---- bodiless functions --------------------------------------------------

        private void EmitCpuBodiless(ConcreteType ct, FunctionInstance fi, string label,
            IReadOnlyList<string> paramNames, IReadOnlyList<string> paramTypes, string ret)
        {
            var owner = ct.TypeDef.Name;
            var sigKey = SignatureKey(fi.Name, paramTypes);
            if (!_claimedSignatures.Add(sigKey))
                return;

            var parameters = paramTypes.Zip(paramNames, ParameterDeclaration).JoinStringsWithComma();
            var sig = $"PLATO_FN {ret} {FunctionName(fi.Name)}({parameters})";
            var a = paramNames.Count > 0 ? paramNames[0] : null;
            var b = paramNames.Count > 1 ? paramNames[1] : null;

            // A case factory of a closed sum: set Kind and the case's own flattened fields.
            if (ct.TypeDef.IsSum)
            {
                var cs = ct.TypeDef.Cases.FirstOrDefault(c => c.Name == fi.Name);
                if (cs != null && cs.Fields.Count == paramNames.Count)
                {
                    Add(label, sigKey, sig, sig + Sums.Construct(owner, cs, paramNames), null);
                    return;
                }
            }

            // Angle-valued intrinsics need the Angle struct, which the prelude cannot see.
            var mentionsAngle = ret == "Angle" || paramTypes.Any(t => t == "Angle");
            if (mentionsAngle)
            {
                string body = null;
                switch ($"{owner}.{fi.Name}")
                {
                    case "Number.Acos": body = $"Angle{{ std::acos({a}) }}"; break;
                    case "Number.Asin": body = $"Angle{{ std::asin({a}) }}"; break;
                    case "Number.Atan": body = $"Angle{{ std::atan({a}) }}"; break;
                    case "Number.Atan2": body = $"Angle{{ std::atan2({a}, {b}) }}"; break;
                    case "Angle.Radians": body = $"{a}.Radians"; break;
                    case "Angle.Cos": body = $"std::cos({a}.Radians)"; break;
                    case "Angle.Sin": body = $"std::sin({a}.Radians)"; break;
                    case "Angle.Tan": body = $"std::tan({a}.Radians)"; break;
                }
                if (body != null)
                {
                    Add(label, sigKey, sig, $"{sig} {{ return {body}; }}", null);
                    return;
                }
                _claimedSignatures.Remove(sigKey);
                Skipped.Add($"{label}: Angle intrinsic without a {Dialect.DisplayName()} mapping");
                return;
            }

            if ((CpuPreludeOwners.Contains(owner) || (owner == "Array" && CpuPreludeArrayIntrinsics.Contains(fi.Name)))
                && PreludeNames.Contains(FunctionName(fi.Name)))
            {
                // The prelude defines it under the same name; record the key so callers resolve.
                _emitted.Add(new Emitted { Label = label, Key = sigKey, Prototype = "", Definition = "", Provided = true });
                return;
            }

            // A function the library declares and defers ("OffsetSecondDerivative(...): Vector3D;"): the C#
            // output throws NotImplementedException; the C++ output stops (PLATO_STOP), with the same reach.
            if (!CpuPreludeOwners.Contains(owner) && StructNames.Contains(owner) && ret != null)
            {
                // A generic owner's member is a template over the owner's type parameters.
                var vars = CpuTemplateVarsInUse();
                var tsig = vars.Count == 0 ? sig : TemplateHeader(vars) + sig;
                // IEquatable's members on a record: the structural operators of plato_types.hpp.
                var structural = paramNames.Count == 2 && ret == "bool"
                    ? fi.Name == "Equals" ? $"{a} == {b}" : fi.Name == "NotEquals" ? $"{a} != {b}" : null
                    : null;
                Add(label, sigKey, tsig, structural != null ? $"{tsig} {{ return {structural}; }}" : $"{tsig} {{ PLATO_STOP(); }}", null, vars);
                return;
            }

            _claimedSignatures.Remove(sigKey);
            Skipped.Add($"{label}: intrinsic without a {Dialect.DisplayName()} mapping");
        }

        // ---- fixed-size IArrayLike members ---------------------------------------

        private HashSet<string> EmitCpuArrayLikeMembers(string name, IReadOnlyList<string> fields, string elem, HashSet<string> handled)
        {
            var n = fields.Count;
            var chain = "self." + fields[n - 1];
            for (var i = n - 2; i >= 0; i--)
                chain = $"(i <= {i} ? self.{fields[i]} : {chain})";
            AddGenerated("At", new[] { name, "int32_t" }, $"PLATO_FN {elem} At({name} self, int32_t i)", $" {{ return {chain}; }}");
            handled.Add("At");
            AddGenerated("Count", new[] { name }, $"PLATO_FN int32_t ToCount({name} self)", $" {{ return {n}; }}");
            handled.Add("Count");
            AddGenerated("NumComponents", new[] { name }, $"PLATO_FN int32_t NumComponents({name} self)", $" {{ return {n}; }}");
            handled.Add("NumComponents");

            var stores = fields.Select((f, i) => $" p[{i}] = self.{f};").JoinStrings("");
            AddGenerated("Components", new[] { name }, $"PLATO_FN Array<{elem}> Components({name} self)",
                $" {{ {elem}* p = arena_alloc<{elem}>({n});{stores} return make_array(p, {n}); }}");
            handled.Add("Components");

            var fromArr = Enumerable.Range(0, n).Select(i => $"c.data[{i}]").JoinStringsWithComma();
            AddGenerated("CreateFromComponents", new[] { name, $"Array<{elem}>" },
                $"PLATO_FN {name} CreateFromComponents({name} _, Array<{elem}> c)", $" {{ return {name}{{ {fromArr} }}; }}");
            handled.Add("CreateFromComponents");
            var broadcast = Enumerable.Range(0, n).Select(_ => "x").JoinStringsWithComma();
            AddGenerated("CreateFromComponent", new[] { name, elem },
                $"PLATO_FN {name} CreateFromComponent({name} _, {elem} x)", $" {{ return {name}{{ {broadcast} }}; }}");
            handled.Add("CreateFromComponent");

            AddTemplate($"template <typename F> PLATO_FN {name} MapComponents({name} x, F f)",
                $" {{ return {name}{{ {fields.Select(f => $"f(x.{f})").JoinStringsWithComma()} }}; }}");
            handled.Add("MapComponents");
            AddTemplate($"template <typename F> PLATO_FN {name} ZipComponents({name} a, {name} b, F f)",
                $" {{ return {name}{{ {fields.Select(f => $"f(a.{f}, b.{f})").JoinStringsWithComma()} }}; }}");
            AddTemplate($"template <typename F> PLATO_FN {name} ZipComponents({name} a, {name} b, {name} c, F f)",
                $" {{ return {name}{{ {fields.Select(f => $"f(a.{f}, b.{f}, c.{f})").JoinStringsWithComma()} }}; }}");
            handled.Add("ZipComponents");
            AddTemplate($"template <typename F> PLATO_FN bool AllZipComponents({name} a, {name} b, F f)",
                $" {{ return {string.Join(" && ", fields.Select(f => $"f(a.{f}, b.{f})"))}; }}");
            AddTemplate($"template <typename F> PLATO_FN bool AllZipComponents({name} a, {name} b, {name} c, F f)",
                $" {{ return {string.Join(" && ", fields.Select(f => $"f(a.{f}, b.{f}, c.{f})"))}; }}");
            handled.Add("AllZipComponents");
            AddTemplate($"template <typename F> PLATO_FN bool AnyZipComponents({name} a, {name} b, F f)",
                $" {{ return {string.Join(" || ", fields.Select(f => $"f(a.{f}, b.{f})"))}; }}");
            AddTemplate($"template <typename F> PLATO_FN bool AnyZipComponents({name} a, {name} b, {name} c, F f)",
                $" {{ return {string.Join(" || ", fields.Select(f => $"f(a.{f}, b.{f}, c.{f})"))}; }}");
            handled.Add("AnyZipComponents");
            AddTemplate($"template <typename F> PLATO_FN bool AllComponents({name} x, F f)",
                $" {{ return {string.Join(" && ", fields.Select(f => $"f(x.{f})"))}; }}");
            handled.Add("AllComponents");
            AddTemplate($"template <typename F> PLATO_FN bool AnyComponent({name} x, F f)",
                $" {{ return {string.Join(" || ", fields.Select(f => $"f(x.{f})"))}; }}");
            handled.Add("AnyComponent");

            var revInits = Enumerable.Range(0, n).Select(i => $"self.{fields[n - 1 - i]}").JoinStringsWithComma();
            AddGenerated("Reverse", new[] { name }, $"PLATO_FN {name} Reverse({name} self)", $" {{ return {name}{{ {revInits} }}; }}");
            handled.Add("Reverse");
            return handled;
        }

        /// <summary>
        /// The IIndexable members of a type whose only field is an Array&lt;E&gt; (VectorN): the same set as the fixed-size
        /// generator, with the length read from the array instead of fixed.
        /// </summary>
        private HashSet<string> EmitCpuDynamicArrayMembers(string name, string field, string arrayType, HashSet<string> handled)
        {
            var elem = arrayType.Substring("Array<".Length, arrayType.Length - "Array<".Length - 1);
            AddGenerated("At", new[] { name, "int32_t" }, $"PLATO_FN {elem} At({name} self, int32_t i)", $" {{ return At(self.{field}, i); }}");
            handled.Add("At");
            AddGenerated("Count", new[] { name }, $"PLATO_FN int32_t ToCount({name} self)", $" {{ return self.{field}.count; }}");
            handled.Add("Count");
            AddGenerated("NumComponents", new[] { name }, $"PLATO_FN int32_t NumComponents({name} self)", $" {{ return self.{field}.count; }}");
            handled.Add("NumComponents");
            AddGenerated("Components", new[] { name }, $"PLATO_FN {arrayType} Components({name} self)", $" {{ return self.{field}; }}");
            handled.Add("Components");
            AddGenerated("CreateFromComponents", new[] { name, arrayType },
                $"PLATO_FN {name} CreateFromComponents({name} _, {arrayType} c)", $" {{ return {name}{{ c }}; }}");
            handled.Add("CreateFromComponents");
            AddTemplate($"template <typename F> PLATO_FN {name} MapComponents({name} x, F f)",
                $" {{ int32_t n = x.{field}.count; {elem}* p = arena_alloc<{elem}>(n); for (int32_t i = 0; i < n; i++) p[i] = f(x.{field}.data[i]); return {name}{{ make_array(p, n) }}; }}");
            handled.Add("MapComponents");
            AddTemplate($"template <typename F> PLATO_FN {name} ZipComponents({name} a, {name} b, F f)",
                $" {{ int32_t n = a.{field}.count < b.{field}.count ? a.{field}.count : b.{field}.count; {elem}* p = arena_alloc<{elem}>(n); for (int32_t i = 0; i < n; i++) p[i] = f(a.{field}.data[i], b.{field}.data[i]); return {name}{{ make_array(p, n) }}; }}");
            AddTemplate($"template <typename F> PLATO_FN {name} ZipComponents({name} a, {name} b, {name} c, F f)",
                $" {{ int32_t n = a.{field}.count; if (b.{field}.count < n) n = b.{field}.count; if (c.{field}.count < n) n = c.{field}.count; {elem}* p = arena_alloc<{elem}>(n); for (int32_t i = 0; i < n; i++) p[i] = f(a.{field}.data[i], b.{field}.data[i], c.{field}.data[i]); return {name}{{ make_array(p, n) }}; }}");
            handled.Add("ZipComponents");
            AddTemplate($"template <typename F> PLATO_FN bool AllZipComponents({name} a, {name} b, F f)",
                $" {{ int32_t n = a.{field}.count < b.{field}.count ? a.{field}.count : b.{field}.count; for (int32_t i = 0; i < n; i++) if (!f(a.{field}.data[i], b.{field}.data[i])) return false; return true; }}");
            AddTemplate($"template <typename F> PLATO_FN bool AllZipComponents({name} a, {name} b, {name} c, F f)",
                $" {{ int32_t n = a.{field}.count; if (b.{field}.count < n) n = b.{field}.count; if (c.{field}.count < n) n = c.{field}.count; for (int32_t i = 0; i < n; i++) if (!f(a.{field}.data[i], b.{field}.data[i], c.{field}.data[i])) return false; return true; }}");
            handled.Add("AllZipComponents");
            AddTemplate($"template <typename F> PLATO_FN bool AnyZipComponents({name} a, {name} b, F f)",
                $" {{ int32_t n = a.{field}.count < b.{field}.count ? a.{field}.count : b.{field}.count; for (int32_t i = 0; i < n; i++) if (f(a.{field}.data[i], b.{field}.data[i])) return true; return false; }}");
            handled.Add("AnyZipComponents");
            AddTemplate($"template <typename F> PLATO_FN bool AllComponents({name} x, F f)",
                $" {{ for (int32_t i = 0; i < x.{field}.count; i++) if (!f(x.{field}.data[i])) return false; return true; }}");
            handled.Add("AllComponents");
            AddTemplate($"template <typename F> PLATO_FN bool AnyComponent({name} x, F f)",
                $" {{ for (int32_t i = 0; i < x.{field}.count; i++) if (f(x.{field}.data[i])) return true; return false; }}");
            handled.Add("AnyComponent");
            return handled;
        }

        // ---- top level -----------------------------------------------------------

        private CppWriter WriteAllCpu()
        {
            if (CpuOptions.FloatNumbers && CpuOptions.SimdKernels)
                throw new InvalidOperationException("--cpp-simd-kernels computes with 64-bit numbers and cannot be used with --cpp-number=float.");
            ComputeStructs();
            WriteCpuReflection();
            CollectConstants();
            CollectMemberFunctions();
            EmitDemanded();
            // The refinement pass's clones: each emitted body may name deferred functions and request further clones.
            while (DrainSumClones())
                EmitDemanded();
            WriteCpuCasePredicates();
            PruneCpu();

            var live = KeptFromRoots(_emitted.Where(e => !e.Pruned).ToList());
            FunctionsEmitted = live.Count(e => !e.Provided);
            WritePassFiles(live);

            foreach (var file in CppCpuPrelude.FilesFor(CpuOptions))
                Files[file.Key] = new StringBuilder(file.Value);
            Files["plato_types.hpp"] = new StringBuilder(BuildCpuTypesHeader());
            Files["plato_functions.hpp"] = new StringBuilder(BuildCpuFunctionsHeader(live));
            var n = 0;
            foreach (var text in BuildCpuFunctionFiles(live))
                Files[$"plato_functions_{n++}.cpp"] = new StringBuilder(text);
            n = 0;
            foreach (var text in BuildCpuJsonFiles())
            {
                var name = n == 0 ? "plato_json.cpp" : $"plato_json_{n}.cpp";
                Files[name] = new StringBuilder(text);
                n++;
            }
            Files["plato_skipped.txt"] = new StringBuilder(Skipped.Count == 0 ? "" : string.Join("\n", Skipped) + "\n");
            EmitStringPool();
            return this;
        }

        private const string Banner = "// Autogenerated by Plato.CppWriter (C++ cpu64i32): DO NOT EDIT\n";

        // ---- the string pool (--cpp-string-pool, TKT-1223) -----------------------------------------------------------

        private const string StringPoolUnit = "plato_strings.cpp";

        /// <summary>The declaration the types header carries when the pool is on: the table and the macro every site spells.</summary>
        private const string StringPoolDeclaration =
            "// String constants (--cpp-string-pool): one table of the program's distinct constants, each a view of a UTF-16\n"
            + "// literal (plato_strings.cpp); PLATO_SP(i) reads constant i as a const String&.\n"
            + "extern const String string_pool[];\n"
            + "#define PLATO_SP(i) (::plato::string_pool[i])\n\n";

        /// <summary>
        /// With <see cref="PooledStringLiterals"/> in force, renumbers the <c>PLATO_SP(n)</c> sites over every emitted file so the
        /// table holds only the constants the surviving functions spell, numbered by first appearance (files in name order),
        /// and writes plato_strings.cpp: <c>const String string_pool[N]</c> initialized from UTF-16 literals. A String is a
        /// view, so each entry is a pointer to its <c>u"..."</c> literal and a length: the table is constant-initialized
        /// (no code runs before main, nothing is allocated or destroyed), the code units are in static storage and outlive
        /// every arena reset, and every thread may read them.
        /// </summary>
        private void EmitStringPool()
        {
            if (!(Policies.Strings is PooledStringLiterals pool))
                return;
            var site = new System.Text.RegularExpressions.Regex(@"PLATO_SP\((\d+)\)");
            var renumbered = new Dictionary<int, int>();
            var texts = new List<string>();
            foreach (var name in Files.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList())
            {
                var text = Files[name].ToString();
                var replaced = site.Replace(text, m =>
                {
                    var provisional = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                    if (!renumbered.TryGetValue(provisional, out var i))
                    {
                        i = texts.Count;
                        renumbered.Add(provisional, i);
                        texts.Add(pool.Texts[provisional]);
                    }
                    return $"PLATO_SP({i.ToString(System.Globalization.CultureInfo.InvariantCulture)})";
                });
                if (!ReferenceEquals(replaced, text))
                    Files[name] = new StringBuilder(replaced);
            }
            StringPoolCount = texts.Count;
            Files["plato_types.hpp"].Replace("\nnamespace plato {\n\n", "\nnamespace plato {\n\n" + StringPoolDeclaration);
            var sb = new StringBuilder();
            sb.Append(Banner)
              .Append($"// The program's string constants (--cpp-string-pool): {texts.Count} distinct texts, one table of views of literals.\n")
              .Append("#include \"plato_types.hpp\"\n\nnamespace plato {\n\n")
              .Append($"const String string_pool[{Math.Max(texts.Count, 1)}] = {{\n");
            if (texts.Count == 0)
                sb.Append("    String(),\n");
            for (var i = 0; i < texts.Count; i++)
                sb.Append($"    String(u\"{EscapeCppU16String(texts[i])}\", {texts[i].Length}), // {i}\n");
            sb.Append("};\n\n} // namespace plato\n");
            Files[StringPoolUnit] = sb;
        }

        /// <summary>The distinct string constants the pool holds after pruning; 0 when the pool is off.</summary>
        public int StringPoolCount { get; private set; }

        /// <summary>The text as the inside of a <c>u"..."</c> literal: printable ASCII as is, the quote, backslash and question mark
        /// escaped (no trigraph forms), and every other code unit as a four-digit <c>\x</c> escape, which also writes a surrogate
        /// half as the code unit it is (a universal-character-name may not). A hex escape takes every hex digit that follows,
        /// so a literal is split (<c>" u"</c>) where a printable hex digit follows one.</summary>
        public static string EscapeCppU16String(string s)
        {
            var sb = new StringBuilder(s.Length + 2);
            var afterHex = false;
            foreach (var c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); afterHex = false; break;
                    case '"': sb.Append("\\\""); afterHex = false; break;
                    case '?': sb.Append("\\?"); afterHex = false; break;
                    case '\n': sb.Append("\\n"); afterHex = false; break;
                    case '\r': sb.Append("\\r"); afterHex = false; break;
                    case '\t': sb.Append("\\t"); afterHex = false; break;
                    default:
                        if (c >= 0x20 && c < 0x7F)
                        {
                            if (afterHex && Uri.IsHexDigit(c))
                                sb.Append("\" u\"");
                            sb.Append(c);
                            afterHex = false;
                        }
                        else
                        {
                            sb.Append("\\x").Append(((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
                            afterHex = true;
                        }
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>All emitted structs including the synthesized Angle, in dependency order.</summary>
        private IEnumerable<(string Name, List<CppField> Fields, ConcreteType Type)> CpuStructs()
            => AllCpuStructs().Where(s => _keptStructs == null || _keptStructs.Contains(s.Name));

        private IEnumerable<(string Name, List<CppField> Fields, ConcreteType Type)> AllCpuStructs()
        {
            yield return ("Angle", new List<CppField> { new CppField("Radians", null, NumberCpp) }, null);
            foreach (var c in _structTypes)
                yield return (c.TypeDef.Name, StructFieldsOf(c), c);
        }

        private string BuildCpuTypesHeader(bool declarationsOnly = false)
        {
            var sb = new StringBuilder();
            if (!declarationsOnly)
                sb.Append(Banner).Append("#pragma once\n#include \"plato_cpu.hpp\"\n#include <cstring>\n#include <utility>\n\nnamespace plato {\n\n");
            foreach (var s in CpuStructs())
                sb.Append($"{TemplatePrefix(s.Type)}struct {s.Name};\n");
            sb.Append('\n');

            foreach (var s in CpuStructs())
                AppendCpuStruct(sb, s);

            if (declarationsOnly)
                return sb.ToString();
            sb.Append(@"// Structural equality and hash helpers (arrays compare element-wise).
template <class T> inline bool eq_(const T& a, const T& b) { return a == b; }
template <class T> inline bool eq_(const Array<T>& a, const Array<T>& b)
{
    if (a.count != b.count) return false;
    for (int32_t i = 0; i < a.count; i++) if (!eq_(a.data[i], b.data[i])) return false;
    return true;
}
inline int32_t mix_(int32_t h, int32_t v) { return (int32_t)(((uint32_t)h * 16777619u) ^ (uint32_t)v); }
inline int32_t hash_(double x) { uint64_t u; std::memcpy(&u, &x, sizeof u); return (int32_t)(u ^ (u >> 32)); }
inline int32_t hash_(int32_t x) { return x; }
inline int32_t hash_(bool x) { return x ? 1 : 0; }
inline int32_t hash_(char16_t x) { return (int32_t)x; }
inline int32_t hash_(const Bytes& b) { return Hash(b); }
inline int32_t hash_(const String& s) { int32_t h = 17; for (char16_t c : s) h = mix_(h, (int32_t)c); return h; }
template <class T> inline int32_t hash_(const Array<T>& a) { return a.count; }

".Replace("\r\n", "\n").Replace("inline bool eq_", (CpuOptions.Passes ? "PLATO_CELL " : "") + "inline bool eq_"));  // the literal must not inherit the checkout's line endings
            foreach (var s in CpuStructs())
            {
                var n = s.Name;
                string cond;
                if (s.Type != null && s.Type.TypeDef.IsSum)
                    cond = Sums.EqualsCondition(SelfTypeName(n, s.Type), s.Type.TypeDef.Cases);
                else
                {
                    cond = s.Fields.Count == 0 ? "true"
                        : s.Fields.Select(f => $"eq_(a.{EscapeName(f.Name)}, b.{EscapeName(f.Name)})").JoinStrings(" && ");
                }
                var tn = SelfTypeName(n, s.Type);
                var tp = TemplatePrefix(s.Type);
                var cell = CpuOptions.Passes && (s.Type == null || s.Fields.All(f => HoldsNoArenaMemory(f.Type))) ? "PLATO_CELL " : "";
                sb.Append($"{tp}{cell}inline bool operator==(const {tn}& a, const {tn}& b) {{ return {cond}; }}\n");
                sb.Append($"{tp}{cell}inline bool operator!=(const {tn}& a, const {tn}& b) {{ return !(a == b); }}\n");
                if (tp.Length > 0)
                    sb.Append($"{tp}inline int32_t hash_(const {tn}& a){GenericHashBody(s)}\n");
            }
            if (CpuOptions.Passes)
                sb.Append("\n// The arrays in each record, for plato_passes.hpp\n").Append(ArrayVisitors());
            sb.Append("\n// JSON (definitions in plato_json.cpp)\n");
            foreach (var s in CpuStructs().Where(s => GenericParamNames(s.Type).Count == 0))
            {
                sb.Append($"void from_json(const Json& j, {s.Name}& v);\n");
                sb.Append($"Json to_json(const {s.Name}& v);\n");
            }
            // A template's JSON is defined here: it can only be instantiated where it is visible.
            foreach (var s in CpuStructs().Where(s => GenericParamNames(s.Type).Count > 0))
            {
                var tn = SelfTypeName(s.Name, s.Type);
                var tp = TemplatePrefix(s.Type);
                sb.Append($"{tp}inline void from_json(const Json& j, {tn}& v)\n{{\n");
                sb.Append(JsonReadMembers(s));
                sb.Append("}\n");
                sb.Append($"{tp}inline Json to_json(const {tn}& v)\n{{\n    Json j = Json::Object();\n");
                sb.Append(JsonWriteMembers(s));
                sb.Append("    return j;\n}\n");
            }
            sb.Append("\n} // namespace plato\n");
            return sb.ToString();
        }

        /// <summary>A C++ type with the namespace on each name that Plato supplies: these start with a capital, those of C++ do not.
        /// Inside a struct a field hides a type of the same name (<c>Angle Angle;</c>), and nvcc then rejects the bare name in an operator. The type names no template parameter.</summary>
        private static string QualifiedInPlato(string cppType)
            => PlatoTypeNameInCpp.Replace(cppType, "plato::$0");

        private static readonly System.Text.RegularExpressions.Regex PlatoTypeNameInCpp = new(@"(?<![\w:])[A-Z]\w*");

        /// <summary>The type of a field, qualified on each name that a field of the same struct hides: after <c>Duration Duration;</c>
        /// the bare name means the field, so <c>Duration Delay;</c> does not compile. Only the Cpu dialect has its structs in a namespace.</summary>
        private string FieldTypeBesides(string cppType, IReadOnlyCollection<string> fieldNames)
            => PlatoTypeNameInCpp.Replace(cppType, m => fieldNames.Contains(m.Value) ? (IsCpu ? "plato::" : "::") + m.Value : m.Value);

        /// <summary>The definition of one struct as plato_types.hpp spells it.</summary>
        private void AppendCpuStruct(StringBuilder sb, (string Name, List<CppField> Fields, ConcreteType Type) s)
        {
            sb.Append($"{TemplatePrefix(s.Type)}struct {s.Name}\n{{\n");
            if (s.Type != null && s.Type.TypeDef.IsSum)
                sb.Append(Sums.TagDeclarations(s.Type.TypeDef.Cases));
            using (ParamScope(s.Type))
            {
                if (s.Type != null && s.Type.TypeDef.IsSum)
                {
                    // A layout may put a case's fields in a struct of their own, under their short names.
                    var names = s.Type.TypeDef.Cases.SelectMany(c => c.Fields).Select(f => EscapeName(f.Name)).Except(GenericParamNames(s.Type)).ToHashSet();
                    sb.Append(Sums.MemberDeclarations(s.Name, s.Type.TypeDef.Cases, f => FieldTypeBesides(CppTypeName(f), names)));
                    // A case need not mention every parameter. The instantiated sum supplies them all.
                    if (s.Type.TypeDef.TypeParameters.Count > 0)
                        foreach (var cs in s.Type.TypeDef.Cases)
                        {
                            var values = cs.Fields.Select((_, i) => $"p{i}").ToList();
                            var parameters = cs.Fields.Zip(values, (f, name) =>
                                $"{CppTypeName(new CppField(f.FlatName, f.Type))} {name}");
                            sb.Append($"    static {s.Name} make_{cs.Name}({parameters.JoinStringsWithComma()})");
                            sb.Append(Sums.Construct(s.Name, cs, values)).Append("\n");
                        }
                }
                else
                {
                    var names = s.Fields.Select(f => EscapeName(f.Name)).ToHashSet();
                    foreach (var f in s.Fields)
                        sb.Append($"    {FieldTypeBesides(CppTypeName(f), names)} {EscapeName(f.Name)};\n");
                }
            }
            // A one-field wrapper unwraps implicitly, as the C# struct's implicit operator does
            // (a typed index passes where the intrinsic wants an int32_t).
            if (s.Name.StartsWith("Tuple") && s.Name.Length > 5 && char.IsDigit(s.Name[s.Name.Length - 1]) && GenericParamNames(s.Type).Count == s.Fields.Count && s.Fields.Count >= 2)
            {
                // (a, b) converts to any record built from its components, as the C# implicit conversion does.
                var ps = GenericParamNames(s.Type);
                var decl = ps.Select(p => $"std::declval<{p}>()").JoinStringsWithComma();
                var vals = s.Fields.Select(f => EscapeName(f.Name)).JoinStringsWithComma();
                sb.Append($"    template <class R, class = decltype(R{{ {decl} }})> {(CpuOptions.Passes ? "PLATO_CELL " : "")}operator R() const {{ return R{{ {vals} }}; }}\n");
            }
            if (s.Name != "Angle" && s.Fields.Count == 1 && !(s.Type != null && s.Type.TypeDef.IsSum) && GenericParamNames(s.Type).Count == 0)
                sb.Append($"    {(CpuOptions.Passes && HoldsNoArenaMemory(s.Fields[0].Type) ? "PLATO_CELL " : "")}operator {QualifiedInPlato(CppTypeName(s.Fields[0]))}() const {{ return {EscapeName(s.Fields[0].Name)}; }}\n");
            sb.Append("};\n");
            AppendDeductionGuide(sb, s);
            sb.Append("\n");
        }

        /// <summary>template &lt;class T&gt; Counted(T, WorkBudget) -&gt; Counted&lt;T&gt;; so Counted{ v, w } deduces its arguments (C++17 has no aggregate deduction).</summary>
        private void AppendDeductionGuide(StringBuilder sb, (string Name, List<CppField> Fields, ConcreteType Type) s)
        {
            var ps = GenericParamNames(s.Type);
            if (ps.Count == 0 || s.Fields.Count == 0)
                return;
            string[] types;
            using (ParamScope(s.Type))
                types = s.Fields.Select(f => FieldCppOrNull(f)).ToArray();
            // Every parameter must appear in some field type, or it cannot be deduced.
            if (!ps.All(p => types.Any(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"\b" + p + @"\b"))))
                return;
            sb.Append($"{TemplatePrefix(s.Type)}{s.Name}({types.JoinStringsWithComma()}) -> {SelfTypeName(s.Name, s.Type)};\n");
        }

        /// <summary>The body of the hash of a generic instance: scalar, string and array-count fields only. Equal values hash equal; a
        /// field that holds a type parameter or a struct is left out, since not every such type has a hash.</summary>
        private string GenericHashBody((string Name, List<CppField> Fields, ConcreteType Type) s)
        {
            var ps = GenericParamNames(s.Type);
            string HashOf(CppField f)
            {
                var t = FieldCppOrNull(f);
                return t == null || StructNames.Contains(TemplateHead(t)) || ps.Any(p => System.Text.RegularExpressions.Regex.IsMatch(t, @"\b" + p + @"\b"))
                    ? null : $"hash_(a.{f.Access ?? EscapeName(f.Name)})";
            }
            using (ParamScope(s.Type))
                return s.Type.TypeDef.IsSum
                    ? Sums.HashBody(SelfTypeName(s.Name, s.Type), s.Type.TypeDef.Cases, HashOf)
                    : " { int32_t h = 17;" + s.Fields.Select(HashOf).Where(h => h != null).Select(h => $" h = mix_(h, {h});").JoinStrings("") + " return h; }";

            static string TemplateHead(string cpp) => cpp.Split('<')[0];
        }

        private string CppTypeName(CppField f)
            => FieldCppOrNull(f) ?? throw new CppUnsupportedException($"field '{f.Name}' is not representable in {Dialect.DisplayName()}");

        private string BuildCpuFunctionsHeader(List<Emitted> live)
        {
            var sb = new StringBuilder();
            sb.Append(Banner).Append($"#pragma once\n#include \"plato_types.hpp\"\n{(CpuOptions.Passes ? "#include \"plato_cells.hpp\"\n" : "")}\nnamespace plato {{\n\n// ---- Prototypes ----\n");
            foreach (var e in live.Where(e => !e.Provided && !IsCell(e)))
                sb.Append(e.Prototype).Append(";\n");
            sb.Append("\n// ---- Template definitions (a template must be defined where it is instantiated) ----\n");
            foreach (var e in live.Where(e => !e.Provided && e.IsTemplate))
                sb.Append(DefinitionOf(e).TrimEnd('\r', '\n')).Append("\n\n");
            sb.Append("} // namespace plato\n");
            return sb.ToString();
        }

        private IEnumerable<string> BuildCpuFunctionFiles(List<Emitted> live)
            => BuildCpuDefinitionFiles(live.Where(e => !e.Provided && !e.IsTemplate && !IsCell(e))
                    .Select(DefinitionOf),
                "#include \"plato_types.hpp\"\n#include \"plato_functions.hpp\"\n",
                UnitKind.Functions);

        private IEnumerable<string> BuildCpuDefinitionFiles(
            IEnumerable<string> definitions, string includes, UnitKind kind)
            => Policies.Units.Partition(definitions, Banner + includes + "\nnamespace plato {\n\n",
                "} // namespace plato\n", kind);

        private IEnumerable<string> BuildCpuJsonFiles()
            => BuildCpuDefinitionFiles(BuildCpuJsonDefinitions(),
                "// Each object writes every field, including inactive closed-sum fields.\n"
                + "#include \"plato_types.hpp\"\n", UnitKind.Json);

        private IEnumerable<string> BuildCpuJsonDefinitions()
        {
            foreach (var s in CpuStructs().Where(s => GenericParamNames(s.Type).Count == 0))
            {
                var sb = new StringBuilder();
                sb.Append($"void from_json(const Json& j, {s.Name}& v)\n{{\n");
                sb.Append(JsonReadMembers(s));
                sb.Append("}\n\n");
                sb.Append($"Json to_json(const {s.Name}& v)\n{{\n    Json j = Json::Object();\n");
                sb.Append(JsonWriteMembers(s));
                sb.Append("    return j;\n}\n");
                yield return sb.ToString();
            }
        }

        // ---- reflection helpers ----------------------------------------------------

        private void WriteCpuReflection()
        {
            // Angle: radians as a one-field struct; the Plato library sees it through these.
            AddGenerated("CreateFromComponent", new[] { "Angle", NumberCpp },
                $"PLATO_FN Angle CreateFromComponent(Angle _, {NumberCpp} x)", " { return Angle{ x }; }");
            AddGenerated("CreateFromComponents", new[] { "Angle", NumberCpp },
                $"PLATO_FN Angle CreateFromComponents(Angle _, {NumberCpp} x)", " { return Angle{ x }; }");
            AddGenerated("At", new[] { "Angle", "int32_t" },
                $"PLATO_FN {NumberCpp} At(Angle self, int32_t i)", " { return self.Radians; }");
            AddGenerated("Count", new[] { "Angle" }, "PLATO_FN int32_t ToCount(Angle self)", " { return 1; }");
            AddGenerated("NumComponents", new[] { "Angle" }, "PLATO_FN int32_t NumComponents(Angle self)", " { return 1; }");
            AddGenerated("Components", new[] { "Angle" }, $"PLATO_FN {NumberCpp} Components(Angle self)", " { return self.Radians; }");

            foreach (var s in CpuStructs().Where(s => GenericParamNames(s.Type).Count == 0))
            {
                var n = s.Name;
                AddGenerated("Equals", new[] { n, n }, $"PLATO_FN bool Equals(const {n}& a, const {n}& b)", " { return a == b; }");
                AddGenerated("NotEquals", new[] { n, n }, $"PLATO_FN bool NotEquals(const {n}& a, const {n}& b)", " { return a != b; }");
                AddGenerated("TypeName", new[] { n }, $"PLATO_FN String TypeName(const {n}& _)", $" {{ return {Policies.Strings.Literal(n, System.Text.Encoding.UTF8.GetByteCount(n))}; }}");

                string HashOf(CppField f)
                {
                    var cpp = FieldCppOrNull(f);
                    var member = "a." + (f.Access ?? EscapeName(f.Name));
                    return cpp != null && StructNames.Contains(cpp)
                        ? $"GetHashCode({member})"
                        : $"hash_({member})";
                }

                // IIndex promises Value(x); the typed indices satisfy it with their field.
                if (s.Type != null && s.Fields.Count == 1 && s.Fields[0].Name == "Value"
                    && s.Type.AllInterfaces.Any(i => i.ToString() == "IIndex"))
                    AddGenerated("Value", new[] { n }, $"PLATO_FN int32_t Value(const {n}& x)", " { return x.Value; }");

                string body;
                if (s.Type != null && s.Type.TypeDef.IsSum)
                    body = Sums.HashBody(n, s.Type.TypeDef.Cases, HashOf);
                else
                {
                    body = " { int32_t h = 17;" + s.Fields.Select(f => $" h = mix_(h, {HashOf(f)});").JoinStrings("") + " return h; }";
                }
                AddGenerated("GetHashCode", new[] { n }, $"PLATO_FN int32_t GetHashCode(const {n}& a)", body);

                // Per-case factories, called as Type.Case(x) = Case(Type{}, x) like every static member.
                if (s.Type != null && s.Type.TypeDef.IsSum)
                    foreach (var cs in s.Type.TypeDef.Cases)
                    {
                        var fieldTypes = cs.Fields.Select(f => FieldCppOrNull(new CppField(f.FlatName, f.Type))).ToList();
                        var ps = fieldTypes.Select((t, i) => ParameterDeclaration(t, $"p{i}")).Prepend($"{n} _").JoinStringsWithComma();
                        AddGenerated(cs.Name, fieldTypes.Prepend(n).ToArray(), $"PLATO_FN {n} {FunctionName(cs.Name)}({ps})",
                            Sums.Construct(n, cs, cs.Fields.Select((f, i) => $"p{i}").ToList()));
                    }
            }
        }

        /// <summary>The case predicates, after the library functions: a user function with a predicate's name and signature
        /// claims it first and keeps its own body (TKT-1204).</summary>
        private void WriteCpuCasePredicates()
        {
            foreach (var s in CpuStructs().Where(s => GenericParamNames(s.Type).Count == 0 && s.Type != null && s.Type.TypeDef.IsSum))
                foreach (var cs in s.Type.TypeDef.Cases)
                    AddGenerated(cs.PredicateName, new[] { s.Name }, $"PLATO_FN bool {cs.PredicateName}(const {s.Name}& s)",
                        Sums.PredicateBody(s.Name, cs));
        }

        // ---- pruning and reachability ------------------------------------------------

        private Emitted FindCpu(CallSite c, Dictionary<string, Emitted> byKey, ILookup<string, Emitted> byName, bool aliveOnly)
        {
            bool Ok(Emitted e) => e != null && (!aliveOnly || !e.Pruned) && !TakesAnotherKind(e, c);
            if (c.Types.All(t => t != null))
            {
                if (byKey.TryGetValue(SignatureKey(c.Name, c.Types), out var hit) && Ok(hit))
                    return hit;
                var promoted = c.Types.Select(t => t == "int32_t" ? NumberCpp : t);
                if (byKey.TryGetValue(SignatureKey(c.Name, promoted), out hit) && Ok(hit))
                    return hit;
            }
            foreach (var e in byName[c.Name])
            {
                if (!Ok(e))
                    continue;
                var open = e.Key.IndexOf('(');
                if (open < 0 || !e.Key.EndsWith(")"))
                    continue;
                var inner = e.Key.Substring(open + 1, e.Key.Length - open - 2);
                var ps = inner.Length == 0 ? new string[0] : inner.Split(new[] { ", " }, StringSplitOptions.None);
                if (ps.Length != c.Types.Count || !ps.Any(IsTemplateParamType))
                    continue;
                var match = true;
                for (var i = 0; i < ps.Length && match; i++)
                {
                    var t = c.Types[i];
                    if (IsTemplateParamType(ps[i]))
                        match = t == null;
                    else
                        match = t == ps[i] || t == "int32_t" && ps[i] == NumberCpp;
                }
                if (match)
                    return e;
            }
            foreach (var e in byName[c.Name])
            {
                if (!Ok(e) || e.TemplateVars == null)
                    continue;
                if (UnifiesWithTemplate(e, c))
                    return e;
            }
            return null;
        }

        /// <summary>A call's argument types against a function template's parameter types, with each type variable bound once.</summary>
        private static bool UnifiesWithTemplate(Emitted e, CallSite c)
        {
            var open = e.Key.IndexOf('(');
            if (open < 0 || !e.Key.EndsWith(")"))
                return false;
            var inner = e.Key.Substring(open + 1, e.Key.Length - open - 2);
            var vars = System.Text.RegularExpressions.Regex.Matches(inner, @"\b(?:F\d+|" + string.Join("|", e.TemplateVars.Select(System.Text.RegularExpressions.Regex.Escape)) + @")\b");
            var pattern = new StringBuilder("^");
            var bound = new HashSet<string>();
            var last = 0;
            foreach (System.Text.RegularExpressions.Match m in vars)
            {
                pattern.Append(System.Text.RegularExpressions.Regex.Escape(inner.Substring(last, m.Index - last)));
                pattern.Append(bound.Add(m.Value) ? $"(?<{m.Value}>[^,]+?(?:<.*>)?)" : $"\\k<{m.Value}>");
                last = m.Index + m.Length;
            }
            pattern.Append(System.Text.RegularExpressions.Regex.Escape(inner.Substring(last))).Append('$');
            var callTypes = string.Join(", ", c.Types.Select(t => t ?? "?"));
            return System.Text.RegularExpressions.Regex.IsMatch(callTypes, pattern.ToString());
        }

        /// <summary>A call the prelude answers: higher-order array helpers, and any array method no Plato function of that name shadows.</summary>
        private bool PreludeAnswers(CallSite c, ILookup<string, Emitted> byName)
        {
            // String.At: the host's own (ICountable), which the prelude defines on String.
            if (c.Name == "At" && c.Types.Count == 2 && c.Types[0] == "String")
                return true;
            var onArray2D = c.Types.Count > 0 && c.Types[0] != null && (c.Types[0].StartsWith("Array2D<") || c.Types[0].StartsWith("Array3D<"));
            if ((UntrackedHofNames.Contains(c.Name) && !onArray2D) || IsPreambleArrayMethod(c))
                return true;
            // Array operations the prelude defines as templates (Take, Skip, Slice, ...): the Provided entry
            // carries the template key, which a concrete call does not match by text.
            if (c.Types.Count > 0 && c.Types[0] != null && c.Types[0].StartsWith("Array<") && CpuPreludeArrayNames.Contains(c.Name))
                return true;
            // An argument whose type is an interface (written "?") resolves by C++ overload on the concrete
            // type at the instantiation, when the prelude or a generated member of that name takes the other arguments.
            if (c.Types.Any(t => t == null) && (PreludeNames.Contains(c.Name) || PreludeNames.Contains(FunctionName(c.Name)) || byName[c.Name].Any(e => MayTake(e, c))))
                return true;
            // The prelude's PlatoList / PlatoBuffer define Count, At, Add, AddRange, Set, Freeze, EmptyList.
            if (c.Types.Count > 0 && c.Types[0] != null && (c.Types[0].StartsWith("List<") || c.Types[0].StartsWith("Buffer<"))
                && (PreludeNames.Contains(c.Name) || PreludeNames.Contains("To" + c.Name)))
                return true;
            // Any other array-first call is answered only when the prelude really defines that name;
            // otherwise a library function (PlainLoop(Array<UvCoordinate>)) that was never emitted would pass.
            return c.Types.Count > 0 && c.Types[0] != null && c.Types[0].StartsWith("Array<")
                   && !byName[c.Name].Any() && PreludeNames.Contains(c.Name);
        }

        /// <summary>Whether C++ overload resolution may choose a function for a call some of whose argument types are unknown: it is
        /// written, and it takes each argument whose type is known, as it is or by an implicit conversion.</summary>
        private bool MayTake(Emitted e, CallSite c)
        {
            if (e.Pruned || !e.Key.EndsWith(")") || TakesAnotherKind(e, c))
                return false;
            var ps = KeyParameters(e.Key);
            return ps.Count == c.Types.Count && ps.Zip(c.Types, (p, t) => t == null || Takes(p, t)).All(b => b);

            bool Takes(string parameter, string type)
                => parameter == type
                   || type == "int32_t" && parameter == NumberCpp
                   || TrySingleFieldOfType(type, parameter)
                   || parameter == NumberCpp && TrySingleFieldOfType(type, "int32_t")
                   || type.StartsWith("Tuple") && StructNames.Contains(parameter)
                   || IsTemplateParamType(parameter)
                   || e.TemplateVars != null && System.Text.RegularExpressions.Regex.IsMatch(type, "^" + System.Text.RegularExpressions.Regex.Replace(
                       parameter, @"\w+|\W+", m => e.TemplateVars.Contains(m.Value) ? ".+" : System.Text.RegularExpressions.Regex.Escape(m.Value)) + "$");
        }

        /// <summary>Whether the call passes a function where <paramref name="e"/> takes a value of an interface, or the reverse. Both are
        /// template parameters, and neither has a type at the call, so only this tells Deform(self, mapping) from Deform(self, deformation).</summary>
        private static bool TakesAnotherKind(Emitted e, CallSite c)
        {
            if (c.Untyped == null || e.Provided || !e.IsTemplate || !e.Key.EndsWith(")"))
                return false;
            var ps = KeyParameters(e.Key);
            return ps.Count == c.Untyped.Count && ps.Zip(c.Untyped, (p, a) =>
                a == UntypedArgument.Function && e.InterfaceVars.Contains(p) || a == UntypedArgument.Interface && IsTemplateParamType(p)).Any(b => b);
        }

        private static HashSet<string> _preludeNames;

        private static HashSet<string> PreludeNames => _preludeNames ??= BuildPreludeNames();

        /// <summary>Every identifier the prelude text writes directly before a parenthesis.</summary>
        private static HashSet<string> BuildPreludeNames()
        {
            var text = CppCpuPrelude.Text;
            var names = new HashSet<string>();
            var i = 0;
            while (i < text.Length)
            {
                if (!(char.IsLetter(text[i]) || text[i] == '_'))
                {
                    i++;
                    continue;
                }
                var start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
                    i++;
                var end = i;
                while (i < text.Length && char.IsWhiteSpace(text[i]))
                    i++;
                if (i < text.Length && text[i] == '(')
                    names.Add(text.Substring(start, end - start));
            }
            return names;
        }

        /// <summary>
        /// Map(xs: Array2D&lt;$T1&gt;, f) and the IIndexable Map(xs, f) instantiated for Array2D have one shape: as C++ templates
        /// a call is ambiguous. Plato's dispatch picks the concrete type's own function, so the interface instance goes.
        /// </summary>
        private void DropShadowedInterfaceInstances()
        {
            var B = (char)92;
            foreach (var g in _emitted.Where(e => !e.Provided && e.IsTemplate && e.Key.EndsWith(")") && e.TemplateVars != null)
                .GroupBy(e => System.Text.RegularExpressions.Regex.Replace(e.Key, B + "b(?:F" + B + "d+|" + string.Join("|", e.TemplateVars.Select(System.Text.RegularExpressions.Regex.Escape)) + ")" + B + "b", "@")))
            {
                if (g.Count() < 2 || g.All(e => e.FromInterface) || g.All(e => !e.FromInterface))
                    continue;
                foreach (var e in g.Where(e => e.FromInterface).ToList())
                    _emitted.Remove(e);
            }
        }

        /// <summary>
        /// A field the type's interface declares as a member (IJagged: Offsets(self), Values(self)) is read as a
        /// function by the stdlib bodies that go through the interface; the C# field function is this accessor.
        /// </summary>
        private void EmitFieldAccessors()
        {
            foreach (var s in CpuStructs())
            {
                var n = s.Name;
                if (s.Type == null || s.Type.TypeDef.IsSum)
                    continue;
                foreach (var f in s.Fields)
                {
                    if (!s.Type.DeclaredFunctions.Any(d => d.Name == f.Name && d.ParameterNames.Count == 1) || (f.Name == "Value" && s.Fields.Count == 1))
                        continue;
                    string ftype;
                    using (ParamScope(s.Type))
                        ftype = CppTypeName(f);
                    var self = SelfTypeName(n, s.Type);
                    var fkey = SignatureKey(f.Name, new[] { self });
                    if (!_claimedSignatures.Add(fkey))
                        continue;
                    var fsig = $"{TemplatePrefix(s.Type)}PLATO_FN {ftype} {FunctionName(f.Name)}({self} self)";
                    Add($"generated.{f.Name}", fkey, fsig, $"{fsig} {{ return self.{EscapeName(f.Name)}; }}", null, GenericParamNames(s.Type).ToList());
                }
            }
        }

        /// <summary>
        /// A tuple converted to a record by a call, <c>JaggedArray((offsets, values))</c>, where the body writer could not write the
        /// record's braced initializer (the tuple is a local, not a literal). One conversion function per
        /// record such a call names, over the tuple type of its field types (a template when the record is).
        /// </summary>
        private void EmitTupleConversions()
        {
            var wanted = new HashSet<string>();
            foreach (var e in _emitted)
                foreach (var c in e.Callees)
                    if (c.Types.Count == 1 && c.Types[0] != null && c.Types[0].StartsWith("Tuple") && StructNames.Contains(c.Name))
                        wanted.Add(c.Name);
            foreach (var s in CpuStructs().Where(s => wanted.Contains(s.Name) && s.Fields.Count >= 2 && s.Fields.Count <= 10))
            {
                string tupleType;
                using (ParamScope(s.Type))
                    tupleType = $"Tuple{s.Fields.Count}<{s.Fields.Select(f => CppTypeName(f)).JoinStringsWithComma()}>";
                var tn = SelfTypeName(s.Name, s.Type);
                var vars = GenericParamNames(s.Type);
                var key = SignatureKey(s.Name, new[] { tupleType });
                if (!_claimedSignatures.Add(key))
                    continue;
                var inits = Enumerable.Range(0, s.Fields.Count).Select(i => $"t.X{i}").JoinStringsWithComma();
                var sig = $"{TemplatePrefix(s.Type)}PLATO_FN {tn} {FunctionName(s.Name)}({tupleType} t)";
                Add($"generated.{s.Name}", key, sig, $"{sig} {{ return {tn}{{ {inits} }}; }}", null, vars.ToList());
            }
        }

        /// <summary>
        /// Two overloads that differ only in a function-typed parameter (a template parameter F0) and an interface-typed
        /// one (TV0): Deform(self, mapping) and Deform(self, deformation). As templates they redeclare each other, so each
        /// gets an enable_if on its return type: F0 must be a function value, TV0 must not be one.
        /// </summary>
        private void ConstrainFunctionInterfaceOverloads()
        {
            var rx = new System.Text.RegularExpressions.Regex(@"\b(?:F|TV)\d+\b");
            var groups = _emitted.Where(e => !e.Provided && e.Label != "generated.template" && e.IsTemplate && e.Key.EndsWith(")"))
                .GroupBy(e => rx.Replace(e.Key, "@")).Where(g => g.Count() > 1);
            foreach (var g in groups)
            {
                var withF = g.Where(e => System.Text.RegularExpressions.Regex.IsMatch(e.Key, @"\bF\d+\b")).ToList();
                var withTv = g.Where(e => !System.Text.RegularExpressions.Regex.IsMatch(e.Key, @"\bF\d+\b") && System.Text.RegularExpressions.Regex.IsMatch(e.Key, @"\bTV\d+\b")).ToList();
                if (withF.Count == 0 || withTv.Count == 0)
                    continue;
                var fParams = KeyParameters(withF[0].Key);
                foreach (var e in withF)
                    ConstrainReturn(e, KeyParameters(e.Key).Where(p => IsTemplateParamType(p)).Select(p => $"is_function_value<{p}>::value"));
                foreach (var e in withTv)
                {
                    var ps = KeyParameters(e.Key);
                    var conds = new List<string>();
                    for (var i = 0; i < ps.Count && i < fParams.Count; i++)
                        if (IsTemplateParamType(fParams[i]) && System.Text.RegularExpressions.Regex.IsMatch(ps[i], @"^TV\d+$"))
                            conds.Add($"!is_function_value<{ps[i]}>::value");
                    ConstrainReturn(e, conds);
                }
            }
        }

        private static List<string> KeyParameters(string key)
        {
            var open = key.IndexOf('(');
            var inner = key.Substring(open + 1, key.Length - open - 2);
            var result = new List<string>();
            var depth = 0;
            var start = 0;
            for (var i = 0; i < inner.Length; i++)
            {
                if (inner[i] == '<') depth++;
                else if (inner[i] == '>') depth--;
                else if (inner[i] == ',' && depth == 0)
                {
                    result.Add(inner.Substring(start, i - start).Trim());
                    start = i + 1;
                }
            }
            if (inner.Length > 0)
                result.Add(inner.Substring(start).Trim());
            return result;
        }

        /// <summary>template&lt;..&gt; R Name(..) becomes template&lt;..&gt; std::enable_if_t&lt;cond, R&gt; Name(..) in the prototype and the definition.</summary>
        private void ConstrainReturn(Emitted e, IEnumerable<string> conditions)
        {
            var cond = string.Join(" && ", conditions);
            if (cond.Length == 0)
                return;
            var cppName = FunctionName(e.Name);
            var rx = new System.Text.RegularExpressions.Regex(@"^(.*?) " + System.Text.RegularExpressions.Regex.Escape(cppName) + @"\(");
            string Rewrite(string text)
            {
                // The template header ends at the '>' that closes its '<'; defaulted parameters contain '>' too.
                var depth = 0;
                var end = -1;
                for (var k = text.IndexOf('<'); k >= 0 && k < text.Length; k++)
                {
                    if (text[k] == '<') depth++;
                    else if (text[k] == '>' && --depth == 0) { end = k + 1; break; }
                }
                if (end < 0 || !text.StartsWith("template"))
                    return text;
                var header = text.Substring(0, end) + " ";
                var rest = text.Substring(end).TrimStart();
                return header + rx.Replace(rest, m => $"std::enable_if_t<{cond}, {m.Groups[1].Value}> {cppName}(", 1);
            }
            e.Prototype = Rewrite(e.Prototype);
            e.Definition = Rewrite(e.Definition);
        }

        /// <summary>The emitted functions by key (the first of each) and by name: what <see cref="FindCpu"/> looks calls up in.</summary>
        private (Dictionary<string, Emitted> ByKey, ILookup<string, Emitted> ByName) CalleeIndex()
        {
            var byKey = new Dictionary<string, Emitted>();
            foreach (var e in _emitted)
                byKey.TryAdd(e.Key, e);
            return (byKey, _emitted.Where(e => e.Label != "generated.template").ToLookup(e => e.Name));
        }

        /// <summary>The first call that neither the prelude nor a written function answers, or null.</summary>
        private CallSite MissingCallee(Emitted e, Dictionary<string, Emitted> byKey, ILookup<string, Emitted> byName)
            => e.Callees.FirstOrDefault(c => !PreludeAnswers(c, byName) && FindCpu(c, byKey, byName, true) == null);

        private void PruneCpu()
        {
            EmitFieldAccessors();
            DropShadowedInterfaceInstances();
            EmitTupleConversions();
            ConstrainFunctionInterfaceOverloads();
            var (byKey, byName) = CalleeIndex();
            bool changed;
            do
            {
                changed = false;
                foreach (var e in _emitted)
                {
                    if (e.Pruned)
                        continue;
                    var missing = MissingCallee(e, byKey, byName);
                    if (missing == null)
                        continue;
                    e.Pruned = true;
                    e.PruneReason = $"calls '{missing}', which is not emitted";
                    Skipped.Add($"{e.Label}: {e.PruneReason}");
                    changed = true;
                }
            } while (changed);
        }

        /// <summary>
        /// Functions reachable from <see cref="CppCpuOptions.Roots"/> through the recorded call sites that
        /// were skipped or pruned, as "Label: reason" lines. Empty when there are no roots or all are emitted.
        /// </summary>
        public List<string> UnemittedReachableFromRoots()
        {
            var report = _unknownPruneRoots.SelectMany(r => WhyNotWritten(r).DefaultIfEmpty("there is no such function or struct").Select(why => $"root '{r}': {why}")).ToList();
            var roots = CpuOptions.Roots;
            if (roots == null || roots.Count == 0)
                return report;

            var (byKey, byName) = CalleeIndex();

            var skippedByName = Skipped
                .Where(s => s.IndexOf(':') > 0)
                .ToLookup(s => { var label = s.Substring(0, s.IndexOf(':')); return label.Substring(label.LastIndexOf('.') + 1); });

            var seen = new HashSet<Emitted>();
            var reported = new HashSet<string>();
            var queue = new Queue<Emitted>();

            void Report(string line)
            {
                if (reported.Add(line))
                    report.Add(line);
            }

            void Visit(Emitted e)
            {
                if (e != null && seen.Add(e))
                    queue.Enqueue(e);
            }

            foreach (var root in roots)
            {
                var entries = byName[root].ToList();
                foreach (var e in entries)
                    Visit(e);
                if (entries.Count == 0)
                {
                    var skipped = skippedByName[root].ToList();
                    if (skipped.Count == 0)
                        Report($"root '{root}': no such function was emitted or skipped");
                    foreach (var s in skipped)
                        Report(s);
                }
            }

            while (queue.Count > 0)
            {
                var e = queue.Dequeue();
                if (e.Pruned)
                    Report($"{e.Label}: {e.PruneReason}");
                foreach (var c in e.Callees)
                {
                    var target = FindCpu(c, byKey, byName, false);
                    if (target != null)
                    {
                        Visit(target);
                        continue;
                    }
                    if (PreludeAnswers(c, byName))
                        continue;
                    foreach (var s in skippedByName[c.Name])
                        Report(s);
                }
            }
            return report;
        }
    }
}
