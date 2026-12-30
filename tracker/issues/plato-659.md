---
id: plato-659
title: Let a C# patch replace functions that are struct members
type: idea
status: done
priority: "?"
effort: M
risk: med
area: plato
sprint: 
created: 2026-12-29
closed: 2026-12-30
links: [plato-656]
---

The incremental C# path (`ExtensionStyleWriter.WriteReplacements`, tried in `experiments/incremental-native/`) refuses a
function that the generated C# keeps inside a struct, such as `Eval` of `PerlinNoise3D`. Only extension methods call
through a replaceable function pointer. Every interface obligation is a struct member, so many edits need a whole build.

Two ways, of which the first was built (`WriteStructMembers`) and the second was not tried:

- Give struct members a pointer too: the member forwards its receiver and arguments to a static function pointer.
- Use .NET's Hot Reload (`MetadataUpdater.ApplyUpdate` with the output of Roslyn's `EmitDifference`), which edits a
  method in place. It may also cover generic methods and need no pointers. It must be enabled when the program starts.

## Done means

- [x] `Eval` of `PerlinNoise3D` is patched in the experiment's C# program and agrees with the interpreter.
