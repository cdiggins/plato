# Materialization: a retained scheduler slot

[Overview](README.md) · [Pipeline runtime contract](../csharp-optimizer-pipeline.md) · [Loop lowering](loops.md)

## What the pass does

[`TirArrayMaterializer.Rewrite`](../../writers/Plato.CSharpWriter/Optimization/TirArrayMaterializer.cs)
returns the function it was given. `--optimize-arrays` is still accepted, and
`CSharpWriter.RunOptimizerPasses` still calls this pass. This pass does not rename calls.
The old rename existed because `Map` used to be lazy.

`Map` and `MapRange` are eager in the live runtime. `MapEager` and `MapRangeEager` are absent
from the compiled `src/Plato.Intrinsics` sources. The loop lowerer still recognizes an
already-present `MapEager` or `MapRangeEager` name. Pass order and that recognition are the
[pipeline reference](../csharp-optimizer-pipeline.md).

[LINQ materialization](references.md#materialization) describes a related idea about sequences.
Plato's array intrinsics allocate when they build an array.

## Tests

[ArrayMaterializerTests](../../tests/PlatoTests/Optimization/ArrayMaterializerTests.cs)
checks that canonical emitted text with the flag on equals the flag off, that the flag-on
output contains neither `MapEager` nor `MapRangeEager`, and that `Rewrite` returns the same
function when the flag is on and when it is off. There is no performance claim for this flag.
