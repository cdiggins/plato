# Incremental native code

Can an edit to one Plato function reach a running native program without building the program again? This experiment
puts edits to real library functions into a running C++ program and a running C# program, checks both against the
interpreter after each edit, and reports what every step cost.

## How it works

Functions are called through a table of function pointers, except for the kinds listed under "What it does not do".
Changing a body means compiling that one body into a small DLL (C++) or assembly (C#), loading it beside the running
program, and
writing its address into the entry. Callers are not compiled again, because they read the entry at each call.

- **Front end.** `Compilation.ReplaceBodies` keeps every symbol and swaps in the new bodies.
  `TirEmitSource.Refresh` then type-checks and specializes the edited functions only.
- **C++.** `CppWriter.WritePatchable` writes the program with its table, and `CppWriter.WritePatch` writes one patch.
  A patch is compiled against the program's precompiled header. It allocates from the program's arena, through entry 0
  of the table, so arrays can pass between DLLs.
- **C#.** `ExtensionStyleWriter.WriteReplacements` writes the edited functions. `PatchableCSharp` adds the function
  pointers by rewriting the generated text, then compiles in process with Roslyn. Some functions, such as those that
  an interface asks for, are methods of the generated struct and not extension methods.
  `ExtensionStyleWriter.WriteStructMembers` writes their bodies again as static methods, and the struct's methods call
  those through pointers. `Eval` of `PerlinNoise3D`, one of the edits, is such a function.

## Running it

From the root of the repository, on Windows with Visual Studio's C++ tools and a Windows SDK installed:

```powershell
dotnet run -c Release --project experiments/incremental-native -- --opt=/Od --rounds=4
```

`--opt` is the C++ optimization flag, `--rounds` how often each function is edited, and `--out` the folder for the
generated C++ and the DLLs. Edits are made in memory; no library file changes. The exit code is 1 when an engine that
took an edit disagrees with the interpreter.

## What it does not do

- **Signatures, types and new functions.** Only bodies change. Anything else needs the program built again.
- **C++ templates and C# generics.** Their callers hold copies of them, so a patch is refused with the reason.
- **C# constants, properties, members of generic types, and functions on arrays or other runtime types.** These have no
  pointer. A function that is one of them on even one of its types is refused.
- **Plato's optimizations.** They are all off, since several copy one function's body into another, and a copy would
  keep running the old body. The compiled code is therefore slower than a normal build.
- **Unloading.** Replaced DLLs and assemblies stay loaded until the program ends, because a value may still refer to
  their code.
- **Parallel loops in a patch.** Only the arena is shared between DLLs. A patched body that calls `ParallelMapRange`
  finds no executor and runs on one thread.
- **Running while patching.** Nothing may execute in the program while a patch goes in.

.NET's own Hot Reload (`MetadataUpdater.ApplyUpdate` with Roslyn's edit-and-continue output) is an alternative to the C#
half that was not tried. It might also reach generic functions.

Measurements are in dated reports under [`docs/reports/`](../../docs/reports/).
