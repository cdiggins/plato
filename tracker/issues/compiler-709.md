---
id: compiler-709
title: Bootstrap the Plato compiler with native parity, full language coverage and fivefold speedup
type: feature
status: in-progress
priority: p1
effort: L
risk: "?"
area: compiler
sprint: 
created: 2026-12-31
closed:
links: []
---

## Done means

- [x] Rebuild the parser and emitter with identical source across generations.
- [ ] Verify the full language against the shipping compiler, including diagnostics and generated output.
- [x] Demonstrate at least 5x speedup on identical warm workloads for the same bootstrap compiled to C# and C++, with checked outputs.
- [ ] Demonstrate at least 5x speedup against the shipping C# compiler with equivalent checking and emission work.
- [x] Measure implementation size and document reusable stage boundaries and data structures.

## Verification boundary

The structured compiler rebuilds itself. Its generated C++ is different from
the shipping CPU writer's output. The two products agree byte for byte when
compiling the parser and the compiler. See the [reproduction commands](../../experiments/plato-core/README.md#compare-the-native-and-managed-bootstrap).
The paired benchmark at bb2d1ecf returned identical bytes for compiler,
parser and foundation. Native medians over 61 trials were 11.602, 1.350 and
20.361 ms against 80.977, 13.768 and 142.558 ms for generated C#.

The separate `--shipping` benchmark includes the same foundation and bootstrap
source bytes in both processes. It checks the two generated compilers on
valid and invalid programs. The shipping path performs additional semantic
checks. The bootstrap still delegates overload resolution and some type
checks to C++. Its first diagnostic matches the tested parser and CHK300
through CHK305 cases, but recovery, additional errors and cross-file cases
need more coverage. Keep the shipping speed criterion open until both
compilers perform equivalent work.

## CPU output and reference programs at f836ced37

The [CPU writer](../../experiments/plato-core/cpu.py) now runs closed name
resolution and method value checks before publishing output. Its 40 fixture
programs matched all 960 shipping files. Across 61 paired warm trials the
native medians were 14.73x to 68.19x faster on the six supported workloads.
Run `cpu.py <bundle> --trials 61 --minimum-speedup 5` from its directory.
These inputs cover projections, construction, branches, nested loops and
string copies. They do not exercise the full solver or generic CPU layouts.
On rejection the command uses the closed bootstrap to recover file-relative
diagnostics. Some unsupported forms still yield only a generic rejection.

The [reference runner](../../experiments/plato-core/reference.py) compiled
and ran 11 of 12 groups with their declared dependencies. Shipping C# ran
all five ray–triangle laws. The native compiler rejects the two geometry
builder captures in [stdlib-716](stdlib-716.md). A scratch copy using a
frozen hull index buffer and a direct loop over weld representatives passed
all five natively. Keep both remaining criteria open. See also the shipping
edge cases [compiler-725](compiler-725.md), [compiler-726](compiler-726.md)
and [compiler-727](compiler-727.md).

## Strict ownership and CPU coverage through 60805b34d

[stdlib-716](stdlib-716.md) removed the geometry captures in the source.
The unchanged ownership checker now admits all twelve reference groups,
including the five ray–triangle laws. The CPU writer handles scoped for
loops, array and range iteration, scalar array reads and closed generic
records with type-parameter fields. The shipping loop cases that would
lose an update or emit invalid code are tracked in [compiler-728](compiler-728.md).

The CPU comparison through c60caa12e checked all 1,104 files in 46 fixtures.
The ten supported warm workloads produced identical files and native median
speedups of 18.59x to 63.04x over 61 paired trials. The structured compiler
also matched raw shipping diagnostics on 39 parser recovery examples.
The index tests compare the same foundation overloads in both compilers.

Keep both remaining criteria open. General constraint solving, arbitrary
generic layouts and recovery from independent errors remain incomplete.
Previously untested programs can still fail in native compilation or receive
a generic rejection. Timings on the supported subset cannot certify the
full-language speed target.

## Record and tuple verification

At 46b4a6d8a the CPU writer matched all 1,200 files in 50 shipping
examples. Reassignment preserves earlier record copies. Nested closed
generic arguments resolve from earlier entries in the layout index.
Both new examples compiled and ran. The 12 supported warm workloads
matched output over 61 paired trials, with speedups from 20.99x to 48.74x.
Generic applications within record field declarations remain unsupported.

At 37244f0fd the bootstrap reproduced its source, matched the interface
and tuple diagnostic fixtures, and passed 447 differential laws. Reusing
argument bindings yielded a 5.46x parser run against generated C# after
an earlier 4.87x run. These timings vary with host load. The general
shipping comparison still needs equivalent constraint solving and emission.

## Checker and CPU fixture coverage

The checker comparison at 65ae52b90 replays programs extracted from NUnit
against the Release CLI. The native host at 94eb5b3ea matched 159 of 160
programs, including ordered diagnostics. The comparison excludes CLI timing
and SymbolFactory stack frames. The remaining ConstructionChecker program
contains `GoodVariable(x: $T): Box<$T> => Box<$T>(x);`. Shipping stops
during library classification (compiler-530), before checking constructors.
The native checker rejected a later generic `new` expression instead.
Run `semantic-matrix.py` with `--all` to include that failure.

The native CPU writer through fba81244e matched 1,320 files across 55
programs. The tagged sum example at ac9b4e6ed also matched and ran.
The generic method work exposed a C++ name collision for
`type Sample { Result: Integer; }`. The getter now uses a value name
distinct from the runtime Result alias (ea9c1ded1).
These examples cover a subset of shipping code generation. Generic
function bodies, general inference and arbitrary sum layouts still need
coverage before either remaining criterion can be checked.

## Module and generic checking at e274f5290

The native compiler reproduces its source over two generations. The
interpreter and compiled C# agreed on 495 core laws. Replaying the
212 unmodified checker programs against saved Release CLI results gave
143 matching successes and 67 matching rejections, including all 29
multi-file module programs. The two remaining cases are reference
disagreements. The constructor program hits [compiler-530](compiler-530.md).
Both CLIs accept the viewless stored interface. The NUnit test calls a
separate checker for CHK308, as noted in [compiler-651](compiler-651.md).
The matrix keeps both discrepancies visible. Optional module visibility
warnings are outside this comparison.

The structured backend used to emit a read-only C++ reference for
`Set(x: Sample, y: Sample): Sample { x = y; return x; }`. The CLI accepts
this assignment. At 3c4b9c9c8 the generated code copies x, borrows y
and leaves the caller's value unchanged. At 2242ba394 the solver retains
open types and reports indirect cycles such as A = Box<B>, B = Box<A>.

At cd80eb727 all 30 supported CPU workloads matched all 24 files each
and exceeded the fivefold threshold over 61 paired warm trials with
DOTNET_PROCESSOR_COUNT=4. Heavy variable host load inflated some managed
times. Rerun on a quiet host before using the ratios for capacity planning.
These programs exercise both checkers and writers on a subset. Neither
full output coverage nor equivalent work across the full language has
been established.

## Recovery and ownership through 6010df381

The self-hosted compiler reproduced 677379 bytes at generation two.
`malformed-matrix.py` compared status and complete diagnostic bytes
for 242 invalid inputs against the shipping CLI. All matched. The
interpreter and compiled C# agreed on all 529 core laws, including the
builder loop that must report an ownership violation before type errors.
The preceding return-path build accepted all 89 CPU fixture programs
in check mode. The shipping writer still emits methods with a reachable
fallthrough ([compiler-732](compiler-732.md)). The bootstrap rejects them.

Native execution at bcad65bbf covered seven focused programs including
interface specialization, generic matches and nested bindings. All 168
files matched. Generic record receivers with callback-only type arguments
remain a shipping output discrepancy ([compiler-731](compiler-731.md)).
These comparisons do not establish complete language coverage.

## CPU comparisons through df46dc649

The CPU writer now uses the standalone declaration checker before emitting
specialized methods. The full run with the d6d57774d writer matched 89
programs and 2136 files, then ran the generated binaries and rejection
controls. A separate run at 2450940e3 exercised the record-array program
and three existing array and range programs. All 96 files matched.

Using the abbf3f8bf sources with the df46dc649 benchmark, the minimum
median speedup across 36 paired workloads was 13.53x (records1, 2.2540 ms
managed and 0.1666 ms native). Both workers parsed, checked and emitted
the same source for 61 warm trials with DOTNET_PROCESSOR_COUNT=4. All
864 files matched. Managed timings varied widely under load. The test
does not include the complete compiler or standard library as CPU inputs.

The 212-program replay at 57e9750f6 compared against saved shipping
diagnostics for identical input bytes. The 143 positive and 67 negative
matches and two reference disagreements were unchanged.

At 6b130cca8 the same replay still matches 143 positive and 67 negative
programs. One reference crashes on a bare generic argument (compiler-530).
The other tests CHK308 outside the shipping CLI. The bootstrap and CLI
both accept that input. The differential core run passed 539 laws.
The checker now follows generic types through indexed values, match
payloads and method bounds, and locates failed overloads at the enclosing
method except for local initializers. Ownership checking remains enabled.

Through 6d8904353 the CPU comparisons also cover generic interface
receivers, arrays of applied records, quoted strings, direct tuple
construction, MapRange and Reduce. Tests compare each output file with
shipping and execute the compiled result. The nested specialization
collision in compiler-734 is explicitly rejected. The additional warm
comparison at 2c68f2daf included the first four new workload entries
(MapRange, applied arrays, quoted strings and closed interfaces). All
files matched over 61 trials. The lowest speedup of those four was
12.08x for quoted strings. Host contention makes larger ratios unreliable.
The CPU writer still cannot replace the shipping compiler for the full
standard library. Both full-language acceptance criteria remain open.
