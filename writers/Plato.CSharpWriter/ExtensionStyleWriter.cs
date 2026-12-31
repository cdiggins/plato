// Plans and emits classic C# extension methods while retaining required struct members.
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Analysis;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Types;
using Ara3D.Utils;

namespace Ara3D.Geometry.CSharpWriter;

// ============================================================================================
// "Extension style" C# emitter mode (docs/plato-roadmap.md Phase 2 + Phase 2 revision,
// --csharp-style=extensions).
//
// In the default mode every library function applicable to a concrete type is emitted as an
// instance member of the generated partial struct (~hundreds of members per type). In extension
// style, the library-function fanout is moved OUT of the partial struct into CLASSIC extension
// methods (`public static R Name(this T recv, ...)`), organized as one plain static class per
// Plato `library` (one file per library, e.g. Vectors.g.cs), so the generated C# mirrors
// stdlib-legacy 1:1. Per the Phase 2 revision, C# 14 `extension` blocks / extension properties are
// NOT used: the output compiles with the default LangVersion on net8.0, and no-arg moved
// functions become extension METHODS (`v.Length()`). Consequently the emitter's own expression
// writer must add `()` at every call site of a moved no-arg member; the global name partition
// that drives this lives in CSharpWriter.BuildExtensionPlans (a no-arg name is only moved if it
// is not a property anywhere - conflicted names are demoted back into their structs, so a name
// is uniformly a method or uniformly a property across the whole generated output).
//
// What MUST stay in the partial struct (extension methods cannot satisfy C# interfaces, and
// operators/conversions/statics are simpler in place):
//   - fields, constructors, With*, Create, Default, tuple conversions, Equals/GetHashCode/etc.
//     (all of the fixed scaffolding written by CSharpConcreteTypeWriter: unchanged);
//   - every member whose signature matches a function *declared* by any implemented interface
//     (the C# interface obligation);
//   - all unimplemented (declared-only) functions - they are obligations by definition;
//   - operators, implicit conversions, indexers (At), static functions (so no static member
//     ever moves: "constructor-like" statics remain callable as Type.Name(...));
//   - intrinsic functions (Body == null): for primitive types these are handwritten in
//     Plato.Intrinsics; for other types they are NotImplementedException stubs;
//   - all members of generic concrete types (kept whole for simplicity/safety);
//   - Law_* functions: the Phase-1 conformance harness (conformance\Ara3D.SDK.ConformanceTests\
//     LawTests.cs) discovers laws by reflection over *instance* members of the generated
//     structs. Moving them would silently remove test cases, breaking the differential gate;
//   - any function sharing a NAME with a kept member or field of the same type: C# instance
//     members hide same-name extension methods (no warning), so a name is moved either
//     completely or not at all ("when in doubt, keep it in the struct");
//   - any no-arg function whose name is a kept no-arg PROPERTY on any other generated type or
//     is declared no-arg by any interface (global demotion, see CSharpWriter.BuildExtensionPlans):
//     the writer decides call-site syntax (`x.N` vs `x.N()`) purely by name, so a name may not
//     be a property on one receiver type and a method on another.
// ============================================================================================

/// <summary>A library function that extension style moves out of a concrete type's partial struct.</summary>
public class MovedExtensionMember
{
    public MovedExtensionMember(FunctionInstance function, ConcreteType concreteType, string libraryName, ExtensionStylePlan plan)
    {
        Function = function;
        ConcreteType = concreteType;
        LibraryName = libraryName;
        Plan = plan;
    }

    public FunctionInstance Function { get; }
    public ConcreteType ConcreteType { get; }
    public string LibraryName { get; }
    public ExtensionStylePlan Plan { get; }
    public string ReceiverName => Function.ParameterNames[0];
}

/// <summary>
/// Per-concrete-type partition of member functions into "stays in the struct" vs
/// "moves to a library extension class". Computed for ALL types before any member is
/// written (CSharpWriter.BuildExtensionPlans), because call-site syntax for no-arg
/// members is decided globally by name.
/// </summary>
public class ExtensionStylePlan
{
    private readonly HashSet<FunctionInstance> _moved = new HashSet<FunctionInstance>();

    // All member names of the type as they exist in the default (V1) output, split by kind.
    // Used when writing moved bodies: a bare name that bound implicitly inside the partial
    // struct must be re-qualified (receiver parameter for instance members, type name for
    // static members) because a static library class does not import the receiver type's scope.
    public HashSet<string> InstanceNames { get; } = new HashSet<string>();
    public HashSet<string> StaticNames { get; } = new HashSet<string>();

    // Names of instance members that remain in the struct as no-arg PROPERTIES (fields,
    // primitive pseudo-fields, kept no-arg functions, no-arg stubs). Feeds the global
    // moved/kept partition: a name emitted with `()` at call sites must not be a property
    // on any generated type.
    public HashSet<string> KeptNoArgPropertyNames { get; } = new HashSet<string>();

    // Every NO-ARG member-function name of this type.
    public HashSet<string> NoArgMemberFunctionNames { get; } = new HashSet<string>();

    // Scalar erasure only: declared Plato signatures (parameter type names incl. receiver,
    // return type name) per member-function name of this (scalar) type. Feeds
    // CSharpWriter.ScalarOverloads, which drives the body writer's receiver/argument analysis
    // (a member call on a scalar receiver with scalar args binds an all-scalar overload).
    public Dictionary<string, List<(IReadOnlyList<string> Params, string Return)>> MemberFunctionSignatures { get; }
        = new Dictionary<string, List<(IReadOnlyList<string>, string)>>();

    private void RecordSignature(FunctionInstance f)
    {
        var rt = f.ReturnType?.Name ?? "?";
        var ps = System.Linq.Enumerable.ToList(
            System.Linq.Enumerable.Select(f.ParameterTypes, p => p?.Name ?? "?"));
        if (!MemberFunctionSignatures.TryGetValue(f.Name, out var list))
            MemberFunctionSignatures[f.Name] = list = new List<(IReadOnlyList<string>, string)>();
        list.Add((ps, rt));
    }

    // No-arg STATIC members of this type with generated bodies — emitted as static METHODS, so
    // bare-name call sites need "()". Consulted per-receiver-type by the body writer
    // (TirCSharpBodyWriter.IsGeneratedStaticMethodName / WriteCallCore).
    public HashSet<string> GeneratedNoArgStaticNames { get; } = new HashSet<string>();

    public IEnumerable<FunctionInstance> MovedFunctions => _moved;

    private readonly List<MovedExtensionMember> _fieldCollisionMembers = new();
    public IReadOnlyList<MovedExtensionMember> FieldCollisionMembers => _fieldCollisionMembers;
    public string FieldCollisionClassName { get; internal set; }
    public ConcreteType ConcreteType { get; }

    public bool HasFieldCollision(Ara3D.Geometry.Compiler.Symbols.FunctionDef callee)
        => callee != null && _fieldCollisionMembers.Any(m => ReferenceEquals(m.Function.Implementation, callee));


    public ExtensionStylePlan(CSharpWriter writer, ConcreteType ct)
    {
        ConcreteType = ct;
        var typeDef = ct.TypeDef;
        var typeWriter = new CSharpTypeWriter(writer, typeDef);
        var fieldNames = typeDef.Fields.Select(f => f.Name).ToList();
        var typeParamsStr = typeDef.TypeParameters.Count > 0
            ? "<" + typeDef.TypeParameters.Select(tp => tp.Name).JoinStringsWithComma() + ">"
            : "";
        var name = ct.Name + typeParamsStr;
        var isPrimitive = CSharpWriter.PrimitiveTypes.ContainsKey(name);

        // Generic concrete types keep all their members (mirrors the V1 decision to not
        // generate per-type extension classes for generic types).
        var isGeneric = typeDef.TypeParameters.Count > 0;

        var declaredSigs = new HashSet<string>(ct.DeclaredFunctions.Select(f => f.SignatureId));

        // The same candidate set (and choice) as CSharpConcreteTypeWriter.WriteImplementedInterfaceFunctions.
        var candidates = new List<(FunctionInstance F, CSharpFunctionInfo Fi)>();
        foreach (var g in ct.InterfaceFunctionGroups)
        {
            var f = writer.Analyzer.ChooseBestFunction(g, out _);
            // A field and method cannot share a C# member name. Resolved calls use
            // a qualified static method; projection and delegate invocation stay fields.
            if (!isGeneric && fieldNames.Contains(f.Name) && f.ParameterNames.Count > 1
                && f.ParameterNames[0] != "_" && f.Implementation.Body != null
                && f.Implementation.OwnerType?.IsLibrary() == true
                && !CSharpConcreteTypeWriter.SkipFunction(f, fieldNames, ct.Name, skipFields: false))
                _fieldCollisionMembers.Add(new MovedExtensionMember(f, ct, f.Implementation.OwnerType.Name, this));
            if (CSharpConcreteTypeWriter.SkipFunction(f, fieldNames, ct.Name))
                continue;
            candidates.Add((f, typeWriter.ToFunctionInfo(f, typeDef)));
        }

        // Primitive pseudo-fields (Vector3.X, Matrix4x4.M11, ...): the struct's own IArrayLike
        // scaffolding (the Components getter) references these names unqualified, so members
        // named after them must remain instance members.
        string[] pseudoFields = null;
        if (isPrimitive)
            CSharpConcreteTypeWriter.PrimitiveFieldNames.TryGetValue(name, out pseudoFields);

        // Names that force same-name functions to stay (shadowing safety, see header comment).
        var keepNames = new HashSet<string>(fieldNames);
        if (pseudoFields != null)
            keepNames.UnionWith(pseudoFields);
        foreach (var f in ct.UnimplementedFunctions)
            keepNames.Add(f.Name);

        // No-arg property/field names that remain member-syntax in the struct. Only the genuine
        // struct-surface names (fields + pseudo-fields) qualify — every generated no-arg member,
        // stubs included, becomes a method.
        //
        // A PRIMITIVE type's struct is HANDWRITTEN — the writer emits no fields for it at all
        // (CSharpConcreteTypeWriter's "// Fields" block is `!IsPrimitive`) — so a Plato-declared
        // field of such a type is on the C# struct surface only if the runtime actually spells it
        // that way. It almost always does; CSharpWriter.PrimitiveSurfaceOverrides records where
        // the handwritten runtime does not.
        foreach (var fn in fieldNames)
            if (!(isPrimitive && CSharpWriter.PrimitiveSurfaceOverride(ct.Name, fn) == false))
                KeptNoArgPropertyNames.Add(fn);
        if (pseudoFields != null)
            KeptNoArgPropertyNames.UnionWith(pseudoFields);

        // Record the V1 member-name universe for bare-name re-qualification in moved bodies.
        InstanceNames.UnionWith(keepNames);
        foreach (var (f, fi) in candidates)
            (fi.IsStatic ? StaticNames : InstanceNames).Add(f.Name);

        var closedInstance = new HashSet<FunctionInstance>(ct.ClosedInstanceFunctions);
        var movable = new List<FunctionInstance>();
        foreach (var (f, fi) in candidates)
        {
            // A function over a closed instance (`F(m: Maybe<Number>)`) cannot be a member of the
            // generic struct `Maybe<T>`, so it always moves when it has a body (TKT-443).
            if (closedInstance.Contains(f) && f.Implementation.Body != null)
            {
                _closedInstanceMoved.Add(f);
                _moved.Add(f);
                continue;
            }
            var keep =
                isGeneric                                           // generic types keep everything
                || declaredSigs.Contains(f.SignatureId)             // C# interface obligation
                || fi.IsOperator                                    // emits operator overloads
                || fi.IsImplicit                                    // emits implicit conversions
                || fi.IsIndexer                                     // emits this[] indexer
                || fi.IsStatic                                      // static members stay in place
                || f.Implementation.Body == null                    // intrinsic (handwritten or stub)
                || f.Implementation.OwnerType == null               // unknown provenance: play safe
                || !f.Implementation.OwnerType.IsLibrary()          // not a library function
                || f.Name.StartsWith("Law_");                       // conformance-harness reflection contract

            if (keep)
            {
                keepNames.Add(f.Name);
                // A kept GENERATED member emits as a method, so it adds no property name here.
                if (fi.IsStatic && f.Implementation.Body != null
                    && f.ParameterNames.Count <= 1)
                    GeneratedNoArgStaticNames.Add(f.Name);
            }
            else
                movable.Add(f);
        }

        foreach (var f in movable)
        {
            if (!keepNames.Contains(f.Name))
                _moved.Add(f);
            else if (f.ParameterNames.Count == 1
                && (KeptNoArgPropertyNames.Contains(f.Name)
                    || fieldNames.Contains(f.Name)
                    || (pseudoFields != null && System.Linq.Enumerable.Contains(pseudoFields, f.Name))))
                KeptNoArgPropertyNames.Add(f.Name); // stays in the struct as a property (name-shadow keep)
        }
    }

    private readonly HashSet<FunctionInstance> _closedInstanceMoved = new HashSet<FunctionInstance>();

    /// <summary>Whether a moved function is over a closed instance of this generic type, so its
    /// extension method declares none of the type's parameters (`this Maybe<Number> m`).</summary>
    public bool IsClosedInstanceMove(FunctionInstance f)
        => _closedInstanceMoved.Contains(f);

    public bool ShouldMove(FunctionInstance f)
        => _moved.Contains(f);

    /// <summary>
    /// Global conflict resolution (CSharpWriter.BuildExtensionPlans): a name that is a no-arg
    /// property anywhere may not be a moved method anywhere, so ALL functions with a conflicted
    /// name return to the struct (all arities: a kept property would hide same-name extension
    /// methods of any arity). This is a MOVE/KEEP decision only — where the member is emitted —
    /// and stays global, because C# member hiding is a fact about the struct's surface.
    /// </summary>
    public void DemoteMovedNames(ICollection<string> names)
    {
        var demoted = _moved.Where(f => names.Contains(f.Name) && !_closedInstanceMoved.Contains(f)).ToList();
        foreach (var f in demoted)
        {
            _moved.Remove(f);
            // Coming back into the struct does not make the member a PROPERTY: a kept generated
            // member emits as a METHOD (CSharpFunctionInfo.EmitAsMethod), exactly like every other
            // non-field member of this type. Recording it here was what re-injected the global name
            // collision into every plan and defeated the receiver-aware rendering rule (plato-323
            // item 2): a field named `Amount` on an image filter demoted `Amount(x: Angle)` on 60
            // unrelated quantity types and then pinned property syntax onto all of them.
        }
    }
}

/// <summary>Writes the per-library extension-method files ({Library}.g.cs) from the moved members.</summary>
public static class ExtensionStyleWriter
{
    public static string AllocateClassName(string name, ISet<string> takenNames)
    {
        while (!takenNames.Add(name))
            name += "Library";
        return name;
    }

    public static void WriteLibraryFiles(CSharpWriter writer)
    {
        // Names already claimed in the generated namespace: a static library class may not
        // collide with a generated type. (Generic types/interfaces differ by arity and would
        // not collide, but renaming on any name match is harmless and simpler.)
        var takenNames = new HashSet<string> { "Constants", "Extensions", "Intrinsics" };
        foreach (var t in writer.Compilation.AllTypeAndLibraryDefinitions)
            if (t != null && (t.IsConcrete() || t.IsInterface()))
                takenNames.Add(t.Name);

        foreach (var plan in writer.ExtensionPlans.Values)
            if (plan.FieldCollisionMembers.Count > 0)
            {
                var className = plan.FieldCollisionClassName;
                takenNames.Add(className);
                WriteClassFile(className, plan.FieldCollisionMembers.ToList());
            }

        foreach (var libGroup in writer.MovedMembers.GroupBy(m => m.LibraryName))
        {
            WriteClassFile(AllocateClassName(libGroup.Key, takenNames), libGroup.ToList());
        }

        void WriteClassFile(string className, List<MovedExtensionMember> members)
        {
            writer.ExtensionClasses.Add((className, members));
            writer.WriteFile($"{className}.g.cs", () => WriteLibraryClass(writer, className, members));
        }
    }

    /// <summary>The name of the class that <see cref="WriteStructMembers"/> gives the members of a type.</summary>
    public static string StructMemberClass(string type)
        => type + "__Members";

    /// <summary>
    /// The bodies the structs hold, once more as static methods that take the receiver first, in one class per type
    /// (<see cref="StructMemberClass"/>), by class name. A program whose struct members call these can have them replaced
    /// as <see cref="WriteReplacements"/> describes. Requires a writer that has written the program in extension style with
    /// no optimization on.
    /// </summary>
    public static IReadOnlyDictionary<string, string> WriteStructMembers(CSharpWriter writer)
    {
        RequireNoOptimization(writer);
        return writer.StructMemberClasses.ToDictionary(c => c.Name, c => ClassText(writer, c.Name, c.Members));
    }

    private static void RequireNoOptimization(CSharpWriter writer)
    {
        if (writer.InlineCalls || writer.InlineStatements || writer.Switches.Names.Count > 0)
            throw new System.InvalidOperationException("Replacements need a writer with no optimization on.");
    }

    private static string ClassText(CSharpWriter writer, string className, IReadOnlyList<MovedExtensionMember> members)
    {
        var file = $"{className}.replacement.g.cs";
        writer.WriteFile(file, () => WriteLibraryClass(writer, className, members.ToList()));
        writer.Files.Remove(file, out var text);
        return text.ToString();
    }

    /// <summary>
    /// The classes of extension methods and of struct members (<see cref="WriteStructMembers"/>) reduced to these functions,
    /// by class name, after <c>Compilation.ReplaceBodies</c> gave the functions new bodies: what a small assembly needs to
    /// stand in for them in a running program. <paramref name="obstacle"/> says why there are none: a type error, a body
    /// that cannot be written, or a function whose body, on any of its types, is in neither kind of class: a constant, a
    /// property, a generic method, a member of a generic type, or a function on an array or another runtime type.
    /// Requires a writer that has written the program with no optimization on: several copy a body into its callers, and a
    /// copy would go on running.
    /// </summary>
    public static IReadOnlyDictionary<string, string> WriteReplacements(CSharpWriter writer, IReadOnlyCollection<FunctionDef> replaced, out string obstacle)
    {
        RequireNoOptimization(writer);
        var files = new Dictionary<string, string>();
        var errors = writer.RefreshBodies(replaced, out var affected);
        var classes = writer.ExtensionClasses.Concat(writer.StructMemberClasses)
            .Select(c => (c.Name, Members: c.Members.Where(m => affected.Contains(m.Function.Implementation)).ToList()))
            .Where(c => c.Members.Count > 0).ToList();
        var written = classes.SelectMany(c => c.Members).Select(m => m.Function.Implementation).ToHashSet();
        var isFixed = affected.FirstOrDefault(writer.FixedBodies.Contains);
        var missing = replaced.FirstOrDefault(f => !written.Contains(f));
        obstacle = errors.Count > 0 ? $"type error: {errors[0].Message}"
            : isFixed != null ? $"the generated C# has a body of {isFixed.Name} that cannot be replaced: a constant, a property, a generic method, a member of a generic type, or a function on an array or another runtime type"
            : missing != null ? $"the generated C# has no body of {missing.Name}" : null;
        if (obstacle != null)
            return files;
        var degraded = writer.DegradedBodies.Count;
        foreach (var (name, members) in classes)
            files.Add(name, ClassText(writer, name, members));
        if (writer.DegradedBodies.Count > degraded)
            obstacle = writer.DegradedBodies[^1];
        return files;
    }

    private static CSharpWriter WriteLibraryClass(CSharpWriter writer, string className, List<MovedExtensionMember> members)
    {
        writer.WriteLine($"public static class {className}");
        writer.WriteStartBlock();

        // Classic extension methods: `public static R Name(this T recv, ...)`. Function bodies
        // are written in "static" mode and refer to the first Plato parameter by name, which is
        // exactly the `this` parameter's name, so no rewriting of the body's receiver is needed.
        var emittedSignatures = new HashSet<string>();
        foreach (var m in members)
        {
            var tw = NewMemberWriter(writer, m);
            var fi = tw.ToFunctionInfo(m.Function, m.Plan.IsClosedInstanceMove(m.Function) ? null : m.ConcreteType.TypeDef);

            // Defensive: never emit two extension methods with the same C# signature.
            var sigKey = $"{fi.Name}{fi.GenericsString}({fi.ParameterTypes.JoinStringsWithComma()})";
            if (!emittedSignatures.Add(sigKey))
            {
                writer.FixedBodies.Add(m.Function.Implementation);
                continue;
            }

            // Moved bodies emit from the fully-ground monomorphized TIR, rendered in static mode
            // (receiver by parameter name) with the extension re-qualification context set on tw
            // above — the sole body writer since C4. Moved members are always bodied (the plan
            // keeps body-less functions in the struct).
            var tir = writer.OptimizedTirForEmission(m.Function.Implementation, m.ConcreteType.TypeDef, fi);
            if (tir != null)
            {
                writer.TirBodiesEmitted++;
                // --in-params: the signature depends on the body (captures, assignments, shape).
                if (writer.LargeStructs is { } passing)
                {
                    fi.ParameterModifiers = passing.ParameterModifiers(fi, tir);
                    fi.ReturnsRef = passing.IsRefAccessor(m.Function.Implementation, m.ConcreteType.TypeDef);
                    if (fi.ReturnsRef && !passing.HasRefAccessorShape(tir, fi))
                        throw new System.InvalidOperationException(
                            $"--in-params: {fi.Name} was planned as a ref readonly accessor but its optimized body is not an element read.");
                }
            }

            // ExtensionSignature: [MethodImpl(AggressiveInlining)] public static R Name<..>(this T recv, ...) where ...
            // No-arg moved functions are deliberately METHODS (v.Length()), never properties;
            // the body writer is told so via propOverride: false.
            tw.Write(fi.ExtensionSignature);
            if (tir == null)
            {
                // Degrade gracefully (see CSharpTypeWriter.WriteBody): a moved extension body
                // with no ground TIR emits a throwing stub + burn-down count rather than
                // aborting all output. Empty under the shipping stdlib-legacy recipes.
                var member = $"{m.LibraryName}.{fi.Name} [recv {m.ConcreteType.TypeDef.Name}]";
                writer.DegradedBodies.Add($"{member}: {writer.ExplainMissingTir(m.Function.Implementation, m.ConcreteType.TypeDef)}");
                tw.Write(
                    $" => throw new System.NotImplementedException(" +
                    $"\"plato: no ground TIR for moved member {member} (not monomorphized)\");" +
                    System.Environment.NewLine);
                writer.WriteWithLineStateSync(tw.ToString());
                continue;
            }
            tw.Write(new TirCSharpBodyWriter(tw, tir, isStatic: true, fi).ToString());
            writer.WriteWithLineStateSync(tw.ToString());
            if (writer.SpanParams)
                writer.TwinSites.Add(new TwinSite(className, m.Function.Implementation, m.ConcreteType.TypeDef, fi, () => NewMemberWriter(writer, m)));
        }

        return writer.WriteEndBlock();
    }

    private static CSharpTypeWriter NewMemberWriter(CSharpWriter writer, MovedExtensionMember m)
        => new CSharpTypeWriter(writer, m.ConcreteType.TypeDef)
        {
            // Inside the static library class the receiver type's member scope is not implicit:
            // bare member references must be re-qualified (see CSharpTypeWriter fields).
            ExtensionReceiverName = m.ReceiverName,
            ExtensionStaticQualifier = $"{writer.Namespace}.{m.ConcreteType.TypeDef.Name}",
            ExtensionInstanceNames = m.Plan.InstanceNames,
            ExtensionStaticNames = m.Plan.StaticNames,
        };
}
