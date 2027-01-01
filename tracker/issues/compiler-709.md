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
