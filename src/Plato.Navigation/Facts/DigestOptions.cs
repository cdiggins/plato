// Describes which declarations a digest lists and how each line is written.
namespace Ara3D.Geometry.Navigation;

/// <summary>The declaration kinds a bulk digest can list.</summary>
[Flags]
public enum DigestKinds
{
    Types = 1,
    Interfaces = 2,
    Libraries = 4,
    All = Types | Interfaces | Libraries
}

/// <summary>Selection and layout of a digest. A bulk listing uses <see cref="Kinds"/>, <see cref="Roots"/> and
/// <see cref="Folder"/>; <see cref="Ids"/> or <see cref="Names"/> switch to an explicit selection that ignores
/// kinds and laws. <see cref="Where"/> null means "on for an explicit selection, off for a bulk listing".
/// <see cref="Cases"/> false writes a sum type as <c>type Name{}</c>, the way <c>Plato.ContextExport</c> does.
/// <see cref="PerFunction"/> writes a library as one line per function instead of one line per library.</summary>
public sealed record DigestOptions(
    IReadOnlyList<string> Roots,
    string? Folder,
    DigestKinds Kinds,
    IReadOnlyList<int> Ids,
    IReadOnlyList<string> Names,
    bool? Where,
    bool Laws,
    bool Cases,
    bool PerFunction)
{
    public static readonly DigestOptions Default = new(
        Array.Empty<string>(), null, DigestKinds.All, Array.Empty<int>(), Array.Empty<string>(), null, false, true, false);

    public bool Explicit => Ids.Count > 0 || Names.Count > 0;

    public bool ShowWhere => Where ?? Explicit;
}
