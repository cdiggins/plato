---
id: compiler-626
title: Decide the fate of the array materializer
type: problem
status: idea
priority: p2
effort: S
risk: med
area: compiler
sprint: 
created: 2026-10-25
closed:
links: [writers/Plato.CSharpWriter/Optimization/TirArrayMaterializer.cs, docs/csharp-optimizer-pipeline.md, src/Plato.CLI/GenerateCommand.cs, tracker/issues/plato-231.md, reviews/2026-10-25-architecture.md]
---

## Issue

`--optimize-arrays` still rewrites `Map` and `MapRange` call names to `MapEager` and `MapRangeEager`. The pass's own comment says that rename no longer changes behavior, because those operations are already eager, and that the eager helper names exist only in an uncompiled bonepile. The CLI accepts the flag without `--loops`. The pipeline reference says any subset of the baseline flags is valid. A generation that takes the flag and skips loop lowering therefore emits a call the runtime project does not define.

This review did not run that generation. The conclusion is from the rewrite, the flag check, and the absence of those names from `src/Plato.Intrinsics`.

## Impact

Anyone who turns on array optimization without loop lowering gets C# that names missing methods. New array analyses also inherit a pass whose output spelling is a historical workaround. Leaving it in place keeps a scheduler slot that [plato-231](plato-231.md) once imagined using for static-size arrays.

## Affected code

- `writers/Plato.CSharpWriter/Optimization/TirArrayMaterializer.cs:10-24` — the rename and the stale-runtime comment.
- `writers/Plato.CSharpWriter/CSharpWriter.cs:249-250` — the pass still runs in the only scheduler.
- `src/Plato.CLI/GenerateCommand.cs:26-52` — `--optimize-arrays` is independent; `--fuse-consumers` and `--exact-output` are the flags that require `--loops`.
- `docs/csharp-optimizer-pipeline.md:52-53` — any subset of the baseline flags is described as valid.

## Cause / analysis

The pass was written when `Map` returned a lazy view. The runtime has since become eager. The loop lowerer was taught the eager names so the two flags could be combined. Nothing retired the rename once it stopped having a runtime to call.

## Priority

p2: the default unoptimized recipe is unaffected, but a documented public flag combination can name methods the runtime does not provide. Deferring it leaves the next optimizer work stepping around a no-op rename.

## Dependencies

- Touches: `CSharpWriter.RunOptimizerPasses`, the loop lowerer's accepted names, and any recipe that passes `--optimize-arrays`.
- Related: [plato-231](plato-231.md) floats using this stage for statically sized arrays. That idea is untriaged and does not by itself keep the current rename.

## Fix approaches

1. Remove the pass and reject or ignore `--optimize-arrays`, and teach the loop lowerer only the live intrinsic names. Small, and it gives up the scheduler slot plato-231 mentioned.
2. Keep the scheduler slot, make this pass return its input, and document the slot as unused until a static-size rule exists. The flag stops changing names; the phase order stays.
3. Require `--loops` whenever `--optimize-arrays` is set, so the eager names are always lowered away. The flag still does not mean what it says.

Closing this problem should record the choice in `tracker/decisions/` and leave a follow-up to do the deletion or the no-op.

## Bedrock

The invariant is that a scheduled pass either preserves a host contract the runtime implements or refuses to run. `RunOptimizerPasses` is the seam. The simple change must not invent a second array IR, and it must not keep `MapEager` as a spelling later analyses have to recognize.

**simplest-along-the-grain.**

## Done means

- [ ] A decision records whether the pass is removed, turned into a no-op slot, or gated on `--loops`.
- [ ] The pipeline reference matches that decision.
- [ ] A generation with the surviving flag combination does not emit `MapEager` or `MapRangeEager` unless the compiled runtime defines them.

## Simplest fix

Option 2 until plato-231 is triaged: the pass returns its input, and the handbook says the flag currently changes nothing. That stops the missing-method names without deleting a phase another idea still points at.
