# Plato.CppWriter.Tests

Run the C++, CUDA and host CPU tests from the repository root.

```sh
dotnet test tests/Plato.CppWriter.Tests -c Release
```

Check the test log for skipped functions and ignored tests. The following tests
check default C++ and CUDA output with inlining. Separate [host CPU](../../writers/Plato.CppWriter/README.md#host-cpu)
tests compile generated translation units and execute native programs.

| Test | What it gates |
|---|---|
| `Generated_Cpp_Compiles(Demo, StandardLibrary)` | `plato.hpp` compiles with `cl /TP /std:c++17 /W3` |
| `Generated_Cuda_Compiles(Demo, StandardLibrary)` | `plato.cu` compiles (see the two modes below) |
| `Dialects_Differ_Only_In_The_Preamble` | the code section of the two outputs is byte-identical |
| `Every_Emitted_Function_Has_A_Prototype` | one prototype per emitted function |

Sources are found by walking up from the test binaries to `demos/plato-src` and `legacy/stdlib-legacy`, so
the tests follow the repo rather than a configured path. Generated output goes to
`%TEMP%\plato-cpp-tests\<library>-<dialect>`.

`WholeLibraryTests` writes the foundation, geometry and graphics folders of `stdlib` as host CPU C++ and compiles every
file with MSVC. It is the only test that holds all of the library, so it finds a type or function that no smaller test uses.
It runs nothing.

## The two CUDA modes

`Toolchain.FindNvcc` decides, and the chosen mode is printed in the test output:

- **nvcc**, when the CUDA Toolkit is installed (`CUDA_PATH`, the standard toolkit directory, or
  `PATH`): the real compiler.
- **MSVC + shim**, otherwise: the `.cu` is compiled as host C++ against a test-only stand-in
  `cuda_runtime.h` that defines the `__host__` / `__device__` qualifiers away and supplies
  vector types and constructors. This checks host compilation only. CUDA-specific semantics require nvcc.

The C++ compilation test skips when MSVC is missing. The CUDA compilation test
skips when neither nvcc nor MSVC is available.

## Selecting the native toolchain

Set `PLATO_VCVARS` to the full path of the intended `vcvars64.bat` when several
Visual Studio installations exist. An invalid override fails explicitly. Without
an override, the tests discover Visual Studio as before. Use the same installation
as the downstream native mesher gate when comparing results. MSVC runs with a
short child-process PATH so vcvars can discover the Windows SDK even when the
parent PATH exceeds cmd's line limit; the parent environment is unchanged.

`PrimitiveSignatureTests` generates the forward foundation's integer conversions
and compiles the resulting translation units. This catches collisions between
runtime-provided conversions and emitted Plato bodies; it does not certify runtime
values or the full BREP corpus.

`StringBorrowingTests` checks the const-reference function signature and runs calls
with stored and temporary strings under each literal policy (`make_string_n`,
`PLATO_STR`, the pool). A String is an immutable view, so a saved result is not
changed when the caller's variable is given another String; a constant that views
a literal outlives an arena reset; and a call that returns a String is not wrapped
in a scalar region. `StringLiteralTests` builds `StringLiteralCheck.cpp`, the
native check of the view itself (trivially copyable, contents-based comparison and
hashing, constants across resets and threads), with and without the arena fast
path. This does not validate the full BREP corpus.
