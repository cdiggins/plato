// Maps Plato types to WGSL types, names, and storage-buffer layouts.
using System;
using System.Collections.Generic;
using System.Linq;
using Ara3D.Geometry.Compiler.Symbols;
using Ara3D.Geometry.Compiler.Analysis;

namespace Ara3D.Geometry.WgslWriter;

/// <summary>A Plato construct that WGSL cannot express. The function that contains it is reported, not emitted.</summary>
public sealed class WgslUnsupportedException(string message) : Exception(message);

/// <summary>Size and alignment in bytes under WGSL's storage address space rules.</summary>
public readonly record struct WgslLayout(int Size, int Align);

/// <summary>One field of a struct, at its byte offset in a storage buffer.</summary>
public readonly record struct WgslField(string Name, string Type, int Offset);

/// <summary>
/// The WGSL representation of every type in one compilation. Primitives and vectors are native,
/// a sum type whose cases carry no data is an <c>i32</c> holding the case's number, other concrete
/// types whose fields are all representable are structs, and an <c>Array</c> is a pointer to a
/// read-only storage buffer, so it can only be a parameter.
/// </summary>
public sealed class WgslTypes
{
    private static readonly Dictionary<string, (string Name, WgslLayout Layout)> Native = new()
    {
        ["Number"] = ("f32", new(4, 4)),
        ["Angle"] = ("f32", new(4, 4)),
        ["Integer"] = ("i32", new(4, 4)),
        ["Boolean"] = ("bool", default),
        ["Vector2"] = ("vec2f", new(8, 8)),
        ["Vector3"] = ("vec3f", new(12, 16)),
        ["Vector4"] = ("vec4f", new(16, 16)),
        ["Vector2D"] = ("vec2f", new(8, 8)),
        ["Vector3D"] = ("vec3f", new(12, 16)),
        ["Vector4D"] = ("vec4f", new(16, 16)),
    };

    private const string EnumType = "i32";

    private readonly Dictionary<string, TypeDef> _structs = new();
    private readonly Dictionary<string, TypeDef> _enums = new();

    /// <summary>The sum types whose cases carry no data. Each case is a named constant.</summary>
    public IEnumerable<TypeDef> Enums => _enums.Values;

    /// <summary>The names of the constants of every case.</summary>
    public IReadOnlySet<string> CaseNames { get; }

    /// <summary>The struct types, each after the structs its fields use, as WGSL's readers expect.</summary>
    public IReadOnlyList<TypeDef> Structs { get; }

    /// <summary>The types left out, with the first field that has no WGSL form.</summary>
    public IReadOnlyList<string> Skipped { get; }

    public WgslTypes(IEnumerable<ConcreteType> types)
    {
        var defs = types.Select(t => t.TypeDef).ToList();
        var skippedSums = defs.Where(t => t.IsSum && !t.IsEnum)
            .Select(t => $"type {t.Name}: " + (t.Cases.FirstOrDefault(c => c.Fields.Count > 0) is { } c ? $"case {c.Name} carries data" : "it is generic"))
            .ToList();
        var taken = new Dictionary<string, string>();
        foreach (var t in defs)
            taken.TryAdd(WgslNames.Escape(t.Name), t.Name);
        foreach (var t in defs.Where(t => t.IsEnum && !Native.ContainsKey(t.Name)))
            if (t.Cases.FirstOrDefault(c => taken.ContainsKey(CaseName(t, c))) is { } clash)
                skippedSums.Add($"type {t.Name}: case {clash.Name} needs the name {CaseName(t, clash)}, which {taken[CaseName(t, clash)]} has");
            else
            {
                _enums.Add(t.Name, t);
                foreach (var c in t.Cases)
                    taken.Add(CaseName(t, c), t.Name);
            }

        CaseNames = Enums.SelectMany(t => t.Cases.Select(c => CaseName(t, c))).ToHashSet();

        var pending = defs
            .Where(t => !Native.ContainsKey(t.Name) && t.TypeParameters.Count == 0 && t.Fields.Count > 0)
            .ToList();
        var ordered = new List<TypeDef>();
        for (var ready = pending.Where(IsReady).ToList(); ready.Count > 0; ready = pending.Where(IsReady).ToList())
        {
            foreach (var t in ready)
                _structs.Add(t.Name, t);
            ordered.AddRange(ready);
            pending.RemoveAll(ready.Contains);
        }
        Structs = ordered;
        Skipped = skippedSums
            .Concat(pending.Select(t => $"type {t.Name}: field {t.Fields.First(f => NameOrNull(f.Type) == null).Name} has no WGSL form"))
            .ToList();
    }

    private bool IsReady(TypeDef t) => t.Fields.All(f => NameOrNull(f.Type) != null);

    public static bool IsArray(TypeExpression? t) => t?.Name is "Array" or "IArray" && t.TypeArgs.Count == 1;
    public static bool IsScalar(string? wgsl) => wgsl is "f32" or "i32" or "bool";
    public static bool IsVector(string? wgsl) => wgsl is "vec2f" or "vec3f" or "vec4f";
    public static bool IsNativeVector(string? plato) => plato != null && Native.TryGetValue(plato, out var n) && IsVector(n.Name);
    public static bool IsNative(string plato) => Native.ContainsKey(plato);

    public bool IsEnum(TypeExpression? t) => t != null && _enums.ContainsKey(t.Name);

    /// <summary>The constant that holds the number of a case, for example <c>Look_Gold</c>.</summary>
    public static string CaseName(TypeDef type, SumCaseDef c) => $"{WgslNames.Escape(type.Name)}_{c.Name}";

    /// <summary>The WGSL type of a value, or null when it has none. An array is not a value.</summary>
    public string? NameOrNull(TypeExpression? t)
        => t == null ? null
            : Native.TryGetValue(t.Name, out var native) ? native.Name
            : IsEnum(t) ? EnumType
            : _structs.ContainsKey(t.Name) ? WgslNames.Escape(t.Name)
            : null;

    public string Name(TypeExpression? t)
        => NameOrNull(t) ?? throw new WgslUnsupportedException($"type {t} has no WGSL form");

    /// <summary>The WGSL type of a parameter: a value, or a pointer to the buffer that holds an array.</summary>
    public string ParameterName(TypeExpression t)
    {
        if (!IsArray(t))
            return Name(t);
        LayoutOf(t.TypeArgs[0]);
        return $"ptr<storage, array<{Name(t.TypeArgs[0])}>, read>";
    }

    /// <summary>The bytes one value takes in a storage buffer. Fails for Boolean, which WGSL cannot store there.</summary>
    public WgslLayout LayoutOf(TypeExpression t)
    {
        if (Native.TryGetValue(t.Name, out var native) && native.Layout.Size > 0)
            return native.Layout;
        if (IsEnum(t))
            return Native["Integer"].Layout;
        return _structs.TryGetValue(t.Name, out var def)
            ? LayoutOf(def).Layout
            : throw new WgslUnsupportedException($"type {t} cannot be stored in a buffer");
    }

    public (WgslLayout Layout, IReadOnlyList<WgslField> Fields) LayoutOf(TypeDef t)
    {
        var (offset, align) = (0, 1);
        var fields = new List<WgslField>();
        foreach (var f in t.Fields)
        {
            var field = LayoutOf(f.Type);
            offset = RoundUp(offset, field.Align);
            fields.Add(new(f.Name, Name(f.Type), offset));
            offset += field.Size;
            align = Math.Max(align, field.Align);
        }
        return (new(RoundUp(offset, align), align), fields);
    }

    private static int RoundUp(int n, int multiple) => (n + multiple - 1) / multiple * multiple;
}

/// <summary>Identifiers: WGSL has no overloads, so a function's name carries its parameter types.</summary>
public static class WgslNames
{
    // Keywords, reserved words and predeclared names that a Plato identifier could collide with.
    private static readonly HashSet<string> Reserved = new((
        "alias break case const const_assert continue continuing default diagnostic discard else enable false fn for if let loop "
        + "override requires return struct switch true var while "
        + "abstract active alignas alignof as asm async attribute auto await become cast catch class common compile compute "
        + "concept constexpr crate debugger decltype delete demote do dynamic enum explicit export extends extern external "
        + "filter final finally friend from fxgroup get goto groupshared highp impl implements import inline instanceof "
        + "interface layout lowp macro match mediump meta mod module move mut mutable namespace new nil noexcept noinline "
        + "nointerpolation noperspective null nullptr of operator package packoffset partition pass patch pixelfragment "
        + "precise precision premerge priv protected pub public readonly ref regardless register require resource restrict "
        + "self set shared sizeof smooth snorm static std subroutine super target template this throw trait try type typedef "
        + "typeid typename typeof union unless unorm unsafe unsized use using varying virtual volatile wgsl where with "
        + "writeonly yield "
        + "bool f16 f32 i32 u32 vec2 vec3 vec4 array atomic ptr sampler texture "
        + "abs acos all any asin atan atan2 ceil clamp cos cross dot exp floor fract length log max min mix normalize pow "
        + "reflect refract round select sign sin smoothstep sqrt step tan trunc arrayLength").Split(' '));

    public static string Escape(string name)
        => name == "_" || name.StartsWith("__") ? "unnamed" + name
            : Reserved.Contains(name) ? name + "_"
            : name;

    /// <summary>For example <c>At</c> of an <c>Array&lt;Node&gt;</c> and an Integer is <c>At_ArrayNode_Integer</c>.</summary>
    public static string Function(string name, IEnumerable<TypeExpression> parameterTypes)
        => string.Join("_", parameterTypes.Select(TypePart).Prepend(name));

    private static string TypePart(TypeExpression t) => t.Name + string.Concat(t.TypeArgs.Select(TypePart));
}
