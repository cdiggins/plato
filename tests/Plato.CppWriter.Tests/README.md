# Plato.CppWriter.Tests

Run the default C++ and CUDA compilation tests from the repository root.

```sh
dotnet test tests/Plato.CppWriter.Tests -c Release
```

Check the test log for skipped functions and ignored tests. The suite enables
inlining and checks the emitted subset. It neither executes generated functions
nor selects the [host CPU profile](../../writers/Plato.CppWriter/README.md#host-cpu).

| Test | What it gates |
|---|---|
| `Generated_Cpp_Compiles(Demo, StandardLibrary)` | `plato.hpp` compiles with `cl /TP /std:c++17 /W3` |
| `Generated_Cuda_Compiles(Demo, StandardLibrary)` | `plato.cu` compiles (see the two modes below) |
| `Dialects_Differ_Only_In_The_Preamble` | the code section of the two outputs is byte-identical |
| `Every_Emitted_Function_Has_A_Prototype` | one prototype per emitted function |

Sources are found by walking up from the test binaries to `demos/plato-src` and `legacy/stdlib-legacy`, so
the tests follow the repo rather than a configured path. Generated output goes to
`%TEMP%\plato-cpp-tests\<library>-<dialect>`.

## The two CUDA modes

`Toolchain.FindNvcc` decides, and the chosen mode is printed in the test output:

- **nvcc**, when the CUDA Toolkit is installed (`CUDA_PATH`, the standard toolkit directory, or
  `PATH`): the real compiler.
- **MSVC + shim**, otherwise: the `.cu` is compiled as host C++ against a test-only stand-in
  `cuda_runtime.h` that defines the `__host__` / `__device__` qualifiers away and supplies
  `float2/3/4` + `make_floatN`. This still gates everything the writer decides — types, overload
  resolution, name collisions, unresolved calls — but not CUDA-specific semantics.

The C++ compilation test skips when MSVC is missing. The CUDA compilation test
skips when neither nvcc nor MSVC is available.
