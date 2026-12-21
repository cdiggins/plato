---
id: compiler-593
title: Emit generic sum construction and typed equality in CPU C++
type: bug
status: done
priority: p2
effort: M
risk: med
area: compiler
sprint:
created: 2026-12-20
closed: 2026-12-20
links: [stdlib-591, compiler-577]
---

ReadResult<V,E> = Good(Value: V) | Bad(Error: E) loses Good and Bad under --cpp-roots because the static tag has no arguments. Equality qualifies Kind with a bare template name. A generic fallback also acquired an unused template parameter.

## Done means
- [x] Construct and match different instantiations, with active-case equality, in a compiled CPU regression test.
- [x] Keep existing CPU sum layout tests passing.
