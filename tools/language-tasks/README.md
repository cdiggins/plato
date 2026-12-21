# First language task: place a sequence of points

Give the participant only the prompt below, the current documentation and the compiler.
Keep the checks and reference solution separate from their working directory. Use the same
time budget for repeated trials and record the compiler revision, available tools, model
or prior human experience, attempts, diagnostics, elapsed time and agent tokens. Once the
solution is visible in the repository this is an open exercise. Use unseen variations for
comparisons between assistants.

> Write a Plato library with a function
> `PlacePoints(points: Array<Point2D>, pose: Pose2D): Array<Point2D>`.
> Apply the caller's rigid motion to each point, preserving order and leaving the input
> unchanged. Handle an empty array. Use the foundation library. Explain how you found
> the operations and how you would check your answer.

## Check an answer

From the Plato root, set `$answer` to a directory containing just the submitted Plato source.
The default below runs the reference solution. Use a freshly built CLI.

```powershell
$answer = 'tools/language-tasks/solution'
$cli = 'src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll'
dotnet $cli run stdlib/foundation $answer tools/language-tasks/checks --laws --filter=PlacementChecks --differential
```

Require the order, caller-pose and empty-input laws to run and pass, with zero differences
between the interpreter and C#. A pass on the constant guard alone tells you nothing about
the submission. As a negative control, replace `p.Transform(map)` with `p` in a disposable
copy of the solution. Both nonempty examples should fail.

Compare answers on whether they reuse a transform or repeat coordinate arithmetic, whether
they compute the map once, and how much code is needed to express the transformation.
These examples cannot rule out hard-coded answers. Vary the pose and points independently.

## A separate check for the proof model

The guard law checks that an out-of-range access in the unselected branch of a constant
conditional leaves the selected result intact. Compare with `constant_cond_true` and
`constant_cond_false` in the [Lean model](../../docs/reference/formal/Core.lean).
The model has an abstract fault. It does not model this array implementation or floating
point. A passing test checks these two concrete executions only. The next proof step is
to relate typed conditionals and the fault behavior of the implementation to that model.
