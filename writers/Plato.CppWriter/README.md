# Plato.CppWriter

The experimental C++ writer generates native library code from Plato's typed intermediate
representation. Choose a target before relying on its numeric precision or storage limits.

| Command options | Output | Runtime |
|---|---|---|
| `--cpp` | `plato.hpp` | C++17 with fixed-capacity strings and arrays |
| `--cuda` | `plato.cu` | CUDA with the same function bodies as default C++ |
| `--cpp --profile=cpu64i32` | Headers and C++ source files | Host CPU with dynamic arrays and builders |

## Host CPU

From the repository root, generate into a fresh directory. Replace `MyFunction` with
an entry point in your source.

```sh
dotnet run --project src/Plato.CLI -c Release -- <inputFolder> --out=<outputFolder> --cpp --profile=cpu64i32 --cpp-roots=MyFunction
```

The [CLI](../../src/Plato.CLI/GenerateCommand.cs) enables inlining for this profile.
The optional `--cpp-roots=A,B` checks named functions and the calls the writer recorded
from them. It can return an error **after writing files** for an unknown root or a
missing reachable function. Without roots, check the skipped count yourself.
Compile the generated `plato_functions_*.cpp` and all `plato_json*.cpp` files and link them with a
host that includes `plato_functions.hpp`. Test the calls your application needs.

The [CPU writer](CppWriter.Cpu.cs) uses `double` for `Number`, `int32_t` for `Integer`,
ordinary structs for vectors and a case tag plus payload fields for closed sums.
The [CPU runtime](prelude/plato_cpu.hpp) includes separate headers for the arena,
UTF-16 string views, arrays and builders. Keep the generated headers together.
Resetting the thread-local arena runs destructors for nontrivial elements and
invalidates views into its storage. Copy any arena-backed text the host needs
after reset.

## Default C++ and CUDA

```
Plato.CLI [inputFolder] [outputFolder] --cpp
Plato.CLI [inputFolder] [outputFolder] --cuda
Plato.CLI [inputFolder] [outputFolder] --cpp --inline
```

`--cpp` writes `plato.hpp` (portable C++17), `--cuda` writes `plato.cu` (nvcc). Each file is
self-contained: preamble, structs, structural equality, reflection helpers, all function
prototypes, all function definitions, then a trailing comment block listing everything skipped
and why. Prototypes come first, so definition order never matters.

`--inline` runs the shared `TirInliner` β-reducer before body emit (same as the C# path), so
`Map`/`Reduce`/`Sum` and friends can specialize function values away. Off by default; the
compile-gate tests turn it on.

### Shared function bodies

The test `Dialects_Differ_Only_In_The_Preamble` compares default C++ with CUDA.
The body writer emits `float2/float3/float4`, `make_floatN(...)`, native operators and
`plato::` math helpers; the preamble is what makes those mean the right thing:

| | C++ | CUDA |
|---|---|---|
| vector types | declared in the preamble, layout-compatible with CUDA's | `#include <cuda_runtime.h>` |
| `PLATO_FN` | `inline` | `__host__ __device__ inline` |
| vector operators | preamble | preamble (CUDA deliberately ships none; `helper_math.h` is sample-only) |

### Output model

| Plato | C++ / CUDA |
|---|---|
| `Number` / `Integer` / `Boolean` | `float` / `int` / `bool` |
| `Character` | `char` (device+host POD) |
| `String` | fixed-capacity POD `String { char data[PLATO_STRING_CAP]; int len; }` (default cap 64); literals via `make_string_n`; **not** `std::string` |
| `Array<T>` / `IArray<T>` | fixed-capacity POD `Array<T> { T data[PLATO_ARRAY_CAP]; int count; }` (default cap 64); literals via `make_array(...)`; **not** `std::vector` |
| `Angle` | synthesized `struct Angle { float Radians; }` (Plato type is fieldless; matches `.Radians` intrinsics) |
| `Vector2D/3D/4D` | `float2/float3/float4`; `X/Y/Z/W` become `.x/.y/.z/.w`; constructed with `make_floatN` |
| other non-generic concrete types | aggregate `struct`, constructed positionally (`Point2D{ … }`), plus generated field-wise `operator==` / `operator!=` |
| every function | a **free function**: `v.Length` → `Length(v)`. C++ overloading lets `Add(float2,float2)` and `Add(float3,float3)` coexist |
| static members (`_: T`) | free functions that keep the `_` parameter as a type tag (`UnitX(float2{})`) so overloads stay distinct |
| constants | zero-argument functions (`Pi()`) |
| bodiless intrinsics | `<cmath>` (`sqrtf`, `powf`, `fmodf`, …) and the `plato::` helpers (`dot_`, `cross_`, `length_`, `mix_`, `clamp_`, …); float-field structs (`Point2D`, …) lower componentwise / via `make_floatN` |
| `Equals` / `NotEquals` / `GetHashCode` / `TypeName` / `ToString` | generated for representable types; **ToString formats values** (numbers, vectors, structs) into the String buffer via hand-rolled append helpers (no iostream / snprintf) |
| `IArrayLike` value types | structural `At` / `Count` / `NumComponents` / `Components` / `Reverse` / `CreateFrom*`; field-expanded templates for `MapComponents` / `ZipComponents` / `All*` / `Any*`; `At` **clamps** out of range; non-floatN `Components` returns `Array<T>` |

`Number` is `float`, not `double`, in both dialects: CUDA device code is float-first and the two
outputs have to agree.

**Why fixed `String` / `Array` instead of heap?** Identical C++/CUDA bodies and no device heap:
inline buffers match the String story. Raise `PLATO_STRING_CAP` / `PLATO_ARRAY_CAP` if needed.
Oversized `Range` / `Map` / `FlatMap` results clamp to the cap.

**Array surface in the preamble:** `Count` / `At` / `Range` / `MapRange` / `Map` / `Zip` (2- and
3-arg) / `Reduce` / `All` / `Any` / `Reverse` / `FlatMap` / `Concatenate` / `Append` / `Prepend`
plus `make_array` / `make_array_empty`.

### Two things C++ forces that GLSL did not

- **Type-named conversion functions are renamed.** `Matrix4x4(Transform3D)` would hide the type
  `Matrix4x4`, after which the type could not be named in a later signature. Those emit as
  `ToMatrix4x4`, and call sites follow. A type-named call is only treated as *construction* when
  its arguments are scalar components.
- **Conversions are explicit.** The generated structs have no implicit conversion operators, so a `TirCoerce`
  between struct types — and a returned value whose type differs from the declared return type —
  becomes a real call to the library's own conversion function (or a field swizzle when the
  types are matching-arity float aggregates ↔ `floatN`). `Angle` ↔ `float` uses `.Radians` /
  `Angle{ … }`.

### How the writer skips functions

Every emitted body records the free functions it calls, with argument types. After collection the
writer drops, to a fixpoint, any function that calls a signature nothing emitted (allowing the
int→float promotion C++ would apply on its own). A skipped function therefore cannot take its
callers down with it — which is what makes "the whole standard library compiles" achievable rather
than aspirational.

### Limits of default C++ and CUDA

- **`Array2D` / `Array3D` / `MakeArray2D`** — still no multi-dimensional POD.
- **`FieldNames` / `FieldValues` / `GetType`** — need `Type` (ignored) and/or richer reflection.
- **`WithNext` and related zipper helpers** — not yet in the preamble; callers prune away.
- **Large arrays** — anything needing more than `PLATO_ARRAY_CAP` elements clamps or skips
  (mesh builders with big `MapRange` still limited).
- **`CreateFromComponents` / `CreateFromComponent` on fully dynamic inputs** — fixed-size and
  `Array<T>` overloads are generated for IArrayLike; remaining dynamic cases may still skip.

## Verification

The [writer tests](../../tests/Plato.CppWriter.Tests/README.md) check compilation of
default C++ and CUDA. They log emitted and skipped functions for each input.

For the CPU runtime, run these commands from the repository root in a Visual Studio
developer PowerShell with the Windows SDK installed.

```powershell
.\writers\Plato.CppWriter\cpu-prelude-check\sync.ps1
cl /Iwriters/Plato.CppWriter/prelude /nologo /EHsc /std:c++17 /Fo$env:TEMP\plato-check.obj /Fe$env:TEMP\plato-check.exe writers\Plato.CppWriter\cpu-prelude-check\check.cpp
if ($LASTEXITCODE -eq 0) { & "$env:TEMP\plato-check.exe" }
```

The script checks for missing or unused headers in [prelude](prelude/). The
[standalone test](cpu-prelude-check/check.cpp) checks runtime values and prints
`OK` on success. The writer tests also compile and run generated CPU functions for string and array borrowing.

## Source navigation

`CppWriter.cs` coordinates declarations and output. `TirCppBodyWriter.cs` renders typed intermediate representation (typed IR) function bodies, and `PlatoAnalyzer.cs` selects function implementations. `CppWriterExtensions.cs` provides the compilation entry point.
`CppPrelude.cs` provides portable math and vector helpers. `CppDialect.cs` selects the target.
[`CppCpuPrelude.cs`](CppCpuPrelude.cs) loads the CPU headers.

## CPU lifetime and interoperability

CPU optimization context is owned by each CppWriter. Separate compilations may generate concurrently without sharing the cached optimization host or options. A single writer remains a mutable, single-operation emitter. The shared passes and their order are unchanged.

The CPU runtime defines PLATO_ARENA_LIFETIMES and owns nontrivial array element destruction. Hosts must use plato::arena_mark()/arena_rollback() rather than changing ArenaBlock.used directly: rollback destroys temporary elements in reverse order before storage reuse. Reset also destroys elements; thread exit releases elements and blocks. Marks cannot cross threads or reset. Array views must not outlive their region. Allocation-size overflow aborts. Constructors and destructors used in the no-exception runtime must not throw.

CppCpuOptions.ShareCalls enables the same conservative TirSharedCalls pass as C#, after consumer fusion and before loops. It is opt-in through the writer API; the CLI and shipping defaults do not enable it yet. Branch-only calls, differing arguments and affine/array operations retain the shared pass's refusal rules. Wider sharing and BREP performance promotion require separate evidence.

CPU array wire contract: `Array<T>{}` is the CLR-compatible null default;
`Array<T>{data, count}` and array-producing operations construct present arrays,
including `[]` when count is zero. JSON preserves this distinction recursively.
The presence bit does not change element counts or array indexing. Hosts must use
constructors rather than fill a default view's pointer/count fields directly.

CPU text contract: `Character` is an unsigned UTF-16 code unit (`char16_t`) and
`String` is an immutable view of UTF-16 code units: a pointer and a length,
trivially copyable and trivially destructible, like `Array<T>`. The code units
are in static storage (a `u"..."` literal, `PLATO_STR`, the string pool), in the
arena of the thread that made the String (`operator+`, `ToString`, `ToText`,
`StringFromUtf8`, `make_string_n`, `from_json`; `Substring` and `FromCharacters`
view units that already exist), or in storage the host owns. A String in an arena
is valid until that thread resets its arena, rolls it back past the allocation, or
exits: a host that keeps one across a reset or hands it to another thread
deep-copies it first (`string_copy` into the calling thread's arena, or a
`std::u16string` or `StringToUtf8` of its own). Equality, order and hashing read
the code units. A call that returns a String or a record holding one is not a
scalar region (`--cpp-scalar-regions`). Count, indexing, substring,
comparison and integer conversion use code units, matching C#. Supplementary
characters occupy surrogate pairs. JSON and host byte streams use UTF-8;
`StringFromUtf8` rejects malformed UTF-8, and `StringToUtf8` replaces unpaired
surrogates with U+FFFD when serializing, as the managed JSON boundary does.
`make_string_n` accepts an explicit UTF-8 byte length, preserving embedded NULs.
`Bytes.ToText` maps bytes to Latin-1 code units; it does not decode UTF-8.

This changes the native text ABI. Hosts must use `make_string_n` or explicit
UTF-8 conversion at byte boundaries, and use UTF-16 literals for native language
strings. JSON storage and byte-based number parsing retain their byte representation.

Generated CPU JSON readers distinguish missing members from explicit JSON values.
Missing members reset to their typed defaults; present members use their normal
converters, including rejection of null or multi-code-unit Character values.

CPU JSON definitions are emitted into bounded `plato_json*.cpp` translation units.
Hosts must compile and link every matching unit; `plato_json.cpp` is always present.
The writer preserves definition order and keeps each record converter pair intact.
Generic converters remain in the type header so instantiation can see them.

With `CppCpuOptions.BorrowLargeParameters`, CPU functions borrow closed record parameters whose actual native `sizeof` is at
least 256 bytes. Smaller records remain values; generic parameter positions retain
deduction-compatible signatures. Assignment targets remain owned parameters, and
return signatures stay by value; array views retain their region lifetime.
Borrowing is opt-in through the writer API and defaults to false. This changes native
function signatures; regenerate and rebuild callers together. C++ value captures
copy the referred-to record, so they cannot retain a reference to a caller temporary.

With `CppCpuOptions.BorrowArrayReads`, generated array reads use the internal
`array_at_readonly` helper. It returns a reference only for large values, valid
within the array region's lifetime. Generated value locals and returns still
copy; immediate borrowed arguments avoid the transient element copy. Public
`At` retains its value-returning contract, including the original lifetime of any string views.
The array-read flag is independent of parameter passing and defaults to false.
Both flags have native execution coverage in every combination; enabling them
requires workload evidence before promotion into a consumer default.
