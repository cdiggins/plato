# Optimizer facts and tests

Revision: R1. No commit holds it; the user did not ask for commits. Builders do not commit, do not push, and do not run `dotnet build` or `dotnet test` (one shared `bin`/`obj`). The supervisor runs the tests after the edits stop.

Workflow: Plato has no `PROJECT.md`. This wave follows the 2026-10-25 architecture review (`reviews/2026-10-25-architecture.md`). It does not adopt the repository. The full producer/alias fact table and checked plans stay with [compiler-521](../tracker/issues/compiler-521.md).

## Acceptance

A reader can point at one function, `TirCombinatorMatch.TryMatch`, for "is this call an array combinator the C# optimizer may rewrite?" A call whose resolved callee lives outside `Intrinsics`, `Primitives`, and `Collections` is refused when a compilation is available. A call with a null callee keeps today's name-and-shape behavior, so synthetic trees and the current fixtures still lower.

`--optimize-arrays` stays a scheduler slot and does not rename `Map` or `MapRange`. Generated text with the flag on matches the flag off. The pipeline reference and the materialization guide say that.

`TirLoweredLoop.SourceStages`, `IndexSource`, and `ElemType` are set only while the node is being built. Its printed form includes the sources and the stage count, so `--dump-tir` can show a fusion change.

`CSharpWriter.CheckPhases`, off by default, runs after each optimizer pass and throws if that pass introduced a `TirUnresolved` node.

Out of scope: a new shared IR, SSA, deleting `--optimize-arrays`, interpreter support for marker nodes, and the compiler-521 checked-plan slice.

## Contract R1

File: `writers/Plato.CSharpWriter/Optimization/TirCombinatorMatch.cs`

```csharp
public enum ArrayCombinatorKind
{
    Map, MapIdx, MapRange, Zip2, Zip3, Reduce, All, Any, FlatMap, Reverse,
    WithNext, MapPairs, MapTriplets, MapQuartets,
}

public readonly struct ArrayCombinatorMatch
{
    public ArrayCombinatorKind Kind { get; }
    public IReadOnlyList<TirNode> Sources { get; }
    public TirNode Function { get; }
    public TirNode Seed { get; }
    public TirNode IncludeFirst { get; }
    public FunctionDef Callee { get; }
}

public static class TirCombinatorMatch
{
    public static bool IsArrayLibraryFunction(FunctionDef function, Compilation compilation, string name);
    public static bool TryMatch(TirCall call, Compilation compilation, out ArrayCombinatorMatch match);
}
```

`IsArrayLibraryFunction` is true when `function` and `compilation` are non-null, `function.Name` equals `name`, `function.OwnerType` is the `Intrinsics`, `Primitives`, or `Collections` library from `compilation.LibraryDefinitionsByName` (reference equality), and that library's function list contains `function` (reference equality). A body is allowed. `Map` in `Primitives` is a body; `MapRange` in `Intrinsics` is not.

`TryMatch` copies the shape switch in `TirLoopLowerer.TryLower` (`TirLoopLowerer.cs` around the `switch (c.Name)` that sets `kind`, `sources`, `fn`, `seed`, and `includeFirst`). It does not walk producer chains, choose an element type, or allocate a loop. `MapEager` matches as `Map`, and `MapRangeEager` matches as `MapRange`, with the library check using the canonical name `Map` or `MapRange`. `Zip` with three list-shaped arguments is `Zip2`; with four it is `Zip3`.

Authorization: if `call.Callee` is null or `compilation` is null, name and shape are enough. If both are present, `IsArrayLibraryFunction` must succeed for the canonical name. That refuses a user library's `Map` and still accepts the foundation array functions and the test fixtures that declare those functions on `library Intrinsics`.

Worked example: a `TirCall` named `Map` with a null callee, two arguments, a list-typed receiver, and a one-parameter lambda matches `ArrayCombinatorKind.Map`, sources = the receiver, function = the lambda. The same shape whose callee's owner is a user library does not match.

## Chunks

Contracts: `TirCombinatorMatch.cs` stub at R1 (returns false until C1). Baseline tests: not re-run before the wave.

| Id | One-sentence outcome | Owner | Fence (writes only) | Depends on | Test command | Expected (h) | Actual (h) | Resources |
|---|---|---|---|---|---|---|---|---|
| C1 | Implement combinator identity and shape matching | builder | `writers/Plato.CSharpWriter/Optimization/TirCombinatorMatch.cs`, `tests/PlatoTests/Optimization/TirCombinatorMatchTests.cs` | R1 stub | supervisor: `dotnet test tests/PlatoTests/PlatoTests.csproj -c Release --filter FullyQualifiedName~TirCombinatorMatchTests` | 1.5 | | none |
| C2 | Fusion and loop lowering call the matcher | builder | `writers/Plato.CSharpWriter/Optimization/TirFusion.cs`, `writers/Plato.CSharpWriter/Optimization/TirLoopLowerer.cs`, `writers/Plato.CSharpWriter/Optimization/TirLoopLowerer.Scopes.cs`, `tests/PlatoTests/Optimization/CombinatorIdentityTests.cs` | C1 | supervisor: filter `CombinatorFusionTests\|LoopLowererArrayTypeTests\|CombinatorIdentityTests` | 1.5 | | none |
| C3 | Array materializer returns its input | builder | `writers/Plato.CSharpWriter/Optimization/TirArrayMaterializer.cs`, `tests/PlatoTests/Optimization/ArrayMaterializerTests.cs`, `docs/optimizer/materialization.md`, `docs/csharp-optimizer-pipeline.md` | - | supervisor: filter `ArrayMaterializerTests` | 1 | | none |
| C4 | Lowered loops are immutable after construction and print their payload | builder | `writers/Plato.CSharpWriter/Optimization/TirLoweredLoop.cs`, `tests/PlatoTests/Optimization/TirLoweredLoopTests.cs` | - | supervisor: filter `TirLoweredLoopTests\|TirRewriteTests` | 0.5 | written | none |
| C5 | Optional per-phase unresolved-node check, and an accurate dump label | builder | `writers/Plato.CSharpWriter/Optimization/TirOptimizerCheck.cs`, `writers/Plato.CSharpWriter/CSharpWriter.cs`, `tests/PlatoTests/Optimization/TirOptimizerCheckTests.cs` | - | supervisor: filter `TirOptimizerCheckTests` | 1 | | none |
| C6 | Remove the shadow-mode sentences | supervisor | `src/Plato.Compiler/Checking/Tir.cs`, `src/Plato.Compiler/Checking/Elaborator.cs`, `src/Plato.Compiler/Checking/Monomorphizer.cs` | - | none (comments) | 0.2 | | none |

C2 starts only after C1's tests pass. C1, C3, C4, C5, and C6 start together.

Supervisor-owned, not in a fence: this plan, `tools/optimizer-docs/**`, `docs/optimizer/source-map.md`, `tracker/**`, and the final test run. After C3 (and any other optimizer-source edit) the supervisor refreshes optimizer docs if Greenhouse is available.

## Considered and rejected

- **Option:** a shared SSA or block IR. **Reason:** the review found the missing piece is facts on the current tree; the interpreter and the other writers already consume that tree. **Would change if:** a pass needs control edges the statement nodes cannot name.
- **Option:** require `TirIntrinsicIdentity` for every combinator. **Reason:** `Map`, `Zip`, `All`, and `Any` are bodies in `Primitives`, not intrinsics. Requiring an empty body would stop lowering the standard library. **Would change if:** those functions move into the intrinsics library.
- **Option:** delete `--optimize-arrays`. **Reason:** [plato-231](../tracker/issues/plato-231.md) still names the stage, and [compiler-626](../tracker/issues/compiler-626.md) left "keep the slot, make it a no-op" as the default. **Would change if:** plato-231 is dropped.
- **Option:** four builders each run `dotnet test`. **Reason:** they share one test project's output directory. **Would change if:** each chunk had its own project.

## Build log

| Merge | Chunk | Commit | Check took (s) | Result | Note |
|---|---|---|---|---|---|
| | C1 | none (left uncommitted) | 52 | pass | 39 tests passed, including the matcher, lowered-loop, rewrite, phase-check, and materializer filters. One compile fix: `Logger` qualified as `Ara3D.Logging.Logger`. |
| | C3 | none (left uncommitted) | 52 | pass | Included in that same run. |
| | C4 | none (left uncommitted) | 52 | pass | Included in that same run. |
| | C5 | none (left uncommitted) | 52 | pass | Included in that same run. |
| | C2 | none (left uncommitted) | 1298 | pass | Fusion, loop lowering, identity, matcher, literal unroll, flat-map, exact output, and multi-consumer tests: 87 passed. |

Outcome: the code and the tests named above pass. Nothing is committed. Greenhouse source-map refresh was not run.

## Integration, 2026-12-24

Main had rebuilt the optimizer (`src/Plato.Optimizer`, a pass registry, a fact table) after this plan was carried out. Only the identity rule was ported, as `TirIntrinsicIdentity.MayBeArrayOperation`: without it, `CombinatorIdentityTests` failed two of three on main. Not ported: the shape matcher (main's lowerer now recognizes more operations than it does), the per-phase unresolved-node check, the immutable `TirLoweredLoop`, and the materializer change, which stays open as [compiler-626](../tracker/issues/compiler-626.md). The original code is in commit cd8cfad2.
