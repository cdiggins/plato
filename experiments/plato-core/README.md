# A small Plato-to-C++ compiler written in Plato

The [file compiler](pipeline/main.cpp) reads UTF-8 source files, calls the Plato
[compiler pipeline](pipeline/compile.library.plato) and writes C++17
to standard output. The existing CLI builds this experiment. The [sample
library](examples/factorial.plato) exercises forward calls, recursion, arithmetic
precedence, overloads and nested loops. The [readings example](examples/aggregates.plato)
passes a record, an integer array and Unicode text through functions.
The [edges example](examples/edges.plato) scores an array of links and reads
coordinates from nested points.
The [text example](examples/text.plato) indexes and rebuilds strings by code unit.
The [lookup example](examples/choices.plato) matches an optional result and
protects an array read with a case distinction.
The [generic example](examples/generic.plato) forwards records, sums and
arrays through the same functions.
The [element example](examples/elements.plato) selects the last element
of an array and supplies a fallback for an empty input.
The [builder example](examples/builders.plato) appends squares to a list
and uses a fixed-size buffer to reverse the frozen array.
The [guard example](examples/guards.plato) checks bounds before indexing.
The [search example](examples/search.plato) returns as soon as a loop finds a match.

## Run the example

Build the Release CLI following the [repository setup](../../README.md#run-your-first-law).
Run from the repo root with Python and a C++17 compiler. For MSVC use a developer
shell that has the Windows SDK on its include and library paths. Otherwise the
script looks for `c++`.

```sh
python experiments/plato-core/check.py
python experiments/plato-core/check.py --native-host
python experiments/plato-core/check.py --save-compiler corec.exe
./corec.exe experiments/plato-core/examples/factorial.plato
./corec.exe experiments/plato-core/examples/aggregates.plato
```

The first command compares the existing interpreter and generated C# on each
law. It extracts the C++ text returned by `CoreFactorialCpp` from the CLI,
compiles it with [a test main](integration/check.cpp) and checks the entry
point, base cases, recursion and signed overflow. This small fixture uses
the CLI's quoted string display and assumes the emitted text contains no quotes.

The optional native check builds the compiler with the existing CPU writer.
It passes the example files through the new executable, compiles their results with
the [native callers](integration/), and checks diagnostics after a UTF-8
comment. It compiles the scanner's `PairedMark` predicate and the parser's
`BindingPower` function in isolation
and the [ASCII library](../../stdlib/foundation/ascii.library.plato)
with a separate integer specialization of `Between`. It also checks that the native and interpreted emitters produce the
same source for the [hand-built fixture](integration/factorial.plato) after
newline normalization. Use `--save-compiler PATH` to run these checks and
retain the executable. Pass `--cli PATH` to use a separate matching CLI build.

## Compile the complete tokenizer and parser

The opt-in structured emitter uses the postorder syntax tree to generate
native C++ records, overloads and scoped statements. It targets trusted
source libraries. Its Plato checks cover [value constraints](structured/value-checks.library.plato),
[call arguments and bounds](structured/call-checks.library.plato), and
[simple call results](structured/declared-result.library.plato). The result
checker follows argument bindings through named calls and array elements.
It defers a result when the arguments do not determine a concrete type or
when candidate results disagree. C++ still checks the emitted program.
The structured path does not run the core binder or evaluator.
Use the default mode for checked core programs.

Run from the repo root in a C++17 developer shell. The bundle contains
the rebuilt compiler, the independent parser, its generated source and
the runtime header. The script uses the .exe suffix on all platforms.

```sh
python experiments/plato-core/check.py --bundle .temp/parser
./.temp/parser/parser.exe experiments/plato-parser/parser.library.plato
./.temp/parser/rebuilt.exe experiments/plato-core/examples/search.plato
```

Place the bundle's standalone `boot.hpp` beside the generated file or
add the [runtime source directory](structured/runtime/) to the C++ include
path. The bundle combines the scalar, text and byte modules in one header.
Include the generated file in a
caller and use `p_ScanSource`, `p_ParseSource` or `p_ParseFormula` with
the original UTF-8 bytes in a `std::string`. The [comparison test](integration/parser-check.cpp)
checks tokens, nodes, diagnostic messages and byte ranges against the
same Plato sources compiled with the existing CPU writer.

The [standalone parser](structured/runner/main.cpp) takes a file path.
Add `--formula` before the path to parse an expression. It prints JSON
with `tokens`, `nodes` and `problems`. It exits with 0 for success, 1 for
syntax problems and 2 for usage or I/O errors.

The existing CLI builds a seed compiler. The seed emits the parser from
the [source list](check.py) with `--structured`. The rebuilt compiler
uses that generated parser in both modes. A [tree adapter](structured/bridge/tree.hpp)
passes the parsed data to the same Plato emitters without parsing twice.
The check requires byte-identical C++ when rebuilding the parser from
the same inputs. It then compiles and runs the original [parser laws](../plato-parser/parser.laws.plato)
with the rebuilt compiler and compares both parsers on the shipping
standard library. The rebuilt host then emits [the compiler itself](check.py). Compiling that
source produces `bootstrap.exe`, which links only the structured runtime
and the file driver. The check requires this executable to reproduce its
own source, the parser and a diagnostic in a second input file byte for
byte. The checked compiler and the initial seed still require the CLI.

Use `bootstrap.exe --closed file.plato [more.plato ...]` when the inputs
include all callable declarations. This also checks direct calls,
member reads and nested names in expression bodies, initializers,
conditions and returns. Name lookup respects the scope of locals,
loop variables, lambda parameters and match bindings. The native
diagnostics omit build-specific CLR stack frames. Use `--structured` for
fragments that depend on external functions.

The native file drivers ask the [Plato module reader](structured/module.library.plato)
to identify a header at the start of each document. They replace the header
with spaces, preserving line breaks and byte offsets before parsing the
merged program. Malformed headers remain in the input for diagnostic
recovery. This matches ordinary compilation. Optional checks on module
visibility and dependencies are separate.

Use `bootstrap.exe --check file.plato [more.plato ...]` for a closed
program that supplies external method signatures without bodies. The
checker resolves calls against those signatures and enforces builder
ownership. Success prints nothing. Both emission modes still require
bodies or recognized runtime operations.

With PowerShell 7 and a Release build of the shipping CLI, run
`python experiments/plato-core/semantic-matrix.py .temp/parser/bootstrap.exe --out .temp/checker`.
The runner extracts Plato programs from the named argument, case construction
and lambda parameter NUnit suites using Roslyn. Add `--all` for the wider
comparison, including the bare receiver that throws in the shipping CLI
([compiler-530](../../tracker/issues/compiler-530.md)). A reference exception
fails the comparison. Use `--suite` to select a fixture class.
The stored-interface tests also include an expectation from a checker
that the shipping CLI does not invoke. The matrix reports this as a
reference disagreement even when the two commands agree.
The runner checks each program with both compilers, compares diagnostic lines
in order except the CLI summary and CLR symbol resolution stack frames,
and saves the source and both output streams per case. This checks acceptance
and diagnostics only. It does not compare the typed IR or emitted code.

Run `python experiments/plato-core/malformed-matrix.py .temp/parser/bootstrap.exe`
to compare parser recovery on incomplete declarations, expressions and blocks.
The [parser comparison](malformed-matrix.py) runs the shipping CLI on the
whole folder, then checks native batches in the same file order. Both
processes must exit with status 1. The comparison includes the entire
diagnostic stream, including secondary errors, source previews and line
endings. Use `--out` to choose where to keep the inputs and both reports.

The [integration check](check.py) compares diagnostics from the rebuilt
compiler with the shipping CLI on [invalid programs](integration/diagnostics).
Each fixture starts with the expected diagnostic code in its filename.
The check compares every diagnostic line in order, including source locations,
and rejects output on failure. It also compiles the [reference examples](../../docs/reference/implementation/examples)
that use the standalone prelude and runs their parameterless laws natively.

To check every reference group against its declared inputs, run
`python experiments/plato-core/reference.py .temp/parser` in the developer
shell. Add `--group tour` to select a group. The [runner](reference.py)
uses the reference suite's input resolver, checks each group as a closed
program, compiles the generated C++ and executes its parameterless
`Law_Reference` functions. A failure in any group fails the command.
The ray–triangle laws compile with the full foundation and geometry inputs
under strict ownership checking. Convex hull projections share frozen indices.
Vertex welding reads its mutable parent buffer directly inside a loop.

## Rebuild without the seed

Use a bundle made by the commands above. Run this from the repository root
in a C++17 developer shell. The script uses the same ordered input list
and compiler flags as the integration check. The first generation uses
the header shipped with the input compiler. The next uses the current
runtime. The script publishes a new bundle in the `next` subdirectory
only after an executable built with that runtime reproduces its input.

```sh
python experiments/plato-core/rebuild.py .temp/parser
```

## Compare the cpu64i32 files with the shipping writer

From a C++17 developer shell, use an existing bootstrap bundle. The first
command builds the [Plato CPU writer](cpu/) and checks every filename and
byte against the Release CLI. It also compiles and executes the emitted
projections. The second writes to a new or empty directory.

```sh
python experiments/plato-core/cpu.py .temp/parser
python experiments/plato-core/cpu.py .temp/parser experiments/plato-core/integration/cpu/pair/pair.plato --out .temp/pair
```

For a focused comparison, add `--fixture early-return --fixture modules`
to the first command. Fixture names are directories under
[integration/cpu](integration/cpu/). The differential laws, rejection
checks and diagnostic comparisons still run.

The CPU writer runs closed-program name resolution and the standalone
declaration checker before specialization. These include builder ownership,
call selection, match and method body checks. It refuses to publish files when these checks
fail or when it cannot lower a body. On rejection the command reruns
the declaration checker with the original input paths for file-relative
diagnostics. Programs accepted by that compiler can still use unsupported
CPU features. They receive a generic rejection. The writer supports nested
products and field projection chains over Integer, Number, Boolean,
Character and String. Product constructors accept positional arguments,
named arguments and nested values with or without `new`.
[Tuple expressions](integration/cpu/tuples/methods.plato) can initialize
records at return and argument sites when the compilation declares the
corresponding `TupleN`. A conditional that needs a generated conversion
function still falls outside this path.
An ordinary record can implement [multiple interfaces](integration/cpu/multiple-interfaces/methods.plato)
with unary scalar requirements. The writer specializes calls per concrete
receiver and emits one getter for a field shared by several interfaces.
For [generic interfaces](integration/cpu/closed-interfaces/methods.plato),
the concrete receiver supplies type arguments, including nested records.
If implementations differ only in an inner argument and the shipping
writer emits an invalid specialization, the bootstrap refuses the program
([compiler-734](../../tracker/issues/compiler-734.md)).
Generic records can store scalar values, ordinary products and
[nested generic products](integration/cpu/generic-deep-fields/methods.plato).
Closed uses share one template definition. The checker substitutes the
enclosing record's type arguments into each field, resolves inner types
first and indexes each distinct layout. This also covers a layout needed
only by a field, even when no function names that layout directly.
Generic methods can infer variables from arguments inside
[record applications](integration/cpu/applied-functions/methods.plato).
Repeated occurrences must agree. Closed sums support qualified construction,
[string payloads](integration/cpu/tagged-strings/methods.plato) and
[arithmetic in match arms](integration/cpu/tagged-math/methods.plato).
Each arm has its own scope for names bound to payload fields.
[Computed subjects](cpu/match-subjects.library.plato) are evaluated once.
The [return writer](cpu/lazy-match.library.plato) keeps conditional
evaluation inside the selected branch. The writer can also pass
[callbacks](integration/cpu/callbacks/methods.plato) and capture outer
values in [expression lambdas](integration/cpu/closures/methods.plato).
If a callback result type cannot be deduced by C++, the writer supplies
[explicit template arguments](integration/cpu/explicit-callbacks/methods.plato).
The shipping backend omits them for a generic record receiver, producing
invalid C++ in [compiler-731](../../tracker/issues/compiler-731.md).
Scalar bodies support parameters, simple numeric and
Boolean literals, conditionals and selected declared arithmetic operators
and intrinsic calls, including conversions between numeric and character
values. Blocks accept locals with inferred or explicit types,
early returns and nested conditionals that return on every path. The
writer can move a computed local into the only branch that reads it.
This analysis uses syntax, so optimization can differ after inlining.
Assignments to scalar and record locals preserve the original type.
Both native backends use the same binding lookup to distinguish a
[reassigned parameter](integration/cpu/rebinding/methods.plato) from
a local of the same name. Only the callee's copy changes. A method with
assignments keeps the original binding order. A copy retains its value
when the original local is reassigned. Nested `while` and `do/while` loops support
scalar updates, branch-local declarations and
[early returns](integration/cpu/early-return/methods.plato).
Scoped `for` loops take a scalar initializer, a Boolean guard and an
optional assignment step. A `foreach` loop can iterate an integer range or
an array of scalars, records or [closed generic records](integration/cpu/applied-arrays/methods.plato).
The writer checks that `Range` uses the
identity mapping before replacing it with a counter. Field updates
remain unsupported. Block formatting targets Windows.
Direct returns of [MapRange](integration/cpu/map-range/methods.plato) and
[Reduce](integration/cpu/reduce/methods.plato) can use a scalar lambda
or callback parameter. The generated loop evaluates the input once.
An empty range produces an empty array and an empty reduction returns its seed.
Array literals and computed match subjects receive temporary names in
emission order, after inlining and branch selection. Parameters holding
arrays of [records](integration/cpu/array-records/methods.plato) or scalars
support subscripts, `At` and `Count`. Local string
bindings can borrow an element directly. A function returning that element
produces a value, even when the writer later inlines the function.
The [string pool](cpu/string-pool.library.plato) assigns constants in order
of first use after expansion. It preserves the spelling of backslash
escapes and emits UTF-16 units for Unicode text. As in the shipping writer,
[doubled quotes](integration/cpu/quoted-strings/methods.plato) contribute
two characters and the opening quote of an `@` string remains in its value.
Quoted character
literals remain unsupported. Calls to user methods support exact parameter
types, named arguments and receiver syntax. Expansion follows the
shipping inliner's pass limit and keeps recursive calls. The syntax
size limit for callees approximates the shipping typed body limit.
See [the executable examples](integration/cpu/) for
the supported forms. The writer orders records by field dependencies,
rejects circular layouts, groups methods by receiver
declaration order and reuses the [shipping runtime](../../writers/Plato.CppWriter/prelude/).
General method bodies and generic type inference remain incomplete.
The single translation unit produced by `--structured` remains the
self-hosting representation.

After building the [managed benchmark](benchmark/Benchmark.csproj) as
described below, run the paired shipping comparison with
`python experiments/plato-core/cpu.py .temp/parser --trials 61 --minimum-speedup 5`.
Both workers parse the same in-memory source and generate the entire
cpu64i32 file set. The benchmark alternates which worker goes first,
checks every repetition against that worker's initial product, and
compares filenames and raw bytes between workers before printing medians.
File I/O and process startup are excluded. Each workload must clear the
requested threshold. The inputs include projections at several sizes and
a mix of nested products, named construction, conditionals and arithmetic.
The loop and assignment examples also exercise branch scopes and string copies.
The measurements do not establish general checker parity.

## Compare the native and managed bootstrap

```powershell
powershell -File tools/dotnet-build-record.ps1 -Project experiments/plato-core/benchmark/Benchmark.csproj -TargetName bootstrap-benchmark
python experiments/plato-core/benchmark.py .temp/parser --trials 61 --minimum-speedup 5
python experiments/plato-core/benchmark.py .temp/parser --parser --trials 61 --minimum-speedup 5
python experiments/plato-core/benchmark.py .temp/parser --foundation --trials 61 --minimum-speedup 5
python experiments/plato-core/benchmark.py .temp/parser --shipping --trials 11 --minimum-speedup 5
python experiments/plato-core/compare_cli.py .temp/parser
```

The [benchmark](benchmark.py) calls the same Plato function, `BootCompile`,
on identical UTF-8 bytes in [generated C#](benchmark/Program.cs) and
[optimized C++](benchmark/main.cpp). It keeps both processes warm and alternates
which one goes first on each pair of trials. Each process measures parsing
through C++ emission and checks every result for stability. Waiting for the
next trial and comparing outputs happen outside the timed interval.
It checks that the bundle uses the current runtime and reproduces the compiler
from the current sources. It compares managed and native output bytes before
reporting median elapsed times. The optional threshold uses the unrounded ratio.
The timed region excludes loading files, generating the executables and
compiling their output. The C# host invokes the generated method via
reflection. The shipping C# compiler performs additional binding and
checking and emits a different C++ representation. These measurements
do not establish performance or output parity with that compiler.

The `--shipping` workload uses [the shipping compiler](benchmark/Shipping.cs)
directly. Both warm processes receive one UTF-8 program containing foundation
and the bootstrap, with shared sources included once. The managed process
rebuilds the AST, binds and checks the program, then runs the CPU writer with
`BootCompile` as a required root. The native process still delegates some
checks to the downstream C++ compiler. Timers include materializing the output
in memory. File I/O, C++ compilation and the [product checks](benchmark/products.cpp)
are outside the timers. A speedup on these inputs is meaningful for generating
the tested compilers, but the native path does less checking. Compare the
resulting compilers' behavior separately from their generated C++ layout.

[The fresh-process comparison](compare_cli.py) times the shipping CLI
and bootstrap building the structured compiler. It alternates the run
order. The CLI reads foundation, resolves types and writes the CPU runtime
and C++ translation units. The bootstrap reads the portable dependencies
from its source list and writes one C++ file against the supplied header.
Timing includes process startup and file I/O. The two sets of C++ files
have different layouts. The [product test](benchmark/products.cpp)
compiles both and requires identical emitted bytes when each compiles
the parser, compiler and foundation. It compares diagnostic messages and
byte ranges for malformed syntax, missing match arms and builder reuse.
Native C++ compilation and product tests run
outside the timing interval.

The size comparison counts physical lines including comments and blanks.
It includes all source files in the bootstrap recipe, the driver and
the runtime. The C# total covers the AST, compiler and C++ writer projects,
excluding build artifacts. The checked core, tests and benchmarks are
outside the bootstrap count. These implementations have different scope.

## Structured source and runtime

The [loop example](structured/runner/loops.plato) uses typed locals,
`for`, `do-while` and `foreach`. Array iteration takes a snapshot before
entering the loop. A counted range stores its upper bound once and
requires no array. Literal text borrows static UTF-16 storage. Dynamic
strings share immutable storage across token, node and fragment copies.

Input files are joined in argument order with one newline between files.
On a failure the native driver reparses the affected file separately.
The [diagnostic formatter](structured/parse-diagnostics.library.plato) uses
the shipping parser's UTF-16 coordinates for recognized recovery cases.
The driver reports [sum and match errors](structured/match-diagnostics.library.plato)
in checker order and resolves declarations across input files.
The [call checker](structured/call-checks.library.plato) shares a declaration
index with the [operator checker](structured/operators.library.plato).
It checks argument labels on methods and constructors, repeated generic
variables and nominal bounds. It ranks [concrete positional overloads](structured/ambiguity.library.plato)
by conversion count and checks [unary calls on bounded variables](structured/license.library.plato).
The [value checker](structured/value-checks.library.plato) checks conditions,
locals, assignments and returns, including nested concrete type arguments.
[Empty arrays](structured/empty-array.library.plato) inherit their type
from a declared result, a typed local or matching parameter and result
variables along a call chain. For an untyped reduction seed, the
[callback analysis](structured/accumulator.library.plato) can infer the
element from positional appends and concatenations in expression lambdas.
When a method fails, the [diagnostic pass](structured/method-diagnostics.library.plato)
reuses these checks across the file. It reports local and guard failures
before overload failures, then checks return conversions. It suppresses
duplicate messages at the same reported location within a method.
Unresolved constraints can still reach the C++ compiler.
The CLI also checks [sealed construction](structured/sealed.library.plato)
and [sum case qualification](structured/case-construction.library.plato).
Two checks mirror separate C# compiler APIs. Call
`BootCheckDeclaredBounds(tree, concepts)` for [declaration bounds](structured/declaration-bounds.library.plato)
or `BootCheckExistentialFields(tree, owner, fields, concepts)` for a
[record's use of interfaces](structured/existential.library.plato).
Pass the direct children of the record and the program's `BootConcepts` index.
Each returns the first supported violation. The default path follows
the shipping CLI, which omits both checks.
The diagnostic comparison omits the CLI's elapsed time summary.
Other failures retain the byte range and expected token.
The [record ordering pass](structured/order.library.plato) places by-value
dependencies first and rejects cycles. Method prototypes precede all bodies.
Receiver calls and field reads use free functions. String literals are
emitted as UTF-16 code units. Nonempty array literals infer a shared
element type. Empty literals default to string arrays. Unary expression
lambdas support local predicates such as the argument to Any.
The [foundation check](structured/runner/foundation-check.cpp) builds the
complete emitted foundation library and executes representative sorting,
range, matrix and vector operations. The [native fixtures](structured/runner/)
exercise generic sums and matches,
tuple construction, sealed products, interface bounds, overloaded operators,
conversions, contextual defaults and higher-order functions. The integration
check also compiles and executes the [language tour](../../docs/reference/implementation/examples/tour).

Inside [the native compiler](pipeline/native.hpp), each call owns an
[arena](pipeline/arena.hpp). The outermost call records allocation demand
and grows the next call's reusable block up to the per-thread limit.
Nested calls use independent storage. Freezing a builder transfers its storage to an
immutable [array](pipeline/array.hpp) whose copies share the same slice.
Only trivially copyable elements can use this path. Text may borrow a frozen
character slice until the call returns. The driver copies the result or
diagnostic into independent storage before releasing the arena. Generated
libraries outside the compiler use the owning runtime by default.

The [scalar](structured/runtime/scalars.hpp), [text](structured/runtime/text.hpp)
and [byte](structured/runtime/bytes.hpp) modules implement the corresponding
foundation operations. Array callbacks run eagerly in index order, including
`ParallelMapRange`, as in the C# runtime. Named calls order arguments by
parameter before evaluation. The builder pass checks direct uses including
rebinding, lambda capture and consumption by `Freeze`. It does not infer the
effects of arbitrary helpers or resolve all overloads by type.

The [UTF-8 validator](../../stdlib/foundation/utf8.library.plato) and
[ASCII classifiers](../../stdlib/foundation/ascii.library.plato) compile
from their original sources. Unsupported syntax can fail during emission
or native compilation. The structured mode does not enforce the default
mode's ownership and overload rules.

## Default file compiler

For other files, redirect standard output to a C++ file. Functions are named
`CoreFn0`, `CoreFn1` and so on in declaration order. Supply your own C++ entry
point. On a compilation error the host prints the first diagnostic to standard
error with a zero-based half-open byte range, emits no code and exits with
status 1. Usage and file errors return 2.

## Module boundaries

The binder, evaluator and emitter can each run with `stdlib/foundation`,
[ir](ir/core.plato) and their own tests. Only the adapter reads syntax nodes.
The evaluator and emitter have no dependency on each other.

| Folder | Input and result | Responsibility |
|---|---|---|
| [adapter](adapter/adapter.library.plato) | `SyntaxTree` to `Result<CoreInput, SyntaxProblem>` | Translate the [parser's](../plato-parser/README.md) postorder nodes and preserve token locations. |
| [bind](bind/binding.library.plato) | Named source and validated product definitions to `Result<CoreProgram, CoreDiagnostic>` | Collect signatures before resolving calls. Check references and [infer expression types](bind/typing.library.plato). |
| [eval](eval/evaluation.library.plato) | Validated program, entry, argument and call depth to an integer or error | Evaluate the selected branch and report missing entries or exhausted depth. |
| [cpp](cpp/core-cpp.library.plato) | Validated program to C++ source | Emit prototypes and local lambdas. Derive names from numeric IDs. |
| [llvm](llvm/README.md) | Validated program and its records and sums to LLVM IR | Print the same program for LLVM, without a C++ compiler. Refuse text, builders and generic functions. |

For example, exercise just the binder with this command.

```sh
dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation experiments/plato-core/ir experiments/plato-core/bind experiments/plato-core/bind/tests --laws --filter=Law_CoreBind --differential
```

## Supported source

Write one or more library blocks with explicit parameter and result types.
They share a function namespace. Calls select
an overload by name and ordered parameter types. Use signed decimal
32-bit literals, Boolean literals, grouping, direct calls, `+`, `-`, `*`,
`<`, `<=`, `>`, `>=` and `condition ? yes : no`. Unary minus applies to integer expressions.
Signed integer `/` truncates toward zero and `%` gives the remainder.
Both reject a zero divisor and the minimum signed integer paired with -1.
Use `==` and `!=` on two integers, Booleans, characters or strings of the
same type. Boolean expressions support `!`, `&&` and `||`. The latter two
skip their right operand when the left determines the result.
Only the selected branch runs. Both arms must have the same type.

| Source type | Operations and representation |
|---|---|
| `Integer`, `Boolean` | Signed 32-bit arithmetic, comparisons and branch selection. |
| Named product | Declare before the library. Fields must have distinct names and use `Integer`, `Boolean` or earlier products. Construct positionally and read fields by name. Distinct declarations have distinct types even with identical layouts. |
| Closed sum | Declare after the products. Cases carry zero or more named `Integer`, `Boolean` or `Character` fields. Construct with a qualified name such as `Lookup.Found(5, true)` or `Lookup.Missing`. |
| `Array<Integer>`, `Array<Character>` or `Array<Product>` | Use homogeneous literals, `.Count` and zero-based indexing. The empty literal has integer elements. An invalid read returns a bounds error in the evaluator and throws `std::out_of_range` in C++. |
| `Character` | One UTF-16 unit. `ToInteger` reads its unsigned value. `ToCharacter` retains the low 16 bits. |
| `String` | UTF-8 source literals decode to UTF-16. `.Count` and `.At(i)` use code units. `.Substring(start, count)` clips the requested interval at both ends. `FromCharacters` builds text from a character array. |

The compiler resolves a receiver call such as `s.At(i)` as `At(s, i)`.
For a unary function, `code.IsAsciiDigit` can omit parentheses.
Stored fields and collection properties take priority over this shorthand.
Declarations take precedence over built-ins. Text escapes cover double quote,
backslash, newline, carriage return, tab and NUL.

Each `match` expression needs one arm per case. Bind the fields positionally.
The binder checks the result types and orders arms by the declaration's case
tags. Both backends execute only the selected arm. A payload read can evaluate
the pure subject again. Store an expensive subject in a local first.

A function can use a single type variable, for example
`ChooseValue(first: Boolean, a: $T, b: $T): $T => first ? a : b;`.
The [binder](bind/inference.library.plato) infers it from the arguments.
Every occurrence must agree. Concrete matches take priority. The body
can copy and select values of this opaque type or forward them to another
generic function. The C++ writer emits a function template with explicit
type arguments at call sites. Use a concrete wrapper for evaluation.
An `Array<$T>` parameter binds the same variable to the element type.
Use `Count` and indexing on these arrays. An `Array<$T>` result requires
an array parameter of that type. The evaluator carries the field count
with each record array so indexing preserves the record even for a
single-field product.

The bootstrap CLI still has a [receiver limitation](../../tracker/issues/compiler-530.md)
on a bare variable in the first parameter position.

The [C++ writer](cpp/core-cpp.library.plato) uses tagged products with
positional slots, `std::vector<std::int32_t>` and `std::u16string`. The
evaluator's scalar entry points accept and return integers and Booleans.
Functions inside a program can exchange aggregates. The [layout calculator](bind/layouts.library.plato)
assigns scalar offsets in declaration order and rejects widths outside signed
32-bit range. The evaluator stores consecutive records in a flat array. Generated
C++ uses a vector of tagged records. Generic type declarations, constraints,
generic array literal construction and mutable collection elements remain
outside the subset.

The adapter builds [named declarations](bind/source.plato) and a separate
span table keyed by declaration and node position for diagnostics.
A diagnostic at node `-1` applies to the declaration. The binder builds a [function index](bind/source.plato) with an array of
bucket heads and one link per declaration. Each lookup follows one chain
and checks full case-sensitive names and signatures. Overloads share a
chain and hash collisions cannot select a different function.
It returns the first problem, including in unreachable nodes.

Use the `cpu64i32` profile for matching signed 32-bit arithmetic. Boolean
function boundaries use C++ `bool`. The evaluator represents false and true
as 0 and 1. A function body can be an expression or a block ending in a
final return. A guard of the form `if (condition) return value;` can
exit the function early, including from inside a loop. The condition
must be Boolean. Only a taken guard evaluates its return expression.
Conditional statements can assign existing locals in either branch,
nest inside loops and use `else if`. A branch cannot introduce a local.
See the [branch example](examples/branches.plato).
Declare locals with `var` at function scope and reassign them
without changing type. A local `List<Integer>` or `Buffer<Integer>` has one
owner. Constructors accept an optional `new` keyword. Assign each `Add` (list only) or `Set` result back to that owner.
Use `Count`, `At` or indexing to read it. `Freeze()` consumes the builder
and returns an integer array. Keep the freeze outside loops. Only the
frozen array can cross function boundaries. Native C++ updates the vector
in place. The reference evaluator copies on each update, so building a
list by repeated appends takes quadratic time there.

Parameters are read-only. Braced `while` loops may
nest. The evaluator limits loop back edges per invocation through
`CoreEvaluateLimited`. The native program has no loop limit.

Function IDs follow declaration order. Child expressions precede parents in
each function's local table. Paired loop markers surround their body and
stores update local slots in program order. Both consumers recompute shared
expressions on demand. The evaluator counts the entry against
the call budget. Native code uses the host stack without that budget. Use
small trusted examples, since neither execution path limits total work or
expression nesting.
