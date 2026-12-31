# Plato — agent guide

Plato is a small, pure, statically typed language for geometry and numeric libraries. In the [Ara 3D studio](https://github.com/ara3d/studio) monorepo it lives at `submodules/Plato/`. Write algorithms once in `.plato` files; the compiler emits idiomatic libraries for multiple targets.

Read the [repository rules](../AGENTS.md) before editing. Run commands from the
Plato root, including when Plato is a submodule. The [first-law walkthrough](../README.md#run-your-first-law)
covers the .NET 8 SDK, Parakeet and its relative Ara3D SDK project references.

## Choose a task

| Task | Where to start |
|---|---|
| Write a function | Read the [functions lesson](reference/start/tour/functions.md) and its [executable source](reference/implementation/examples/tour/functions.plato). For a library change follow the [stdlib rules](../stdlib/AGENTS.md). |
| Find types and interfaces | Search the [shipping index](../stdlib/types-and-concepts.txt). Use [ContextExport](../src/Plato.ContextExport/README.md) for a smaller declaration set. Read the library source for behavior. |
| Find an overload | [Navigation](../src/Plato.Navigation/README.md) returns candidate definitions. Check the actual call in a small law with the required input tiers. |
| Check a law | See [commands](#commands-agents-use). Confirm that the intended law ran, then check the verdict. |
| Generate C# | Use the [foundation recipe](#c-the-live-recipe). Inspect the log and compile the generated project before relying on the output. |

## Language

Read [SEMANTICS](SEMANTICS.md) for the rules and [implementation discrepancies](reference/implementation/discrepancies.md)
for known limits. The following details affect everyday source edits.

- A `type` describes a product with named fields or a sum with alternative cases.
  [Generic sums](../tracker/decisions/2026-10-23-generic-sums-monomorphize-per-use.md)
  use `T` in a declaration and `$T` for a free variable in a function signature.
  For absence, follow [the standard library conventions](../stdlib/CONVENTIONS.md)
  and check whether your input program already supplies an appropriate type.
- A `library` groups pure functions. The first argument can be the receiver, so
  `a.Lerp(b, t)` calls `Lerp(a, b, t)`. Operators use well-known names such as `Add`.
- An `interface` describes operations on `Self` and can constrain a generic function.
  See [interface storage and constraints](reference/language/interfaces.md).
- In the forward library, only [primitive types](../stdlib/foundation/primitives.plato)
  may appear in [intrinsic signatures](plato-intrinsics-surface.md).
- Rebinding locals in a loop is allowed. Use `foreach (var x in xs)` for the elements of an
  array, `foreach (var i in n.Range)` to count from 0 to `n - 1`, and `while` to stop on a condition.
  Where each result depends only on its index, use `Map` or `MapRange` instead. Follow the [builder discipline](reference/language/state-and-builders.md)
  even where ownership checks are incomplete.

The [sum lesson](reference/implementation/examples/tour/sums.plato) uses this pattern.

```plato
type TourChoice<T> = TourSome(Value: T) | TourNone;

library TourSums {
    TourValueOr(c: TourChoice<$T>, fallback: $T): $T
        => match (c) { TourSome(value) => value; TourNone => fallback; };
}
```

## Source layout

Paths below are relative to this repo's root (also checked out as `submodules/Plato/` in studio).

Use `stdlib/` for the forward library. The older generation lives in
`legacy/stdlib-legacy/`. The Ara 3D SDK maintains its own generated copy.

In `stdlib/`, one file holds exactly one **kind** of declaration, with no cap on how many:
`<stem>.plato` = types, `<stem>.concepts.plato` = interface declarations (filename stem kept),
`<stem>.library.plato` = exactly one `library` block. Files sit directly in the tier folders
(`foundation`, `geometry`, `graphics`, `future`) described by [`stdlib/README.md`](../stdlib/README.md).

| Path | Purpose |
|------|---------|
| `stdlib/` | Forward stdlib vocabulary — types, interfaces, **and** library bodies. New *vocabulary* goes here. Read its [`README`](../stdlib/README.md), [`CONVENTIONS`](../stdlib/CONVENTIONS.md), [`STYLE_GUIDE`](../stdlib/STYLE_GUIDE.md), and [`LIBRARIES`](../stdlib/LIBRARIES.md) before editing. |
| `stdlib/tests/` | Forward law packet (`Law_*`) for `stdlib/`. Inside the folder, but **not a tier** — the library's gates name the tiers, so they never see it. |
| `legacy/stdlib-legacy/*.plato` | Shipping standard library. Writable; no longer a codegen source in this repo. |
| `demos/plato-src/geometry.plato` | Curated demo subset for TS/Rust browsers (not the full stdlib). |
| `src/Plato.CLI/` | Compiler entry point. |
| `src/Plato.ContextExport/` | Compact export of types + interfaces for agent context (`tools/export-types-context.bat`). |
| `stdlib/types-and-concepts.txt` | Generated index of every type + interface in the shipping `stdlib/` tiers (`future` excluded), one compressed declaration per line, every interface first and then every type, each group sorted by name. Regeneration is mandatory when `stdlib/` changes — see [`stdlib/AGENTS.md`](../stdlib/AGENTS.md). |
| `docs/types-and-concepts-context.txt` | Generated stdlib-legacy context (types + interfaces only); same regen script. |
| `writers/Plato.TypeScriptWriter/` | TypeScript backend (POC). |
| `writers/Plato.RustWriter/` | Rust backend (POC). |
| `writers/Plato.GlslWriter/` | GLSL ES 3.00 / WebGL2 backend (POC). |
| `writers/Plato.WgslWriter/` | WGSL / WebGPU backend. |
| `writers/Plato.CppWriter/` | Experimental C++17, CUDA and host CPU targets. |
| `src/Plato.FlatIr/`, `src/Plato.FlatIr.Lowering/` | A flat low-level representation below the optimizer passes, and the lowering to it. |
| `writers/Plato.LlvmWriter/` | Prototype: flat functions to native code through LLVM, with a cache of compiled functions. |
| `src/Plato.Intrinsics/` | The **live** handwritten C# runtime that discharges the intrinsic contract. |

---

## How codegen works

The [CLI](../src/Plato.CLI/Program.cs) separates lint, execution and generation.
The [checker](../src/Plato.Compiler/Checking/) resolves types and overloads.
The [interpreter](../src/Plato.Interpreter/Evaluation/Interpreter.cs) evaluates the
elaborated typed intermediate representation (TIR). The [C# body writer](../writers/Plato.CSharpWriter/TirCSharpBodyWriter.cs)
renders specialized TIR. The [compiled law backend](../src/Plato.Laws/) builds the
generated code in memory for execution.

```
stdlib/<tier>/*.plato  →  Plato.CLI  →  Plato.CSharpWriter     →  one .g.cs per type
                                     →  Plato.TypeScriptWriter →  plato.g.ts
                                     →  Plato.RustWriter       →  plato.rs
                                     →  Plato.GlslWriter       →  plato.glsl
                                     →  Plato.CppWriter        →  plato.hpp / plato.cu / CPU headers and sources
```

### C# (the live recipe)

- **Consumer:** [`generated/Plato.Generated.Foundation.Unoptimized`](../generated/README.md) — a
  buildable project whose `.g.cs` files are ordinary cached output. Not a golden: there is no
  byte-identity gate and staleness is acceptable. Regenerating is the only way to change it.
- **Command** (from this repo's root): `.\tools\regen-foundation.ps1` — clears stale `*.g.cs`, runs
  the recipe, then builds the result. `-WhatIf` previews the diff without writing; `-Test` adds the
  generated-project tests. The invocation it wraps:

```bat
dotnet run --project src\Plato.CLI -c Release -- ^
  stdlib\foundation generated\Plato.Generated.Foundation.Unoptimized ^
  --csharp-style=extensions
```

- **Output.** Generated types can be extended with `partial` declarations. The extension
  recipe groups extension methods by Plato library. Computed functions use methods,
  stored fields use field access, and the handwritten runtime retains some properties
  such as [`Number.Sqrt`](../src/Plato.Intrinsics/Number.cs). Check
  `PrimitiveSurfaceOverrides` in the [writer](../writers/Plato.CSharpWriter/CSharpWriter.cs).
- **Flags.** `--csharp-style=extensions` is the only accepted value (the default style went at C4).
  `--scalar=…` is a **hard error**: scalars are always wrapper structs
  ([decision](../tracker/decisions/2026-08-01-wrapper-scalars-are-the-only-representation.md)).
  Optional: `--optimize` (component unrolling), `--optimize-arrays`, `--inline`, `--fuse`, `--loops`,
  `--lower-scalars` (scalars as primitives inside bodies; signatures keep the wrappers), `--lean-inlining` (`AggressiveInlining` only on one-line forwarding members), `--static-abstract`, and the diagnostics-only `--dump-tir=<dir>` / `--inline-report`.
  See the [optimizer pipeline](csharp-optimizer-pipeline.md) for pass order and flag interactions.
  `--out=<folder>` frees every positional argument to be an input root, which is how several tiers
  are compiled as one program.
- [The library map](plato-library-map.md) explains which artifacts are owned by the SDK.
- **Intrinsics:** the runtime is `src/Plato.Intrinsics/`; it must supply every bodiless signature in
  `stdlib/foundation/intrinsics.library.plato` (gate: `IntrinsicObligationTests`).

### TypeScript (proof of concept)

- **Demo:** `demos/typescript/geometry-samples/` — browser samples via Three.js.
- **Command:**

```bat
dotnet run --project src\Plato.CLI -c Release -- ^
  <inputFolder> <outputFolder> --typescript
```

- **Output:** single module `plato.g.ts`. Primitives map to native `number`/`boolean`/`string` with prototype extensions for fluent calls: `(0.5).Turns().Cos()`. Concrete types become `export class`es.

### Rust (proof of concept)

- **Demo:** `demos/rust/geometry-samples/` — WASM browser demo; same algorithms as TS.
- **Command:**

```bat
dotnet run --project src\Plato.CLI -c Release -- ^
  <inputFolder> <outputFolder> --rust
```

- **Output:** single module `plato.rs`. Primitives get extension traits (`NumberExt` on `f64`, etc.). Structs are `Copy` with PascalCase API for parity with C#/TS.

### GLSL (proof of concept)

- **Demo:** `demos/glsl/` — WebGL2 shaders generated from Plato.
- **Command:**

```bat
dotnet run --project src\Plato.CLI -c Release -- ^
  <inputFolder> <outputFolder> --glsl
```

- **Output:** single `plato.glsl` (GLSL ES 3.00). Free functions only; `Number`→`float`; vectors→`vecN`. No lambdas, no dynamic arrays, no strings. Details: [`writers/Plato.GlslWriter/README.md`](../writers/Plato.GlslWriter/README.md).

### WGSL (experimental)

- **Demos:** `demos/webgpu-raytracer/` — a WebGPU path tracer, and `demos/webgpu-raymarcher/` — a ray marcher over distance fields. Both are generated as WGSL and TypeScript.
- **Command:** as for GLSL, with `--wgsl`.
- **Output:** `plato.wgsl` and `plato.layout.json`. `Array<T>` parameters are storage buffers. Details: [`writers/Plato.WgslWriter/README.md`](../writers/Plato.WgslWriter/README.md).

### C++ and CUDA (experimental)

Choose the [C++ runtime](../writers/Plato.CppWriter/README.md) explicitly.
Default `--cpp` and `--cuda` share float-based bodies and fixed-capacity arrays and strings.
Use `--cpp --profile=cpu64i32` for double precision, dynamic arrays and builders.
Add `--cpp-roots=MyFunction` to check for missing functions reachable from a CPU entry point.

The [C++ writer tests](../tests/Plato.CppWriter.Tests/README.md) compile default C++ and
CUDA output. Check [CPU runtime behavior](../writers/Plato.CppWriter/README.md#verification)
separately and run a native test of your generated library.

The [browser demos](../demos/README.md) use curated sources. Test the chosen target
with your own types and operations before relying on its output. Inspect both diagnostics
and omitted declarations when the target supports only a subset of Plato.

---

## Commands agents use

From the Plato root, run the tour's generic sum laws. Expect passes for
`Law_ReferenceTourSomeCase` and `Law_ReferenceTourNoneCase`. Add `--differential` to
compare the interpreter and generated C# on the selected cases. The local CLI supports
`run`, `lint` and generation. The `verify` command mentioned in the
[interpreter design](interpreter.md) belongs to a separate consumer.

```powershell
dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation docs/reference/implementation/examples/tour --laws --filter=Law_ReferenceTourSomeCase,Law_ReferenceTourNoneCase
```

For lint, name each tier explicitly. It reads the top level of each input folder.
Strict mode fails on errors. The summary separates warnings and informational findings.

```powershell
dotnet run --project src/Plato.CLI -c Release -- lint stdlib/foundation stdlib/geometry stdlib/graphics --strict
```

Run these PowerShell commands from the same directory as needed.

```powershell
# Check lint, the type checker ratchet and index freshness.
.\tools\check-stdlib-fast.ps1

# Regenerate and compile the foundation project. Use -WhatIf for a preview.
.\tools\regen-foundation.ps1

# Regenerate declaration indexes after changes covered by stdlib/AGENTS.md.
.\tools\export-types-context.bat
```

The separate Studio checkout hosts `check-all.ps1` and `regen-forward-conformance.ps1`.
See the [repository commands](../AGENTS.md#commands) for their working directory.

**Exit codes.** Generate mode returns 1 on a parse failure, an unresolvable input folder, an
incomplete compilation, a type error or a malformed `match` (named with its file and line; `--allow-type-errors` continues), or a
retired flag (`--scalar=`, `--csharp-style` other than `extensions`).
It still returns **0** when individual bodies fail to lower: those are emitted as throwing stubs and
logged as `DEGRADED bodies` on the console. Read that line — a green exit is not a clean library.

---

## Rules when editing Plato

1. **Nothing in this repo is frozen.** `legacy/stdlib-legacy/` is writable (2026-07-09), and
   `generated/` is ordinary cached output — the golden diff-gate and the V1 runtime freeze were
   retired 2026-07-30 / 2026-07-31. The pre-refactor snapshot and the legacy law packet were
   deleted; recover them from git history if you need them.
2. **Do not hand-edit any `.g.cs`** — a change comes from rerunning the recipe. That includes
   `ara3d-sdk/src/Plato.Generated/`, which is owned by the `ara3d-sdk` repo and is not regenerated
   from here at all.
3. **Known bugs are being fixed**, tracked in
   `tests/conformance/Plato.ForwardConformanceTests/KnownFailures.json` — fixing a bug means
   removing its entry in the same change; see [`docs/reports/plato-library-review.md`](reports/plato-library-review.md).
4. **Do not touch** `parakeet/` (nested submodule).
5. Prefer `+`/`*`/`-`/`/` for ordinary arithmetic in library bodies; keep named
   `Add`/`Multiply`/… at definition sites — see [`stdlib/STYLE_GUIDE.md`](../stdlib/STYLE_GUIDE.md)
   (Arithmetic spelling).
6. **Write short bodies**: the rules are in [`plato-style.md`](plato-style.md). `plato_check` fails when
   text you changed breaks one the simplifier can fix, and `plato_simplify` fixes it.

---

## Further reading

| Doc | Contents |
|-----|----------|
| [`SEMANTICS.md`](SEMANTICS.md) | **Normative language semantics** — construct meaning, resolution, coercions, non-features |
| [`../README.md`](../README.md) | Standalone setup, runnable examples and demos |
| [`../AGENTS.md`](../AGENTS.md) | Repo layout, hard rules, mission protocol |
| [`archive/plato-roadmap.md`](archive/plato-roadmap.md) | Compiler and library roadmap (historical) |
| [`reports/plato-library-review.md`](reports/plato-library-review.md) | Verified stdlib bug catalog |
| [`../tracker/BACKLOG.md`](../tracker/BACKLOG.md) | Open Plato work items |
| [`../writers/Plato.TypeScriptWriter/README.md`](../writers/Plato.TypeScriptWriter/README.md) | TS output model |
| [`../writers/Plato.RustWriter/README.md`](../writers/Plato.RustWriter/README.md) | Rust output model |
| [`../writers/Plato.GlslWriter/README.md`](../writers/Plato.GlslWriter/README.md) | GLSL output model |
| [`../writers/Plato.CppWriter/README.md`](../writers/Plato.CppWriter/README.md) | C++ / CUDA output model |
