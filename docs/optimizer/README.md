# Plato optimizer handbook

Plato expresses geometry through small functions, fixed-component values and array combinators.
The C# optimizer removes some of that abstraction overhead before C# compilation: it exposes
callee bodies, combines producers, expands fixed shapes and emits explicit loops. It operates
on typed intermediate representation (TIR), after the compiler has resolved and specialized
functions. It is not the .NET JIT and does not perform general machine-code optimization.

The [shared optimizer](../../src/Plato.Optimizer/SharedPasses.cs) defines reusable passes.
The [C# writer](../../writers/Plato.CSharpWriter/CSharpWriter.cs) and the
[C++ CPU pipeline](../../writers/Plato.CppWriter/CppTirPipeline.cs) each select and order
passes through their own `PassOrder` list. For example, both can fuse producers and
lower loops. The C# list also includes array materialization, while the CPU list
can simplify sum case tests after inlining. Each pass checks its own switches.

Start with the [pipeline reference](../csharp-optimizer-pipeline.md) for exact scheduling,
flags, runtime contracts and a worked example. This handbook explains the individual components
and the evidence behind their intended benefits. Implementation and executable tests take
precedence over both documents.

## Components and their relationships

| Component | Core idea | Activation |
|---|---|---|
| [Inlining](inlining.md) | Substitute a resolved function body to expose hidden operations | `--inline`; scalar callees only under `--lower-scalars` |
| [Fusion](fusion.md) | Compose adjacent producers or put a producer inside its consumer | `--fuse` |
| [Literal expansion](literal-expansion.md) | Evaluate the structure of a small, statically bounded traversal at compile time | Part of `--fuse` |
| [Component expansion](component-expansion.md) | Replace fixed-size collection plumbing with field expressions | `--optimize` |
| [Multiple-consumer fusion](consumer-fusion.md) | Traverse a completed array once for adjacent independent Number folds | `--loops --fuse-consumers` |
| [Materialization](materialization.md) | Mark selected array construction boundaries with eager helper names | `--optimize-arrays`; runtime incompatibility documented |
| [Loop lowering and emission](loops.md) | Turn recognized dynamic combinators into local loops | `--loops` |
| [Exact output allocation](exact-output.md) | Allocate fixed-width FlatMap results directly for runtime array sources | `--loops --exact-output` |
| [Scalar lowering](../csharp-optimizer-pipeline.md#7b-scalar-lowering-at-emission---lower-scalars) | Compute Number, Integer and Boolean values as C# primitives inside a body, so wrapper calls cannot exhaust the JIT's inlining budget; signatures keep the wrappers | `--lower-scalars` |
| [Rewrite infrastructure](rewrite-infrastructure.md) | Rebuild typed trees and substitute parameters consistently | Used by passes |

`CSharpWriter.RunOptimizerPasses` schedules inlining, fusion, component expansion,
multiple-consumer fusion, materialization and loop lowering in that order. Exact output
allocation specializes loop emission. Scalar lowering is likewise part of emission rather than a TIR pass: it
runs after loop lowering, and the only piece of it inside the pass sequence is a scalar-only mode of the inliner.
Literal expansion belongs to fusion, rather
than being an independently scheduled pass. The [generated source map](source-map.md) gives
Greenhouse-extracted public symbols and source links, including marker nodes and host contracts.

Before these optional passes, the compiler's [short-circuit normalization](../../src/Plato.Compiler/Checking/TirShortCircuit.cs)
expresses Boolean short-circuiting as conditionals. It implements language semantics even when
optimization is disabled. After the passes, [TirCSharpBodyWriter](../../writers/Plato.CSharpWriter/TirCSharpBodyWriter.cs)
renders their trees and marker nodes. The [compiler's TIR provider](../../src/Plato.Compiler/Checking/TirEmitSource.cs)
supplies specialized bodies; the optimizer does not reparse Plato or introduce another resolver. Open-generic fallback also admits type-agnostic constructor payloads: payload values are not dispatch receivers, while unresolved expressions and unlicensed dispatch nested in constructor arguments remain rejected.

The [pipeline reference](../csharp-optimizer-pipeline.md#1-what-runs-in-order) also describes how emission preserves resolved calls when a record field has the same name.

## What effectiveness means

Removing an intermediate array is a structural benefit; it is not by itself a measured speedup.
The guides distinguish assertions about emitted C#, compiled behavior, and performance. Durable
pages intentionally omit timing and allocation measurements: use the [evaluation procedure](evaluation.md)
and retain dated results with their input, flags and environment.

For example, inlining can expose a `MapRange(...).Map(...).Reduce(...)` chain. Loop lowering
can then evaluate its stages in one index loop, with no intermediate producer arrays. Fusion
can simplify that chain first, but is not required for every producer-chain lowering. Small
literal traversals can instead become straight-line expressions inside lambdas, where the
general loop lowerer refuses to hoist loops.

These are bounded transformations, not a blanket claim of semantic equivalence for every input.
[compiler-483](../../tracker/issues/compiler-483.md) tracks investigation of sequencing,
fault/termination behavior, name-based recognition, captures and generated names. Its hypotheses
are not all confirmed bugs. Purity alone does not establish that eager evaluation can be skipped.

## Reading and using the suite

Read [evaluation](evaluation.md) before choosing flags for a workload. Follow each component's
source and test links to see its accepted and refused cases. [Related work](references.md)
connects the implementation to established compiler ideas without claiming that Plato implements
those systems in full.

Maintenance is described separately in the [Optimizer Documentation Stewardship runbook](../../tools/optimizer-docs/MAINTENANCE.md).
