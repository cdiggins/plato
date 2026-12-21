# An integer compiler written in Plato

[Factorial](integration/factorial.plato) builds a named program, binds it and checks its
result against an ordinary Plato function. A separate entry point emits standalone C++17.
The [parser experiment](../../docs/design/plato-parser.md) can supply the named program
later. This experiment leaves the shipping CLI unchanged.

## Run the example

Build the Release CLI following the [repository setup](../../README.md#run-your-first-law).
Run from the repo root with Python and a C++17 compiler. For MSVC use a developer
shell that has the Windows SDK on its include and library paths. Otherwise the
script looks for `c++`.

```sh
python experiments/plato-core/check.py
python experiments/plato-core/check.py --native-host
```

The first command compares the existing interpreter and generated C# on each
law. It extracts the C++ text returned by `CoreFactorialCpp` from the CLI,
compiles it with [a test main](integration/check.cpp) and checks the entry
point, base cases, recursion and signed overflow. This small fixture uses
the CLI's quoted string display and assumes the emitted text contains no quotes.

The optional native host also builds the binder, interpreter and emitter with
the existing CPU writer. It runs the integration law and checks that both
hosts emit the same source after newline normalization. Pass `--cli PATH` to
use a separate Release build of the matching compiler.

## Module boundaries

Each stage can run with `stdlib/foundation`, [ir](ir/core.plato) and its own
tests. Only the integration fixture imports all stages together.

| Folder | Input and result | Responsibility |
|---|---|---|
| [bind](bind/binding.library.plato) | `CoreSource` to `Result<CoreProgram, CoreDiagnostic>` | Collect declarations before resolving calls. Check names, arity, roots and child positions. |
| [eval](eval/evaluation.library.plato) | Validated program, entry, argument and call depth to an integer or error | Evaluate the selected branch and report missing entries or exhausted depth. |
| [cpp](cpp/core-cpp.library.plato) | Validated program to C++ source | Emit prototypes and local lambdas. Derive names from numeric IDs. |

For example, exercise just the binder with this command.

```sh
dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation experiments/plato-core/ir experiments/plato-core/bind experiments/plato-core/bind/tests --laws --filter=Law_CoreBind --differential
```

## Connecting a parser

Lower the supported syntax into [named declarations](bind/source.plato). Keep a
parallel span table keyed by declaration and node position for diagnostics.
A diagnostic at node `-1` applies to the declaration. An empty parameter name
means no argument. The binder uses case-sensitive linear lookup for small programs.
It returns the first problem, including in unreachable nodes.

The signed 32-bit subset supports literals, a single parameter, subtraction,
multiplication, calls and a conditional with an embedded less-than-or-equal test.
Reject other syntax and out-of-range literals in the adapter. Every expression
has integer type by construction. General type inference and overloading remain
outside this subset.

Function IDs follow declaration order. Child expressions precede parents in
each function's local table. Both consumers rely on these invariants. Both
recompute shared expressions on demand. The evaluator counts the entry against
the call budget. Native code uses the host stack without that budget. Use
small trusted examples, since neither execution path limits total work or
expression nesting.
