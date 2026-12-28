---
id: compiler-600
title: C++ CPU reports FromIntegers as skipped although the byte prelude supplies it
type: bug
status: done
priority: "?"
effort: S
risk: "?"
area: compiler
sprint:
created: 2026-12-20
closed: 2026-12-28
links: [stdlib-597]
---
## Reproduction

Generate the CPU source laws from docs/design/self-hosting.md with cpu64i32.
The skipped list reports that Array.FromIntegers lacks a mapping, yet
plato_bytes.hpp provides FromIntegers and the native interning laws compile,
link and execute. The same message predates the interning laws. It makes the
skip report unreliable when checking which source helpers can run on CPU.

## Done means
- [x] Recognize the prelude implementation in CPU reporting and retain real missing mappings.
- [x] Check the generated skip report and run the byte conversion through native C++.
