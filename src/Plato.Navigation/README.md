# Plato.Navigation

A queryable navigation index over a snapshot of Plato source: go-to-definition, find-references,
per-file outline, and name search. It reuses the compiler's parser and binder — there is no second
resolver here, and there is no MCP server, IDE integration, or file watcher either. Those are
separate consumers that sit on top of this.

Plan and decisions: `docs/archive/plato-navigation-index-plan.md` in the studio repo. Tracker: `plato-236`.

## Using it

```csharp
var index = NavigationIndex.Build(SourceSnapshot.FromDirectory("legacy/stdlib-legacy"));

var hit = index.FindAt(file, line, column);
var definitions = index.GetDefinitions(hit);          // 1..N — a call offers every overload
var references = index.FindReferences(definitions[0].Id);
var outline = index.Outline(file);                    // source order
var matches = index.Search("Vector", SearchKind.Prefix);
```

`Build` is a pure function of a `SourceSnapshot`, and nothing in the pipeline reads a file. Build a
snapshot from folders (`FromDirectories`), from explicit paths (`FromFiles`), or from text you
already hold (`FromTexts` — unsaved editor buffers use the same path as anything else).

The resulting index is immutable, so reads are thread-safe with no locking. `Generation` is a hash
over the ordered per-file content hashes: two snapshots with the same generation produce identical
indexes, and any consumer can check staleness with a string compare.

`NavigationJson.Write` / `.Read` persist an index as JSON, sources included, so a reloaded index
answers every query the original does.

### CLI

```bash
dotnet run --project src/Plato.Navigation.CLI -c Release -- stats --root stdlib
dotnet run --project src/Plato.Navigation.CLI -c Release -- search Number --kind exact --root stdlib
dotnet run --project src/Plato.Navigation.CLI -c Release -- refs stdlib/foundation/primitives.plato 4 5 --root stdlib
dotnet run --project src/Plato.Navigation.CLI -c Release -- export index.json --root stdlib
```

Positions are 0-based line and column; printed locations are 1-based.

## What the records mean

`DefRecord.NameSpan` is the identifier alone — what an editor highlights. `DeclSpan` is the whole
declaration, which is what a documentation dump would print. Both carry char offsets *and*
line/column, so a consumer never needs the source text to render a location. `Span.None`
(begin = -1) means a definition with no syntax of its own.

`RefRecord.Targets` lists every definition a name could mean. `RefKind` separates the three shapes
a reference takes: a `Value` name in an expression, a `Type` name in a signature or type argument,
and an `Operator` token.

## Known limitations

- **Overloads are not disambiguated.** A call binds to a function *group*, not to one overload, so
  go-to-definition offers all of them (decision D4). Narrowing this needs the type checker's
  `FunctionGroupCallAnalysis`, which navigation deliberately does not run.
- **Compiler-generated functions have no source.** Constructors, sum-case factories and implicit
  casts are synthesized by the binder, so references to them point at their owning type.
- **Operator spans cover the operator, not a name.** `a + b` is a genuine reference to `Add`, but
  the text under the span reads `+`. Marked `RefKind.Operator` so no consumer has to guess.
- **Some names have no definition to go to**: the `Self` type, type variables (`$T`) and the
  `default` keyword are compiler built-ins. They are indexed as references with an empty target
  list rather than dropped, so the correctness sweep can prove nothing went missing silently.
- **Match-expression binders are not indexed.** They are synthesized outside the binder's recording
  path. No file in `stdlib-legacy` uses `match`; `stdlib` does.
- **Shadowing history is lost.** `Scope.Bind` overwrites, so an inner binding hides the outer one.
- **A hard bind abort degrades the whole build**, not one file — binding is whole-program. Parse
  failures are per-file. Either way `FileStatus` and `Diagnostics` say exactly what happened, and
  outline and search keep working from the AST alone.

## Correctness

[Plato.Navigation.Tests](../../tests/Plato.Navigation.Tests/README.md) gates the library against the forward `stdlib`, including its law/witness packet under `stdlib/tests/`. [Corpus.cs](../../tests/Plato.Navigation.Tests/Corpus.cs) selects the input roots.

- The identifier sweep accounts for each parsed identifier as a definition, reference or reported resolution error. Its explicit match-arm exclusions track [plato-364](../../tracker/issues/plato-364.md); they do not excuse other missing occurrences.
- Round-trip invariants check definition and reference spans, target lists, inverse reference queries and JSON persistence.
- Degraded-mode tests check that parse errors and unresolved names leave other declarations navigable.
- [AssignmentReferenceTests.cs](../../tests/Plato.Navigation.Tests/AssignmentReferenceTests.cs) checks assignment targets across nested loops and shadowed locals.
- [DegradedModeTests.cs](../../tests/Plato.Navigation.Tests/DegradedModeTests.cs) enforces a per-file budget for a fresh full index build and, separately, an unchanged update through `IncrementalIndexer`. The cached-update check also requires every parsed file to be reused.

The enforced budgets live in those tests. Timing samples and corpus counts are deliberately omitted here because they change with the source and host load. For controlled investigation, explicitly select `CheckTimingTests.MeasureNavigationRebuildPhases`; it reports parsing, binding and index construction separately for fresh and cached builds. Run timing checks without competing timed workloads. A passing cached-update check does not establish fresh-build latency, so both gates remain required.

The compiler's source-occurrence hooks support navigation without changing program semantics. Their behavior is checked through the navigation tests and the compiler's existing regression suite; generated-output comparison is a separate validation step, not a byte-identity golden gate.

## Version 2: continuously updated sources

Built (tracker `plato-238`), and nothing in v1 changed to make room for it — `NavigationIndex.Build`
and `BoundSnapshot.Create` behave exactly as before.

```csharp
var indexer = new IncrementalIndexer();
var index = indexer.Update(SourceSnapshot.FromDirectories(roots));   // cold build
index = indexer.Update(SourceSnapshot.FromDirectories(roots));       // reload: reparses only edits
```

Parse dominates a build — on a warm process, ~700 ms of parsing against ~30-60 ms of binding — so a
per-file parse cache is the whole optimization. (A cold first parse in a fresh process reads much
higher, ~1800 ms for 70 files; that is JIT, not a steady-state number, and the table below is
best-of-two on a warm process.) Binding is whole-program — `SymbolFactory` builds scopes shared across all
files before resolving any body — so it is rerun in full every time, and per-file rebinding stays
off the table.

**The cache key is (path, content hash), not the content hash alone.** Every `AstNode` carries a
range whose file path comes from the `ParserInput` it was parsed with, so reusing an AST for a
different file with identical text would misattribute every span in it. Reuse is safe because the
binder only reads the AST: it writes to symbols (`TypeDef.IsUnique`, `MemberDef.Function`), never to
a node, so the mutable fields the AST does expose (`AstParenthesized.Inner`,
`AstTypeDeclaration.Cases`) are untouched by a bind.

`IncrementalIndexer.LastUpdate` reports files parsed, files reused, and parse/bind time;
`Cache.Hits`/`Misses`/`Count` accumulate over the session. `Cache.Retain` drops superseded versions
on every update, so an editing session does not grow the cache.

The gate is that `indexer.Update(s)` is byte-identical to `NavigationIndex.Build(s)` — compared
through the JSON export, which carries sources, defs, refs, spans, targets, file states,
diagnostics and generation — for a first build, an unchanged snapshot, an edit, an add and a
removal. There is deliberately no same-generation short circuit: a reload always rebinds, which
keeps that comparison meaningful and costs ~60 ms.

Measured with `Plato.Navigation.CLI bench` (best of two runs, snapshots built from in-memory text):

| corpus | v1 build | v2 cold | v2 reload, 0 changes | v2 reload, 1 file |
|---|---|---|---|---|
| `stdlib-legacy` + `stdlib-legacy-tests` (34 files, 5020 lines) | 706 ms | 503 ms | 61 ms | 69 ms |
| `stdlib` (70 files, 13234 lines) | 779 ms | 736 ms | 59 ms | 68 ms |

An update produces a new `NavigationIndex` and consumers swap their reference; `PlatoNavigationMcp`
is the worked example. A file watcher belongs in the consumer or the CLI, not in this library
(decision D10).

## Source responsibilities

- [Indexing](Indexing/README.md) documents its responsibility and entry files.
- [Analysis](Analysis/README.md) documents its responsibility and entry files.
- [Execution](Execution/README.md) documents its responsibility and entry files.

## Facts, detectors and findings (reuse-opportunity tooling)

Three layers, built for plato-brep TKT-1262 (tracker `compiler-547`):

1. **Facts** (`Facts/`): the bound navigation index flattened once into JSON-lines tables, one file per record kind.
2. **Detectors** (`Analysis/Detectors/`): small independent analyses. Each reads `Facts` and returns `Finding` rows. They are registered in one list, `Analysis/DetectorRegistry.cs`.
3. **Reports** (`Analysis/BudgetedReport.cs`): one budgeted output shape (`summary`, `auto`, `full`) for any list of findings.

```bash
CLI="dotnet src/Plato.Navigation.CLI/bin/Release/net8.0/Plato.Navigation.CLI.dll"
$CLI facts --root stdlib=<plato>/stdlib --root lib=<consumer>/library --out <dir> [--plato-commit H] [--consumer-commit H]
$CLI find --facts <dir>                                    # lists the registered detectors
$CLI find --facts <dir> --detector EX --detail summary --top 20 --budget 12000 --out findings.jsonl \
    --consumer lib --stdlib stdlib --opt ex.minRefs=1
```

`facts` takes about 15 s for 1,009 files (parse 9 s, bind 1.3 s). A root is `label=path` (label defaults to the last path segment); a file belongs to the root with the longest matching path prefix. Files that do not parse or bind are listed in `files.jsonl` and in the printed summary, never fatal. Without `--plato-commit` the commit of the git checkout holding the `stdlib` root (else the first root) is recorded. Without `--consumer`/`--stdlib`, roots labelled `stdlib` are the standard library and every other root is the consumer's.

### The facts directory

`header.json` holds `schemaVersion` (now 1; a reader refuses a newer one with `FactsVersionException`), `platoCommit`, `consumerCommit`, `roots` (label, path), `generation` (the index's source hash), `counts` per table, `buildSeconds`, `builtAtUtc`. The reader ignores unknown properties and unknown files, so adding a property or a table does not raise the version. Names are camelCase, enums are strings, lines are 1-based, ids are indexes valid inside one directory only (re-indexing renumbers them; findings therefore carry qualified names and a key).

| File | One row per | Fields |
|---|---|---|
| `files.jsonl` | source file | `id`, `root`, `path` (relative, `/`), `state` (`Bound`, `Parsed` = parsed but the bind aborted, `ParseFailed`), `diagnostic` (first line of the first diagnostic; absent when bound), `lines` |
| `definitions.jsonl` | index definition, every kind | `id`, `kind` (`DefKind`), `name`, `owner` (definition id or -1), `fileId`, `beginLine`, `endLine` (trailing blank and comment lines trimmed), `bodyLines`, `root`, `signature` (index text), `synthetic` |
| `signatures.jsonl` | Method | `definitionId`, `parameters[]` (`name`, `definitionId` of the Parameter, `type`), `returns`, `constraints[]` (`$T: IFoo`) |
| `fields.jsonl` | Field of a type | `ownerId`, `definitionId`, `name`, `ordinal`, `type` |
| `sumcases.jsonl` | case of a sum type | `sumTypeId`, `caseId`, `name`, `ordinal`, `fields[]` (`name`, `definitionId`, `type`) |
| `types.jsonl` | Type, Interface, Library, Primitive definition | `definitionId`, `typeParameters[]`, `constraints[]`, `inherits[]`, `implements[]` (each a `type`), `isSum`, `isUnique` |
| `references.jsonl` | name occurrence | `id`, `kind` (`Value`, `Type`, `Operator`), `name`, `targets[]` (definition ids), `enclosing` (definition id or -1), `site` (`Signature` or `Body`), `fileId`, `line` |

A `type` is `{text, id, argIds[]}`: the type as written (`Array<Vector3>`), the definition id its outer name resolved to, and the resolved id of each direct argument. A later chunk adds further tables (the first is `bodyshapes.jsonl`) through `IFactContributor`; read one with `facts.Table<T>("bodyshapes")`.

### BodyShape tables

`facts` always adds two tables from the parsed bodies (`Facts/BodyShape.cs`; `--shape-floor N` sets the subtree floor, default 12, and `--shape-repeated` keeps only subtrees whose hash occurs at least twice). Each Method with a body gets one `bodyshapes` row; the hash normalises local names (parameters, lambda parameters, variables, match binders) to their binding order and literals to their kind, and keeps called names, operators, field names and type names (type variables count as one name). Comments, whitespace and parentheses do not change it.

| Table (`Facts.Table<T>`) | One row per | Fields |
|---|---|---|
| `bodyshapes` (`BodyShape`) | Method with a body | `definitionId`, `hash` (16 hex digits), `nodes`, `distinctCalls` (distinct called function and operator names), `beginLine`, `endLine`, `looseHash`, `callees`, `types` |
| `bodysubtrees` (`BodySubtree`) | proper subtree of a body with at least `floor` nodes (wrapper nodes skipped) | `definitionId`, `ordinal` (source order), `beginLine`, `endLine`, `nodes`, `hash`, `looseHash`, `callees`, `types` |

**Loose hash.** `looseHash` is a second hash family beside `hash` (which is unchanged except for the two rules below). It differs in three kinds of token: a called function name (the head of a call written with an argument list; an access without one, such as `a.IsNaN`, is a field and stays) becomes the number of its first occurrence among the called names, a type name (not a type variable) becomes its first-occurrence number among type names, and a match case name its number among case names. So two bodies that call `FixedBy` where the other calls `FixedByIndexedCounted`, or that use `P` where the other uses `Q`, share a loose hash; a body that calls one helper twice differs from one that calls two helpers. Operators, field names, match structure, locals and literal kinds stay. Equal `hash` implies equal `looseHash`. `callees` and `types` list the distinct called function names and type names in first-occurrence order (at most 16 per function, 6 per subtree), so a reader can say what differs between two members of a loose cluster. A subtree's numbers start inside the subtree.

Two normalisations apply to both families: Boolean literals keep their value (`true` and `false` are different tokens; other literals still hash by kind), and a conditional with a literal Boolean arm hashes as the operator it spells (`c ? true : e` as `c || e`, `c ? e : false` as `c && e`). Rows written before the loose family existed have an empty `looseHash` and no names.

A subtree hash renames locals by first occurrence inside the subtree, so the same fragment hashes alike in two functions whatever they call their variables; it is therefore not comparable with a `bodyshapes` hash (which renames by binding order, so swapped parameters differ). Lines come from the begin positions of the nodes inside the subtree, since node ends swallow trailing comments.

Things a detector must know:

- `targets` holds **every overload** of a function group: a call to `Min` lists all 20 or so `Min` definitions, so a reference does not identify one overload. Count references per overload with care.
- 2,885 of 381,279 references have **empty `targets`** (`Self`, `Any`, `default`, names the binder could not resolve). `type.id` is -1 for the same reason and for every **type variable** (`$T` has `id` -1 and text beginning with `$`).
- `definitions.jsonl` includes lambda parameters and local variables (kind `Parameter` or `Variable`, `owner` -1). Filter by `kind` before counting "methods" or "parameters". `primitive Number { }` is kind `Type`.
- A `Method`'s `owner` is its type or library. A `Parameter`'s owner is its method, and so is a `TypeParameter`'s owner its type. `Field` and `SumCase` owners are the type.
- `enclosing` is the innermost Type/Interface/Library/Primitive/Method/Field/SumCase definition whose declaration contains the occurrence. A reference in a method's parameter list or return type has `site` `Signature`; in its body expression `Body`. A reference inside a lambda's parameter is attributed to the method.
- `bodyLines` of a Method or Field is the number of lines after the last line of its signature through the end of the declaration, at least 1; a one-line method is 1.
- Unbound files (`*.spec.plato` in the brep library, a different DSL) have no rows in any table except `files.jsonl`.
- Operator references (`a + b`) have `kind` `Operator`, `name` of the function (`Add`) and targets of all its overloads.

### Digest

`digest` prints one compressed line per declaration from a facts directory, so that a model (or a person) can read a large library cheaply; the triage of a finding reads the digest lines of its subjects instead of source files. The lines follow `Plato.ContextExport`'s style (single spaces only where two names meet, `$` dropped from type variables), written by `Facts/DigestFormatter.cs` from the fact records and `PlatoTextCompaction`:

```
interface IArea{Area(x:Self):Number;Perimeter(x:Self):Number;}
type AngleFactor implements IValue{RadiansPerUnit:Number;Snapped:Boolean;}
type AggregateForm=ListOf|SetOf|BagOf|ArrayOf                 (a sum type lists its cases; --no-cases writes {})
library Angles{Add(a:Angle,b:Angle):Angle;Subtract(a:Angle,b:Angle):Angle;}   (one line per library)
Angles.Add(a:Angle,b:Angle):Angle @library/00-foundation/angles.library.plato:233   (--per-function, or --where)
```

```bash
$CLI digest --facts <dir> --root-label library --kinds types,interfaces --out types.txt   # bulk listing
$CLI digest --facts <dir> --root-label library --folder 05-face-meshing                   # one layer
$CLI digest --facts <dir> --names Vec3,Geo.Dot --ids 1234                                 # a definition, with @file:line
```

Options: `--root-label L,..`, `--folder PREFIX` (a path prefix relative to the root, or led by the root label), `--kinds types,libraries,interfaces`, `--ids`, `--names` (a name prints its type with fields, or every overload of a function; `Owner.Name` narrows to one library), `--where` / `--no-where` (` @root/path:line`; off for a bulk listing, on for `--ids` and `--names`), `--laws` (default: `Law_*` functions and `*.laws.plato` files are dropped), `--no-cases`, `--per-function`, `--out file`. Standard error gets `digest: N lines, M characters, ~T tokens` (characters / 4). Order: interfaces, types, libraries, each by name. A library is one line unless `--per-function` or `--where` asks for the per-function form, which repeats the library name on every line and costs about 20 % more tokens on the brep library (136k against 111k); `--ids` and `--names` ignore `--kinds` and the laws filter.

`stdlib/types-and-concepts.txt` is reproduced exactly by `digest --kinds types,interfaces --laws --no-cases` over the stdlib tiers as separate roots, but `Plato.ContextExport` keeps its own writer (it needs no binding and supports `--pretty` and `--arrows`).

### Detectors

`find --facts <dir>` lists them; `--opt key=value` sets a setting (repeatable). The class comment of each detector in `Analysis/Detectors/` has the full list of settings and the scoring; this table has what a user needs. Laws (`Law_*` functions, `*.laws.plato`) are skipped by default in every detector that has a `laws` setting.

| Code | Finds | Main settings (default) |
|---|---|---|
| `DUP` | Methods with the same normalised body (whole functions), repeated subtrees across methods (fragments), and near duplicates that differ only in renamed callees or types. Ranked by nodes saved, widened by files and layers. | `dup.minNodes` (20), `dup.fragments` (1), `dup.fragmentNodes` (30), `dup.near` (1), `dup.nearMinNodes` (40), `dup.laws` (0) |
| `FAM` | Families of near-identical consumer functions: a type family (`IsDecidedNumber`, `IsDecidedAngle`) or an affix pair (`X` and `XIn`/`XGiven`) that is a parallel copy rather than a wrapper. | `fam.minMembers` (3), `fam.minMembersLarge` (2), `fam.minNodes` (20), `fam.ladders` (0), `fam.includeDup` (0) |
| `MOV` | General-purpose consumer functions and types (no consumer type in the signature or its closure) used across layers and files: candidates for the stdlib or a shared library. `MOV-LAYER` (off by default) finds definitions used mostly from lower layers. | `mov.minUses` (2), `mov.minFiles` (2), `mov.maxClosure` (3), `mov.stdlib` (1), `mov.layer` (0), `mov.skip` (Witness,Fixture,Corpus,Generator) |
| `GRP` | Parameter groups: a set of `name: type` pairs that travels together through many signatures (a record waiting to be named), `TupleN` uses, and single loose primitive parameters such as `tol` beside a `Tolerances` record. | `grp.minSupport` (4), `grp.minFiles` (2), `grp.minStrength` (2), `grp.receiver` (exclude), `grp.tuples` (1), `grp.singles` (1), `grp.singleMin` (20) |
| `SHD` | Consumer methods that shadow a stdlib method (same name and signature, or the same body under another name); with `shd.types=1` also consumer types that repeat a stdlib type's fields. | `shd.minGrade` (1), `shd.extensions` (0), `shd.family` (4), `shd.types` (0), `shd.near` (1) |
| `TWIN` | Plain types that share fields (names and types) with each other or with a stdlib type, ranked by parallel functions over the members. It judged poorly on the plato-brep library, where same-shaped types are deliberate newtypes, so that project leaves it out of its default run. | `twin.minFields` (2), `twin.minMembers` (2), `twin.sameNames` (1), `twin.requireParallel` (0), `twin.wrappers` (0) |
| `TINY` | Small equal bodies (6 to 19 nodes, at least 2 calls and 2 parameters) under different names in several files: helpers written again and again. | `tiny.minNodes` (6), `tiny.maxNodes` (19), `tiny.minCalls` (2), `tiny.minParams` (2), `tiny.minNames` (2) |
| `EX` | Fieldless plain types of the consumer, by reference count. The template for a new detector. | `ex.minRefs` (0) |

### Adding a detector

You create one source file and one test file, and edit one line.

1. **`src/Plato.Navigation/Analysis/Detectors/<Name>Detector.cs`**: copy `ExampleDetector.cs`. Implement `IDetector`: `Code` (short upper-case, unique, it starts every finding key), `Description` (one line), and `Run(Facts facts, DetectorOptions options)` returning `IEnumerable<Finding>`. Read facts only; do not read source text or the AST. If the detector needs something the facts lack, say so instead of reading source: a new table is a separate chunk (`IFactContributor`).
2. **`tests/Plato.Navigation.Tests/<Name>DetectorTests.cs`**: one of the two complete tests under "Testing" below, with your sources: build a facts set from a small source tree with the test kit and run the detector on it.
3. **One line in `src/Plato.Navigation/Analysis/DetectorRegistry.cs`**: add `new <Name>Detector(),` to `All`.

Build a `Finding` with `Finding.Create(facts, Code, subjectIds, score, message, evidence, sites)`. Subjects are definition ids; their names come from `facts.QualifiedName` (`Owner.Name`, and for a method `Owner.Name(T1,T2)`), and the key is a hash of the code and the sorted names, so it survives re-indexing. `score` is higher for more worth a person's time. `evidence` is ordered named integers: `Finding.Counts(("uses", 3), ("files", 2))`. `sites` default to the subjects' declarations; pass your own (`facts.SiteOf(reference)`) to point at uses. `message` is one line and the only prose.

Lookups on `Facts` (all return empty or null for an unknown id):

| Call | Returns |
|---|---|
| `Definition(id)`, `DefinitionsNamed(name)`, `DefinitionsOfKind(kind)`, `DefinitionsOwnedBy(ownerId)` | `DefinitionFact` or lists |
| `QualifiedName(id)`, `SiteOf(definitionId)`, `SiteOf(reference)` | name, `FindingSite(root, file, line)` |
| `SignatureOf(methodId)`, `TypeHeaderOf(typeId)`, `FieldsOf(typeId)`, `CasesOf(sumTypeId)` | `SignatureFact`, `TypeFact`, ordered lists |
| `ReferencesTo(definitionId)`, `ReferencesIn(enclosingId)` | `ReferenceFact` lists |
| `FileOf(fileId)`, `RootOf(fileId)` | `FileFact`, root label |
| `Table<T>(name)`, `Files`, `Definitions`, `Signatures`, `Fields`, `SumCases`, `Types`, `References`, `Header` | extra tables and the whole tables |

`DetectorOptions` carries `ConsumerRoots` and `StdlibRoots` (root labels; `IsConsumer(label)`, `IsStdlib(label)`) and `Settings`, a string bag filled by `--opt key=value` (`Int(key, default)`, `Number(key, default)`, `Text(key, default)`). Prefix keys with the detector code in lower case (`ex.minRefs`) and document them on the detector class.

**Where to find what.** Read the body-shape tables through their name constants, never string literals: `facts.Table<BodyShape>(BodyShapes.ShapeTable)` and `facts.Table<BodySubtree>(BodyShapes.SubtreeTable)`. A `BodyShape` row knows its node count, hashes and called names, not its parameters.

| A detector needs | Lookup |
|---|---|
| a function's parameters (count, names, types) and return type | `facts.SignatureOf(id).Parameters` (each `ParameterFact` has `Name`, `Type`) and `.Returns`; not `BodyShape` |
| its body size and hashes | the `BodyShape` row with `DefinitionId == id`: `Nodes`, `Hash`, `LooseHash`, `DistinctCalls`; `Definition(id).BodyLines` for lines |
| the names it calls | `BodyShape.Callees` (distinct names, first-occurrence order); resolved definitions: `facts.ReferencesIn(id)`, each reference's `Targets` (every overload) |
| who uses it | `facts.ReferencesTo(id)`; the caller is `reference.Enclosing`, its file `reference.FileId` |
| its root and layer folder | `facts.RootOf(def.FileId)`; the layer is the first segment of `facts.FileOf(def.FileId).Path` (`00-foundation/x.plato`) |
| the type or library that owns it | `def.Owner`, then `facts.Definition(def.Owner)` |
| a type's fields | `facts.FieldsOf(typeId)` (`Name`, `Type`, `Ordinal`) |
| a sum type's cases | `facts.CasesOf(sumTypeId)` (each case lists its own fields) |
| the interfaces a type implements, its type parameters | `facts.TypeHeaderOf(typeId).Implements`, `.TypeParameters` |
| all methods, all types | `facts.DefinitionsOfKind(DefKind.Method)`, `DefKind.Type`; lambda parameters and locals are definitions too, so filter by kind |

**Testing.** `FactsTestKit.FromSources(("std/prims.plato", FactsTestKit.Primitives), ("lib/a.plato", "type Marker { }"))` parses, binds and builds facts in memory, body-shape tables included (so `BodyShapes.ShapeTable` is filled). The first path segment is the root label. `FactsTestKit.Options("lib")` makes `lib` the consumer and `std` the standard library; `FactsTestKit.Options(new[] { "app" }, new[] { "stdlib", "core" })` names both sets of labels when the sources use other roots. `facts.Def("Name", DefKind.Method)` fetches the one definition of that name. Give the sources the primitives they name (`FactsTestKit.Primitives` declares `Number` and `Boolean`); an unresolved name does not fail the bind but resolves to id -1. A test that calls `FactsBuilder.Build` itself needs `using Ara3D.Utils;` for `FilePath`; with the kit it does not.

A detector that reads the definitions table (what `ExampleDetector` does):

```csharp
using Ara3D.Geometry.Navigation;
using NUnit.Framework;

namespace Plato.Navigation.Tests;

[TestFixture]
public class MarkerDetectorTests
{
    [Test]
    public void ReportsFieldlessTypesOfTheConsumerOnly()
    {
        var facts = FactsTestKit.FromSources(
            ("std/prims.plato", FactsTestKit.Primitives),
            ("std/more.plato", "type StdEmpty { }"),
            ("lib/a.plato", "type Marker { }\ntype Vec { X: Number; }"));
        var found = new ExampleDetector().Run(facts, FactsTestKit.Options("lib")).ToList();
        Assert.That(found.Single().Subjects, Is.EqualTo(new[] { "Marker" }));
    }
}
```

A detector that reads body shapes (what `TinyDetector` does): the same usings and class shell, and this test:

```csharp
    [Test]
    public void ReportsEqualBodiesUnderTwoNames()
    {
        const string body = "(a == b) || (a.IsNaN && b.IsNaN)";
        var facts = FactsTestKit.FromSources(
            ("std/prims.plato", FactsTestKit.Primitives),
            ("lib/a.plato", $"library A {{ Same(a: Number, b: Number): Boolean => {body}; }}"),
            ("lib/b.plato", $"library B {{ Identical(a: Number, b: Number): Boolean => {body}; }}"));
        Assert.That(facts.Table<BodyShape>(BodyShapes.ShapeTable), Has.Count.EqualTo(2));
        var found = new TinyDetector().Run(facts, FactsTestKit.Options("lib")).ToList();
        Assert.That(found.Single().Evidence["copies"], Is.EqualTo(2));
    }
```

Settings in a test: `FactsTestKit.Options("lib") with { Settings = new Dictionary<string, string> { ["tiny.minNodes"] = "40" } }`.

The tests do not rebuild the CLI: run the build before `find` can see a new detector.

```bash
dotnet build src/Plato.Navigation.CLI -c Release -v q      # needed before `find` runs a new detector
dotnet test tests/Plato.Navigation.Tests -c Release --filter "FullyQualifiedName~<Name>DetectorTests"
dotnet src/Plato.Navigation.CLI/bin/Release/net8.0/Plato.Navigation.CLI.dll find --facts <dir> --detector <CODE> --detail summary
```

The records (`Facts/FactRecords.cs`, `Analysis/Finding.cs`, `Analysis/IDetector.cs`) change only with the orchestrator's agreement: several detectors are written in parallel against them.
