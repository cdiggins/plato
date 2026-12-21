# Plato

Plato is a small, statically typed language for geometry and numerical libraries. A Plato
program defines data, pure functions and executable laws. You can evaluate those functions
in the interpreter or generate source code for a host application.

[Language tour](docs/reference/start/tour.md) · [Cookbook](docs/reference/cookbook/) ·
[Standard library](stdlib/README.md) · [Browser demos](https://cdiggins.github.io/plato/) ·
[Repository map](docs/repository-organization.md)

## Run your first law

Install Git and the .NET 8 SDK. Start in an empty workspace. The pinned
[Parakeet parser](https://github.com/ara3d/parakeet/blob/84be3f22/Parakeet.Parsers/Ara3D.Parakeet.Parsers.csproj)
references the Ara3D.Logging and Ara3D.Utils projects at a fixed relative path.
This layout supplies those projects without requiring Studio.

```sh
git clone https://github.com/ara3d/ara3d-sdk.git ara3d-sdk
git -C ara3d-sdk checkout --detach 98a90590b7f3b964c2a9bdbd01dba24ffe33fab0
git clone --recurse-submodules=parakeet https://github.com/cdiggins/plato.git submodules/Plato
cd submodules/Plato
```

For an existing Plato checkout, run `git submodule update --init parakeet` from its root
and check that `../../ara3d-sdk/src` contains both parser dependencies. Plato's own projects
restore `Ara3D.SDK.Core` from NuGet. You can run the following commands from the Plato root
without installing the documentation reader.

Run a single law from the [functions lesson](docs/reference/implementation/examples/tour/functions.plato).

```sh
dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation docs/reference/implementation/examples/tour --laws --filter=Law_ReferenceTourMemberForm
```

Look for `pass` beside `TourFunctions.Law_ReferenceTourMemberForm`. The foundation folder supplies the
primitive types and arithmetic operations used by the lesson. The filter selects which laws to run
after the input folders have been compiled together.

Now create a folder called `.temp/first-law` and save this code in `.temp/first-law/example.plato`.

```plato
library FirstLaw {
    DoubleValue(x: Integer): Integer => x * 2;
    Law_DoubleValue(): Boolean => DoubleValue(21) == 42;
}
```

From the same repository root, run the new example.

```sh
dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation .temp/first-law --laws --filter=Law_DoubleValue
```

Change `42` to `41` and rerun. The runner should print `fail` beside `FirstLaw.Law_DoubleValue`
and return a nonzero exit code. Restore `42` and rerun to see it pass. This law checks one
input. The [interpreter guide](docs/interpreter.md) explains how to test functions over
generated values and supplied examples.

## Writing geometry

The [point transformation recipe](docs/reference/cookbook/transform-points.md) applies a
rotation and a translation to a collection of points.

```plato
Move(points: Array<Point2D>): Array<Point2D> {
    var pose = new Pose2D(new Point2D(10.0, 5.0), new Rotation2D(90.0.Degrees));
    var map = pose.AffineTransform2D;
    return points.Map(p => p.Transform(map));
}
```

Here `90.0.Degrees` makes the angle unit explicit. The local `map` holds the transform used
for every point. The function returns the transformed points and leaves the input unchanged.
Follow the [complete program](docs/reference/implementation/examples/cookbook-transform-points/transform-points.plato)
to see how its laws check the coordinates with a numerical tolerance.

A `type` describes data, including alternatives such as a successful result or a failure.
A `library` groups functions. You can call a function on its first argument, so
`p.Transform(map)` means `Transform(p, map)`. An `interface` describes operations that a
generic algorithm can require. For the language rules, read [SEMANTICS](docs/SEMANTICS.md)
alongside [known differences in the implementation](docs/reference/implementation/discrepancies.md).

## What the compiler produces

C# is the primary target. The [generated foundation project](generated/README.md) combines
generated code with a [handwritten runtime](src/Plato.Intrinsics/). This command writes
to a scratch directory and creates it if needed.

```sh
dotnet run --project src/Plato.CLI -c Release -- stdlib/foundation --out=.temp/first-csharp --csharp-style=extensions
```

Check the output for `TIR bodies emitted` and inspect any `DEGRADED bodies` report. A degraded
body becomes a throwing stub, even when the process exits successfully. Generating files and
compiling them are separate checks. See the [agent guide](docs/plato-for-agents.md) for the
foundation build and the [optimizer guide](docs/csharp-optimizer-pipeline.md) for optional passes.

The TypeScript, Rust, GLSL and [C++/CUDA](writers/Plato.CppWriter/README.md) writers are experimental.
For C++ with dynamic arrays and builders, select `--cpp --profile=cpu64i32`. Default
`--cpp` shares CUDA's fixed-capacity containers. Check the target's supported subset before
porting a library. The [library map](docs/plato-library-map.md) distinguishes
the forward [standard library](stdlib/) from the older [legacy sources](legacy/stdlib-legacy/)
and the generated code maintained in the Ara 3D SDK.

## Compiler pipeline

The [CLI](src/Plato.CLI/Program.cs) dispatches `lint`, `run` and source generation.
The parser builds a [syntax tree](src/Plato.AST/). The [binder](src/Plato.Compiler/Symbols/)
resolves names. The [checker](src/Plato.Compiler/Checking/) normalizes expressions,
generates constraints and solves types and overloads. The
[elaborator](src/Plato.Compiler/Checking/Elaborator.cs) builds the typed intermediate
representation (TIR).

- The [interpreter](src/Plato.Interpreter/Evaluation/Interpreter.cs) evaluates typed functions on demand.
- The [monomorphizer](src/Plato.Compiler/Checking/Monomorphizer.cs) specializes typed code for
  concrete types. The [C# body writer](writers/Plato.CSharpWriter/TirCSharpBodyWriter.cs)
  renders the resulting TIR.
- The [compiled law runner](src/Plato.Laws/) builds C# in memory. Add `--differential` to a
  law command to compare the interpreter and compiled C# on the same cases.

## Demos

The multi-target geometry sample browsers are **[live on GitHub Pages](https://cdiggins.github.io/plato/)**
([TypeScript](https://cdiggins.github.io/plato/typescript/) ·
[Rust + WASM](https://cdiggins.github.io/plato/rust/)), deployed automatically
by [`.github/workflows/pages.yml`](.github/workflows/pages.yml).

The source lives in [`demos/`](demos/): one shared
[`geometry.plato`](demos/plato-src/geometry.plato), a TypeScript + Three.js
sample browser, and a Rust crate with a WebAssembly demo. To run them locally
(Node 20+ is the only requirement — the WASM module is checked in, so the Rust
demo doesn't even need a Rust toolchain):

```bat
:: TypeScript sample browser — http://localhost:5173
cd demos/typescript/geometry-samples
npm install
npm run dev

:: Rust + WASM sample browser — http://localhost:8873
cd demos/rust/geometry-samples
node web/serve.mjs
```

See [`demos/README.md`](demos/README.md) for tests, regeneration from Plato
source, and how to add a sample.

## Contributing

Start with [AGENTS.md](AGENTS.md) for repository rules, the
[agent guide](docs/plato-for-agents.md) for task-specific tools, and the
[backlog](tracker/BACKLOG.md) for open work. Changes to Parakeet belong in its own
repository. Plato records the parser revision through the submodule.

## Feedback

Always welcome, in any form. Find me on [LinkedIn](https://www.linkedin.com/in/cdiggins/) or at [cdiggins@gmail.com](mailto:cdiggins@gmail.com).
