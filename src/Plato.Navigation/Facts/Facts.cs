// Holds the loaded fact tables and the lookups detectors use over them.
using System.Text.Json;

namespace Ara3D.Geometry.Navigation;

/// <summary>An immutable set of fact tables with indexed lookups. Built in memory by
/// <see cref="FactsBuilder"/> or loaded from a facts directory with <see cref="Load"/>. Ids are
/// stable within one facts set only. Every lookup returns an empty list or null for an unknown id.
/// Extra tables (<see cref="Table{T}"/>) hold record kinds added by later chunks.</summary>
public sealed class Facts
{
    public FactsHeader Header { get; }
    public IReadOnlyList<FileFact> Files { get; }
    public IReadOnlyList<DefinitionFact> Definitions { get; }
    public IReadOnlyList<SignatureFact> Signatures { get; }
    public IReadOnlyList<FieldFact> Fields { get; }
    public IReadOnlyList<SumCaseFact> SumCases { get; }
    public IReadOnlyList<TypeFact> Types { get; }
    public IReadOnlyList<ReferenceFact> References { get; }

    /// <summary>The directory the facts were loaded from or saved to; null for purely in-memory facts.</summary>
    public string? Directory { get; private set; }

    private readonly IReadOnlyDictionary<string, IReadOnlyList<object>> _extras;
    private readonly Dictionary<string, IReadOnlyList<object>> _diskTables = new();

    private readonly Dictionary<int, DefinitionFact> _defs;
    private readonly Dictionary<int, FileFact> _files;
    private readonly Dictionary<int, SignatureFact> _signatures;
    private readonly Dictionary<int, TypeFact> _types;
    private readonly ILookup<int, DefinitionFact> _byOwner;
    private readonly ILookup<string, DefinitionFact> _byName;
    private readonly ILookup<DefKind, DefinitionFact> _byKind;
    private readonly ILookup<int, FieldFact> _fieldsByOwner;
    private readonly ILookup<int, SumCaseFact> _casesBySum;
    private readonly Lazy<ILookup<int, ReferenceFact>> _refsTo;
    private readonly Lazy<ILookup<int, ReferenceFact>> _refsIn;

    public Facts(FactsHeader header, IReadOnlyList<FileFact> files, IReadOnlyList<DefinitionFact> definitions,
        IReadOnlyList<SignatureFact> signatures, IReadOnlyList<FieldFact> fields, IReadOnlyList<SumCaseFact> sumCases,
        IReadOnlyList<TypeFact> types, IReadOnlyList<ReferenceFact> references,
        IReadOnlyDictionary<string, IReadOnlyList<object>>? extras = null)
    {
        Header = header;
        Files = files;
        Definitions = definitions;
        Signatures = signatures;
        Fields = fields;
        SumCases = sumCases;
        Types = types;
        References = references;
        _extras = extras ?? new Dictionary<string, IReadOnlyList<object>>();

        _defs = definitions.ToDictionary(d => d.Id);
        _files = files.ToDictionary(f => f.Id);
        _signatures = signatures.ToDictionary(s => s.DefinitionId);
        _types = types.ToDictionary(t => t.DefinitionId);
        _byOwner = definitions.ToLookup(d => d.Owner);
        _byName = definitions.ToLookup(d => d.Name, StringComparer.Ordinal);
        _byKind = definitions.ToLookup(d => d.Kind);
        _fieldsByOwner = fields.ToLookup(f => f.OwnerId);
        _casesBySum = sumCases.ToLookup(c => c.SumTypeId);
        _refsTo = new Lazy<ILookup<int, ReferenceFact>>(()
            => references.SelectMany(r => r.Targets.Select(t => (t, r))).ToLookup(x => x.t, x => x.r));
        _refsIn = new Lazy<ILookup<int, ReferenceFact>>(() => references.ToLookup(r => r.Enclosing));
    }

    /// <summary>A copy of these facts with one more table, for a contributor that computes it during the build.</summary>
    public Facts WithTable<T>(string name, IReadOnlyList<T> rows) where T : notnull
    {
        var extras = new Dictionary<string, IReadOnlyList<object>>(_extras)
        {
            [name] = rows.Select(r => (object)r).ToList()
        };
        var counts = new Dictionary<string, int>(Header.Counts) { [name] = rows.Count };
        return new Facts(Header with { Counts = counts }, Files, Definitions, Signatures, Fields, SumCases, Types,
            References, extras) { Directory = Directory };
    }

    public Facts WithHeader(Func<FactsHeader, FactsHeader> change)
        => new(change(Header), Files, Definitions, Signatures, Fields, SumCases, Types, References, _extras)
        {
            Directory = Directory
        };

    // ----- definitions -----

    public DefinitionFact? Definition(int id) => _defs.GetValueOrDefault(id);

    /// <summary>Definitions whose Owner is <paramref name="ownerId"/>: a type's methods, fields, type
    /// parameters and cases; a method's parameters. Owner -1 lists the file-level definitions.</summary>
    public IReadOnlyList<DefinitionFact> DefinitionsOwnedBy(int ownerId) => _byOwner[ownerId].ToList();

    /// <summary>Every definition with exactly this name, of any kind and in any root (overloads included).</summary>
    public IReadOnlyList<DefinitionFact> DefinitionsNamed(string name) => _byName[name].ToList();

    public IReadOnlyList<DefinitionFact> DefinitionsOfKind(DefKind kind) => _byKind[kind].ToList();

    /// <summary>Owner name plus name, with a method's parameter type texts: <c>Vector3.Add(Vector3,Vector3)</c>.
    /// This is the identity findings use, so it does not contain ids.</summary>
    public string QualifiedName(int definitionId)
    {
        var d = Definition(definitionId);
        if (d == null)
            return "";
        var owner = Definition(d.Owner);
        var name = owner == null ? d.Name : owner.Name + "." + d.Name;
        var signature = SignatureOf(definitionId);
        return signature == null
            ? name
            : name + "(" + string.Join(",", signature.Parameters.Select(p => p.Type.Text)) + ")";
    }

    // ----- structure -----

    public SignatureFact? SignatureOf(int methodId) => _signatures.GetValueOrDefault(methodId);

    public TypeFact? TypeHeaderOf(int typeId) => _types.GetValueOrDefault(typeId);

    public IReadOnlyList<FieldFact> FieldsOf(int typeId) => _fieldsByOwner[typeId].OrderBy(f => f.Ordinal).ToList();

    public IReadOnlyList<SumCaseFact> CasesOf(int sumTypeId) => _casesBySum[sumTypeId].OrderBy(c => c.Ordinal).ToList();

    // ----- references -----

    /// <summary>References whose Targets contain the definition (a call into an overload group
    /// references every overload of it).</summary>
    public IReadOnlyList<ReferenceFact> ReferencesTo(int definitionId) => _refsTo.Value[definitionId].ToList();

    /// <summary>References whose innermost enclosing definition is the given one. The type body's own
    /// references are not rolled up from its members; ask each member.</summary>
    public IReadOnlyList<ReferenceFact> ReferencesIn(int enclosingId) => _refsIn.Value[enclosingId].ToList();

    // ----- files and roots -----

    public FileFact? FileOf(int fileId) => _files.GetValueOrDefault(fileId);

    /// <summary>The root label of a file, or "" for an unknown file id.</summary>
    public string RootOf(int fileId) => FileOf(fileId)?.Root ?? "";

    /// <summary>The root label, relative file path and 1-based line of a definition's declaration.</summary>
    public FindingSite? SiteOf(int definitionId)
    {
        var d = Definition(definitionId);
        var file = d == null ? null : FileOf(d.FileId);
        return d == null || file == null ? null : new FindingSite(file.Root, file.Path, d.BeginLine);
    }

    public FindingSite? SiteOf(ReferenceFact reference)
    {
        var file = FileOf(reference.FileId);
        return file == null ? null : new FindingSite(file.Root, file.Path, reference.Line);
    }

    // ----- extra tables -----

    /// <summary>The rows of a table that is not one of the core tables (for example <c>bodyshapes</c>),
    /// from memory when the builder attached it, else from <c>name.jsonl</c> in <see cref="Directory"/>
    /// (cached after the first read). Empty when neither exists.</summary>
    public IReadOnlyList<T> Table<T>(string name) where T : class
    {
        IReadOnlyList<object>? rows;
        lock (_diskTables)
        {
            if (!_extras.TryGetValue(name, out rows) && !_diskTables.TryGetValue(name, out rows))
            {
                var path = Directory == null ? null : FactsSchema.TablePath(Directory, name);
                rows = path != null && System.IO.File.Exists(path)
                    ? JsonLines.Read<T>(path).Cast<object>().ToList()
                    : new List<object>();
                _diskTables[name] = rows;
            }
        }
        return rows.Cast<T>().ToList();
    }

    // ----- persistence -----

    /// <summary>Writes the header and every table to <paramref name="directory"/>, which is created.</summary>
    public void Save(string directory)
    {
        System.IO.Directory.CreateDirectory(directory);
        JsonLines.Write(FactsSchema.TablePath(directory, FactsSchema.Files), Files);
        JsonLines.Write(FactsSchema.TablePath(directory, FactsSchema.Definitions), Definitions);
        JsonLines.Write(FactsSchema.TablePath(directory, FactsSchema.Signatures), Signatures);
        JsonLines.Write(FactsSchema.TablePath(directory, FactsSchema.Fields), Fields);
        JsonLines.Write(FactsSchema.TablePath(directory, FactsSchema.SumCases), SumCases);
        JsonLines.Write(FactsSchema.TablePath(directory, FactsSchema.Types), Types);
        JsonLines.Write(FactsSchema.TablePath(directory, FactsSchema.References), References);
        foreach (var (name, rows) in _extras)
            JsonLines.WriteObjects(FactsSchema.TablePath(directory, name), rows);
        System.IO.File.WriteAllText(Path.Combine(directory, FactsSchema.HeaderFile), JsonLines.Serialize(Header));
        Directory = directory;
    }

    /// <summary>Reads a facts directory. Throws <see cref="FactsVersionException"/> when its header
    /// carries a newer schema version; unknown files and unknown properties are ignored.</summary>
    public static Facts Load(string directory)
    {
        var header = ReadHeader(directory);
        return new Facts(header,
            Read<FileFact>(directory, FactsSchema.Files),
            Read<DefinitionFact>(directory, FactsSchema.Definitions),
            Read<SignatureFact>(directory, FactsSchema.Signatures),
            Read<FieldFact>(directory, FactsSchema.Fields),
            Read<SumCaseFact>(directory, FactsSchema.SumCases),
            Read<TypeFact>(directory, FactsSchema.Types),
            Read<ReferenceFact>(directory, FactsSchema.References)) { Directory = directory };
    }

    public static FactsHeader ReadHeader(string directory)
    {
        var path = Path.Combine(directory, FactsSchema.HeaderFile);
        var header = JsonSerializer.Deserialize<FactsHeader>(System.IO.File.ReadAllText(path), JsonLines.Options)
                     ?? throw new FormatException($"Empty header {path}");
        return header.SchemaVersion > FactsSchema.Version
            ? throw new FactsVersionException(header.SchemaVersion, FactsSchema.Version)
            : header;
    }

    private static List<T> Read<T>(string directory, string table)
    {
        var path = FactsSchema.TablePath(directory, table);
        return System.IO.File.Exists(path) ? JsonLines.Read<T>(path).ToList() : new List<T>();
    }
}
