---
title: Architecture review
kind: architecture
date: 2026-10-25
commit: 5f88dcbf
summary: 1 defect, 4 design notes, 1 question; the typed tree is the right shared IR, and the optimizer needs facts and isolated tests more than another representation
---

# Architecture review, 2026-10-25

Scope: intermediate representations and the C# optimization pipeline. Left out: the parser, the type solver's constraint algorithm, non-C# writers except where they consume the same typed IR, and the stdlib itself. Method: a read-only pass over the compiler and the C# writer, then direct checks of the scheduler, the combinator recognizers, the marker types, and the array materializer.

Baseline: commit `5f88dcbf`. `scripts/reviews_due.py` is not in this repo. The previous report is [the reference-reader UX review](2026-10-25-ux-plato-reference.md); its findings are about that reader and were not rechecked. Optimizer tests were not re-run for this review.

At this commit the largest C# files in the writer are `CSharpWriter.cs` (1034 lines), `TirCSharpBodyWriter.cs` (951), and `CSharpConcreteTypeWriter.cs` (923). In `src/Plato.Compiler/Checking` the largest are `Solver.cs` (779), `Monomorphizer.cs` (591), and `Tir.cs` (405). The optimizer directory has 31 C# files and no README; the handbook is `docs/optimizer/README.md`. The inliner is 720 lines and the component unroller is 635. `tests/PlatoTests/Optimization` has 12 test files. One of them builds synthetic trees without compiling Plato.

## Strengths

- One typed tree is the program after type checking. `TirCall` stores the resolved callee, the instantiated signature, and an emission kind, and `TirCoerce` stores a conversion the solver already chose (`src/Plato.Compiler/Checking/Tir.cs:149-174`, `:181-186`). Writers are not supposed to guess those again.
- The same tree is what the interpreter executes and what every backend receives, before C#-only markers exist. An unknown node is an evaluation fault (`src/Plato.Interpreter/Evaluation/Interpreter.cs:243-244`). Optimized C# can be checked against that pre-optimization run.
- Pass order lives in one method, `CSharpWriter.RunOptimizerPasses` (`writers/Plato.CSharpWriter/CSharpWriter.cs:209-254`): statement inlining when enabled, then inline, fusion, component unroll, multi-consumer fusion, array materialize, loop lower.
- A writer can add a marker node without a compiler visitor. `TirNode.WithChildren` is the rebuild hook (`Tir.cs:35-40`), and `TirRewrite` walks it (`writers/Plato.CSharpWriter/Optimization/TirRewrite.cs:13-16`, `:37-38`). Ten marker types live in the C# writer, not in the compiler.
- `TirEvaluation` already represents "statements that must run, then a value" for conditionals that acquire work (`TirEvaluation.cs:9-16`). That is the statement shape scoped lowering can grow, still inside the C# writer.
- The inliner records a refusal reason instead of failing silently (`docs/csharp-optimizer-pipeline.md:178-193`). The checked-optimizer plan already says to keep this tree, this scheduler, and this rewrite hook, and to add facts rather than a second IR (`docs/design/checked-optimizer-pipeline.md:19-23`, `:49-52`).

## Defects

1. **`--optimize-arrays` renames calls to methods the runtime does not provide.** `TirArrayMaterializer` changes `Map` / `MapRange` into `MapEager` / `MapRangeEager` and documents that those helpers are not compiled into `Plato.Intrinsics`, and that the rename no longer changes behavior because the real operations are already eager (`TirArrayMaterializer.cs:10-24`). The CLI accepts the flag on its own (`src/Plato.CLI/GenerateCommand.cs:26`, `:45-52` gates only `--fuse-consumers` and `--exact-output` on `--loops`). The pipeline reference says any subset of the baseline flags is valid (`docs/csharp-optimizer-pipeline.md:52-53`). With loop lowering off, the body writer prints the rewritten name. Principle: generated C# has to compile against the runtime the writer ships. Fix: [compiler-626](../tracker/issues/compiler-626.md) — stop emitting those names, or require the flag combination that lowers them away.

## Design notes

1. **The analyses the next optimizations need are not stored anywhere.** Use counts are recomputed by walking (`TirRewrite.CountParamUses` at `TirRewrite.cs:148`). Fusion and the loop lowerer each switch on `TirCall.Name` (`TirFusion.cs:72-94`, `TirLoopLowerer.cs:62-88`). Intrinsic identity exists and is used by multi-consumer fusion and exact output (`TirIntrinsicIdentity.cs:10-15`, `TirMultiConsumerFusion.cs:62`, `TirExactOutput.cs:25`), and the checked plan says a name alone must not authorize a rewrite (`checked-optimizer-pipeline.md:54`). The 2026-10-25 census found the shapes those analyses need — a completed lowered loop, a `TirLet` alias of a `TirTempRef`, an intrinsic `Count` — and called a producer/alias fact the smallest shared improvement (`docs/reports/optimizer-secondary-tir-2026-10-25.md:35-36`, `:63-65`). Next change it slows: array facts, loop unswitching, and any rule that must prove an owned producer. Fix: a per-phase fact table on the existing tree (resolved intrinsic, owned producer, let aliases, assigned or captured symbols), thrown away after each rewrite, as [compiler-521](../tracker/issues/compiler-521.md) already specifies. A shared SSA or ANF graph would sit in front of the interpreter and the other writers; these passes are pattern rewrites on the tree those consumers already share.

2. **Lowered loops are a poor key for later facts.** `TirLoweredLoop.SourceStages`, `IndexSource`, and `ElemType` are settable (`TirLoweredLoop.cs:24-31`). `WithChildren` builds a new node and copies them (`:50-58`). The checked plan says object identity is not enough while those fields can change (`checked-optimizer-pipeline.md:102-104`). `ToString` prints only `loop:{Kind} -> {TempName}` (`TirLoweredLoop.cs:61`), and `--dump-tir` decides that a phase changed something by comparing `Body.ToString()` (`CSharpWriter.cs:224-234`). A change that only fills sources or stages does not appear in the dump. The field comment on the dump also omits fusion and consumer fusion (`CSharpWriter.cs:193-195`). Next change it slows: debugging a fusion or lowering miss, and attaching a fact to a loop node. Fix: print the loop's sources, function, and stages, and stop mutating a loop after it is built. An immutable node is warranted if a checked plan still cannot pin the fields it depends on.

3. **A pass is hard to test without generating C#.** `TirRewriteTests` builds synthetic nodes and never compiles (`tests/PlatoTests/Optimization/TirRewriteTests.cs:12-16`). The fusion tests compile a small program and count `for` loops and allocations in the emitted text (`CombinatorFusionTests.cs:15-16`), and their fixture comment says fusion and lowering match by name and type (`:21-22`). `TirTypeVerifier` checks elaborated trees (`src/Plato.Compiler/Checking/TirTypeVerifier.cs:32`) and is not called between optimizer phases. Rename counters are thread-static and reset in `WriteAll` (`TirLoopLowerer.cs:15`, `CSharpWriter.cs:765` region; inliner and fusion have the same pattern). Next change it slows: adding a recognizer or a legality check, because the failure shows up as a different C# string after every earlier pass has run. Fix: one combinator matcher, tested on synthetic calls; each pass runnable with a flag object and a compilation, returning the tree; a debug check after each phase that no unresolved node appeared and that untouched calls kept their callee.

4. **Three front-end comments still say the typed IR is unused.** `Tir.cs:19` says the tree is shadow-mode and nothing consumes it. `Elaborator.cs:18-19` and `Monomorphizer.cs:19-20` say the tree feeds no writer. Emission goes through `TirEmitSource` into `RunOptimizerPasses`. Next change it slows: anyone deciding whether a new IR belongs in the compiler. Fix: delete those three sentences. The opening of `Tir.cs` already says the tree records what writers must not re-derive.

## Questions

1. **Should the array materializer be removed, turned into an empty scheduler slot, or allowed only together with loop lowering?** ([compiler-626](../tracker/issues/compiler-626.md)). The rename is leftover from lazy arrays. [plato-231](../tracker/issues/plato-231.md) once suggested this stage as a home for static-size arrays, and that idea is still untriaged. Default if nobody decides: make the pass return its input, so the flag stops emitting `MapEager`, and leave the slot until plato-231 is accepted or dropped.

The broader representation question is already answered for current work by [compiler-521](../tracker/issues/compiler-521.md): facts and checked plans on this tree. Name-versus-identity hazards are already [compiler-483](../tracker/issues/compiler-483.md). Neither was re-filed.

## Checked with no findings

- No SSA, CFG, or ANF implementation. The design notes that mention them defer a general block IR (`docs/design/brep-compiler-optimization/scoped-lowering.md:161`).
- Marker nodes are not referenced by the interpreter. That split is what lets the interpreter stay an oracle for source behavior.
- `ComponentUnroller` is still the pattern table the typed unroller calls (`CSharpWriter.cs:474`, `TirComponentUnroller.cs:135`). It is not an abandoned second unroller.
- The compiler does not depend on the C# writer's marker types. The dependency points from the writer back to `TirNode`.
