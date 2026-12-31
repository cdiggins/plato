# Plato.LlvmWriter

Compiles Plato to a Windows library (x64) through LLVM, without C++. It is a prototype for
[a part of the language](../../src/Plato.FlatIr.Lowering/README.md#what-it-covers); the way to ship native code is still
[Plato.CppWriter](../Plato.CppWriter/README.md).

```text
Plato source -> typed representation (TIR), after the shared optimizer passes
             -> flat functions          src/Plato.FlatIr.Lowering, src/Plato.FlatIr
             -> LLVM IR text            LlvmPrinter
             -> object files, cached    NativeBuild, FunctionCache, LlvmProcessTools
             -> library
```

## Tools

Nothing is downloaded. An environment variable with the path of a tool comes first.

| Tool | Variable | Otherwise |
|---|---|---|
| `opt` and `llc`, of one version | `PLATO_OPT`, `PLATO_LLC` | the `PATH`, then the .NET SDK's Android workload, which has them |
| `link` or `lld-link` | `PLATO_LINKER` | Visual Studio's `link` |
| `clang`, for the comparison only | `PLATO_CLANG` | the `PATH` |

Visual Studio's C++ tools and a Windows SDK must be installed. The import libraries of the C runtime come with them.

## Building a library

```powershell
dotnet run -c Release --project tools/benchmarks/native -- build <folder> --roots=PixelColor --out=scene.dll
```

This compiles the function `PixelColor` of the Plato files in the folder, and all it calls. A root needs a name that no
other function has. Each root becomes an export `void Name(const void* arguments, void* result, void* arena)`:

- `arguments` points to the parameters, laid out as the fields of a C struct. An array is a pointer and a 32-bit count.
- `result` is memory for the result.
- `arena` is where the arrays of the result go. [LlvmRuntime](LlvmRuntime.cs) says what it must hold, and
  [HostArena](../../tools/benchmarks/native/HostArena.cs) is one.

With `--watch` the command does not end. It builds again whenever a file in the folder changes, and prints the path of the new library. This
is the fastest way to work on a program: .NET has compiled the compiler already, and files that did not change stay parsed. A mistake in the program is
printed, and the next save tries again. Stop it with Ctrl+C.

`--dump` prints the flat functions, and `--threads` and `--passes=O2` change how LLVM runs.

## What a build reuses

| What | Found by | Kept |
|---|---|---|
| The library of a whole program | the texts of its files, the roots, the tools and the compiler ([ProgramRecords](ProgramRecords.cs)) | on disk |
| The object code of a function | its flat text and what it calls ([FunctionCache](FunctionCache.cs)) | on disk |
| The syntax tree of a file | its path and text | in memory, under `--watch` |

Resolving names, checking types and lowering run again on the whole program after any edit. For programs of the size of the benchmarks they are a
small part of a build, and nothing can then be out of date. [NativeCompiler](../../tools/benchmarks/native/NativeCompiler.cs) puts the three together.

## The cache of functions

The key of a function is a hash of its flat text, of the keys of the functions it calls, and of the target, the passes
and the tools. A Plato function depends on nothing else, so a function whose key is known is never compiled again: not
after an edit elsewhere, and not after an edit is undone. An edit compiles the function and those that call it.

Functions that lack an object file are compiled in batches, several at once. A batch also holds copies of small
functions that its own functions call, so that LLVM can inline them.

The cache is a folder, `--cache=<folder>`, and by default one under the user's temporary files. It only grows. A second
build that wants the same folder waits for the first.

## Floating point

Results have the bits that the interpreter and the C++ give. No fast-math flag is printed, multiplications are not fused
with additions, and `sin`, `exp` and the like are those of the C runtime that the C++ calls. What may differ is the sign and
payload of a NaN, which IEEE 754 leaves open and LLVM does not promise. Where the interpreter and the C++ disagree with
each other, native code follows the C++: a shift by a count outside 0 to 31 (compiler-683), and a NaN turned into an
integer (compiler-684).

## Tests and measurements

```powershell
dotnet test tests/Plato.LlvmWriter.Tests -c Release
```

runs every function of the benchmark programs that takes and returns data, and compares the bits with the
interpreter's. This also builds the generated C++, compares with its results, and times builds and calls on both paths:

```powershell
dotnet run -c Release --project tools/benchmarks/native -- all --calls=full
```

The result is 1 if two numbers differ, and for now two causes make that so. Microsoft's compiler turns `0.0 <= x ? x : -x` into an absolute value,
which is 0 and not -0 for an `x` of -0. The interpreter gives another integer for a NaN than C++ and native code (compiler-684).

`accuracy` in place of `all` compares only, and `times` measures only.

Times need an idle machine. Results are in dated reports named
`native-llvm-*` in [`docs/reports/`](../../docs/reports/).

## Limits

- Windows on x64 only.
- The subset of the language. A program outside it is refused with the name of the construct.
- Each batch starts two processes, which costs more than compiling a few small functions. A backend that calls LLVM's
  library in process would implement [ILlvmTools](ILlvmTools.cs) and change nothing else.
