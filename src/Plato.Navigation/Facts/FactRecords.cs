// Defines the flat fact records exported from a navigation index for detectors to read.
using System.Text.Json.Serialization;

namespace Ara3D.Geometry.Navigation;

/// <summary>Whether a reference sits in a declaration's signature (parameter and return types,
/// inherits clauses, constraints, field and case types) or inside the body expression of a method
/// or field. A reference outside any enclosing definition counts as <see cref="Signature"/>.</summary>
public enum SiteKind
{
    Signature,
    Body
}

/// <summary>A type as written in a declaration, with what the binder resolved it to. <see cref="Id"/>
/// is the definition id of the outer type name (<c>Array</c> in <c>Array&lt;Vector3&gt;</c>), or -1 when
/// the name resolves to nothing with source (<c>Self</c>, <c>Any</c>); it can name a TypeParameter
/// definition for a type variable. <see cref="ArgIds"/> resolves each direct type argument the same way.</summary>
public sealed record TypeUse(string Text, int Id, IReadOnlyList<int> ArgIds)
{
    public static readonly TypeUse None = new("", -1, Array.Empty<int>());
}

/// <summary>One source file. <see cref="Path"/> is relative to its root and uses '/'. A file that
/// did not bind (<see cref="State"/> is not Bound) contributes no definitions, or no references when
/// the whole bind aborted; <see cref="Diagnostic"/> carries its first diagnostic. Lines are counted
/// as newline characters plus one.</summary>
public sealed record FileFact(int Id, string Root, string Path, FileState State, string? Diagnostic, int Lines)
{
    [JsonIgnore]
    public bool IsBound => State == FileState.Bound;
}

/// <summary>One definition of the navigation index, every kind (including lambda parameters and
/// locals, which have Owner -1). Lines are 1-based and inclusive; 0 means "no source span".
/// <see cref="BodyLines"/> is, for a Method or Field with a body, the number of lines after the last
/// line of its signature through the end of the declaration (at least 1); for Type, Interface, Library,
/// Primitive and SumCase the whole declaration; 0 otherwise.
/// <see cref="Signature"/> is the index's signature text (for a method <c>Name(T1, T2): R</c>, for a
/// field or parameter its type text, for a type <c>Name&lt;T&gt;</c>).</summary>
public sealed record DefinitionFact(int Id, DefKind Kind, string Name, int Owner, int FileId,
    int BeginLine, int EndLine, int BodyLines, string Root, string? Signature, bool Synthetic);

public sealed record ParameterFact(string Name, int DefinitionId, TypeUse Type);

/// <summary>The signature of a Method definition. <see cref="Constraints"/> reads <c>$T: Interface</c>,
/// one entry per bound written on the method.</summary>
public sealed record SignatureFact(int DefinitionId, IReadOnlyList<ParameterFact> Parameters, TypeUse Returns,
    IReadOnlyList<string> Constraints);

/// <summary>A field of a Type, in declaration order (<see cref="Ordinal"/> from 0).</summary>
public sealed record FieldFact(int OwnerId, int DefinitionId, string Name, int Ordinal, TypeUse Type);

public sealed record SumCaseFieldFact(string Name, int DefinitionId, TypeUse Type);

/// <summary>One case of a sum type, in declaration order. A no-payload case has no fields.</summary>
public sealed record SumCaseFact(int SumTypeId, int CaseId, string Name, int Ordinal,
    IReadOnlyList<SumCaseFieldFact> Fields);

/// <summary>Header facts of a Type, Interface, Library or Primitive definition: type parameter names
/// (as the source spells them), constraints as <c>name: Type</c>, the inherited and implemented types.</summary>
public sealed record TypeFact(int DefinitionId, IReadOnlyList<string> TypeParameters, IReadOnlyList<string> Constraints,
    IReadOnlyList<TypeUse> Inherits, IReadOnlyList<TypeUse> Implements, bool IsSum, bool IsUnique);

/// <summary>One name occurrence. <see cref="Targets"/> lists every definition the name could mean (all
/// overloads of a function group; empty for names with no source such as <c>Self</c>).
/// <see cref="Enclosing"/> is the innermost Type, Interface, Library, Primitive, Method, Field or
/// SumCase definition whose declaration contains the occurrence, or -1. Line is 1-based.</summary>
public sealed record ReferenceFact(int Id, RefKind Kind, string Name, IReadOnlyList<int> Targets, int Enclosing,
    SiteKind Site, int FileId, int Line);

/// <summary>A root folder: <see cref="Label"/> names it in findings, <see cref="Path"/> locates it.</summary>
public sealed record FactsRoot(string Label, string Path);

/// <summary>The header file of a facts directory.</summary>
public sealed record FactsHeader(int SchemaVersion, string PlatoCommit, string ConsumerCommit,
    IReadOnlyList<FactsRoot> Roots, string Generation, IReadOnlyDictionary<string, int> Counts,
    double BuildSeconds, string BuiltAtUtc);
