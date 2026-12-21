# Generate STEP operations from Plato

[step.plato](step.plato) supplies a record delimiter scanner and an oriented
area predicate. Both run on ordinary C++ and CUDA through the same
[batch writer](../../writers/Plato.CppWriter/README.md#batch-execution-from-plato).
No application kernel or launcher is needed. The demonstration imports the
primitive declarations from [the demo library](../../demos/plato-src/geometry.plato).

Build the Release CLI and run these commands from the repository root on
Windows with the CUDA toolkit and MSVC installed.

```powershell
powershell tools/dotnet-build-record.ps1 -Project src/Plato.CLI/Plato.CLI.csproj -TargetName step-cli
.\experiments\step-batch\build.cmd
python -B experiments/step-batch/test.py
python -B experiments/step-batch/test.py --corpus ../plato-brep/data/ublox-benchmark
```

The build script accepts `DOTNET_HOST_PATH`, `VCVARS64` and `CUDA_ARCH`.
Generated translation units and libraries stay in `.temp/step-batch`.
The test calls the generated host functions directly. It checks the sign
and magnitude of twice the area on integer coordinates represented exactly
by floats. It compares every delimiter flag against an independent lexer.

## How the scan works

Each byte defines a transition for every possible starting lexical state.
A slash can begin a comment, and an asterisk inside a comment can end it
when followed by a slash. Quoted and binary fields protect semicolons.
Two adjacent apostrophes toggle the string state twice. A delimiter is
a distinct output state that behaves like text on the next byte.

`StepCompose(a,b)` applies the left span first and the right span second.
Function composition is associative, so the GPU can regroup consecutive
spans without changing the lexical result. `StepEnd` reads the text entry
from every inclusive prefix. The byte input and delimiter output each
cross the device boundary once. Intermediate states stay on the device.

This stage marks semicolons across the complete file. It does not validate
Part 21 syntax, decode entities, resolve references or create a mesh. The
orientation calculation uses the default writer's single precision. It is
not a robust exact predicate for near-collinear input. The separate
[handwritten prototype](../step-cuda/README.md) is a comparison point
and has no build dependency here.
