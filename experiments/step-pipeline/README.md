# Generating STEP conversion from Plato

[plato-612](../../tracker/issues/plato-612.md) uses one Plato program for a
serial C++ control and a CUDA device pipeline. The application contains no
handwritten kernels. [The writer](../../writers/Plato.CppWriter/CppWriter.Segments.cs)
generates the runtime, host entry point and stage launches. Python supplies
bytes and output storage, times are collected inside the generated entry point,
and NumPy inspects the downloaded mesh. No intermediate table crosses to the CPU.

## Build and measure

Use the [native build prerequisites](../step-cuda/README.md), Python with NumPy,
MSVC and CUDA. Build the Release CLI and native reference first. From the repo root:

```powershell
$env:PYTHON_EXE = (Get-Command python).Source
.\experiments\step-pipeline\build.cmd
python -B experiments/step-pipeline/test.py
python -B experiments/step-cuda/corpus.py native
python -B experiments/step-pipeline/benchmark.py cpu
python -B experiments/step-pipeline/benchmark.py gpu
Copy-Item .temp/step-cuda/native-corpus.json .temp/step-pipeline
python -B experiments/step-pipeline/compare.py .temp/step-pipeline
```

The build accepts CUDA_ARCH and VCVARS64 overrides. It assembles the primitive
declarations, [lexer](../step-batch/step.plato) and local Plato files under
`.temp/step-pipeline/in`. Use a clean input directory if renaming a source.
The driver defaults to the sibling plato-brep checkout. Pass the same
`--root` to each measurement command when relocating the corpus. The comparison
checks hashes against the archived run and writes comparison.csv.

## Writer contract

Use `--segments` with `--cpp` or `--cuda`. The ordered list of concrete function
names in [build.cmd](build.cmd) defines the data flow. The profile uses
double precision, signed 32-bit indices, single-owner builders and immutable
array views. It supports this concrete subset of the language. It does not
translate arbitrary C++ runtime functions or support general heap objects.

* Lift, combine and boundary form an ordered, associative prefix scan. A second
  prefix sum compacts delimiter offsets. Decode receives each span after the
  preceding delimiter and before the current one. Only terminated spans enter
  the decoder. This experiment assumes a STEP exchange file and skips headers
  and metadata. It does not validate the exchange envelope.
* Decode returns a record with integer Id and Error. Zero is reserved for
  absence. A unique claim publishes each positive ID into a sparse table.
  Scale reads that table once. Resolve reads the complete table and writes
  another, allowing forward references and independent unit conversion.
* Transform maps populated rows to patches with integer Error using a numeric
  tolerance. Plan produces a variable-length job array. Assemble reads the
  resolved table and patches for each job and returns Points, Indices and
  Error. Rebase adjusts each local index record by the reserved output offset.
  Parts may arrive in any order. Scale and plan each run on one worker, and
  each job builds its own index serially.
* A call to `plato_run` owns its scratch arena until download. The generated
  library serializes calls. Scratch allocation and output reservations are
  bounded. A nonzero return invalidates the whole mesh. Positive errors
  identify syntax, capacity, duplicate IDs, references, unsupported inputs,
  topology or geometry in that order. Negative results indicate runtime or
  argument failure. The first failing worker wins, so error details can vary.
  An unreferenced face that fails transformation can reject a file.

## Scope

[Decode](decode.plato) and [resolve](resolve.plato) handle the entity subset
in [types.plato](types.plato) and metre or millimetre length units.
[Edges](edges.plato) use canonical orientation, exact topological endpoints
and [spline evaluation](spline.plato). [Trimming](trim.plato) works in local
[charts](charts.plato) with special [bands](bands.plato), hole bridging,
ear clipping and surface refinement. [Assembly](assembly.plato) traverses
representation links and placements. [Indexing](index.plato) welds equal
positions within a placed shell. Unsupported surfaces, excessive degree or
subdivision, placement depth and scratch exhaustion can reject a model.
A successful call only provides candidate geometry. Check the resulting mesh
before use, especially closed-shell edge pairing, local surface error and
assembly placement. See the [measurements](../../docs/reports/step-pipeline-2026-12-21.md).
