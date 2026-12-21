# Language exercises for people and coding agents

Give the participant only the chosen prompt below, the current documentation and the compiler.
Keep the checks and reference solution separate from their working directory. Use the same
time budget for repeated trials and record the compiler revision, available tools, model
or prior human experience, attempts, diagnostics, elapsed time and agent tokens. Once the
solution is visible in the repository this is an open exercise. Use unseen variations for
comparisons between assistants.

## Placement

> Write a Plato library with a function
> `PlacePoints(points: Array<Point2D>, pose: Pose2D): Array<Point2D>`.
> Apply the caller's rigid motion to each point, preserving order and leaving the input
> unchanged. Handle an empty array. Use the foundation library. Explain how you found
> the operations and how you would check your answer.

Check order, a different caller-supplied pose and empty input. Compare answers on whether
they reuse a transform, compute the map once and avoid repeating coordinate arithmetic.
Vary the points and the pose independently in follow-up questions.

## Lookup

> Implement `ElementOr(xs: Array<$T>, index: Integer, fallback: $T): $T` in a Plato
> library. Return the indexed element for valid zero-based indices and the supplied
> fallback otherwise, including on an empty input. Use one generic function that
> works for integers and points. Explain when it is safe to index the array.

The [reference implementation](lookup/solution/lookup.plato) guards the access with
a conditional. The [checks](lookup/checks/lookup.laws.plato) exercise both boundaries,
absent values, and an instantiation at a product type. Inspect the submitted signature
to check for a single generic implementation. Concrete overloads could pass these examples.

## Run and collect evidence

Use Python 3.10 or later and a [built CLI](../../README.md#run-your-first-law).
From the Plato root, each of these runs the reference solution for one exercise.

```powershell
python tools/language-tasks/run.py placement
python tools/language-tasks/run.py lookup
```

For a participant, put only their top-level Plato source files in a separate folder.
Supply the CLI and foundation from the same revision. These are local evaluation tools.
Use a separate sandbox for untrusted submissions.

```powershell
$cli = 'src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll'
$answer = 'tools/language-tasks/solution'
python tools/language-tasks/run.py placement --answer $answer --cli $cli --foundation stdlib/foundation --timeout 120
```

Each run writes one JSON object to stdout. Capture its exit code before processing
another task. Exit 0 means the CLI succeeded, the differential report recorded zero
mismatches, and every expected law passed exactly once with no extra rows. Exit 1
indicates a task failure or incomplete evidence. Invalid arguments produce a usage
message and exit 2. A successful constant guard alone cannot pass the placement task.

- `schema` versions the output. `task`, `answer`, `foundation`, `cli`, `cli_sha256`,
  `backend` and `profile` identify inputs. Keep revision identifiers separately.
  The DLL hash does not identify its entire dependency graph.
- `passed` is the overall result. Compare `expected` with `laws` for missing names,
  statuses, details and per-law elapsed milliseconds from the CLI report.
- `elapsed_ms` measures the whole attempt, including process startup, compilation and
  report handling. This is feedback latency. Use a separate benchmark for kernel speed.
- `diagnostics` contains validation and process errors. `exit_code` is the CLI's exit
  status or null if unavailable. `stdout` and `stderr` preserve compiler messages,
  including diagnostics emitted before a law report exists.

## Test the evaluator

`python -B tools/language-tasks/test_run.py -v` tests incomplete or misleading reports,
timeouts and nonzero exits. Set the following variables to also run two intentionally
incorrect programs in temporary directories. The placement example ignores the pose,
so both nonempty cases should fail. The lookup example excludes index zero, so the
in-range law should fail. The tests require all remaining laws to pass.

```powershell
$env:PLATO_TASK_CLI = 'src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll'
$env:PLATO_TASK_FOUNDATION = 'stdlib/foundation'
python -B tools/language-tasks/test_run.py -v
```

## A separate check for the proof model

Run [check_guards.py](check_guards.py) with the release in
[lean-toolchain](../../docs/reference/formal/lean-toolchain). Use `--lean` to select an
installed checker and `--cli` and `--foundation` to choose a matching compiler and library.

```powershell
python -B tools/language-tasks/check_guards.py
```

The script generates integer and Boolean conditionals with constant guards. Lean checks
each expression's type and its value before and after folding. The interpreter and generated
C# evaluate the corresponding Plato expressions and their proposed replacements. The check
also requires both engines to reject a deliberately wrong replacement by returning false.
An empty report or a compiler crash fails the check.

The guard law checks that an out-of-range access in the unselected branch of a constant
conditional leaves the selected result intact. Compare with `constant_cond_true` and
`constant_cond_false` in the [Lean model](../../docs/reference/formal/Core.lean).
The model has an abstract fault. It does not model this array implementation or floating
point. A passing test checks these two concrete executions only. The next proof step is
to relate typed conditionals and the fault behavior of the implementation to that model.
