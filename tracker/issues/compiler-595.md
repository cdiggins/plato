---
id: compiler-595
title: Resolve inferred local result values as match subjects
type: bug
status: idea
priority: "?"
effort: M
risk: "?"
area: compiler
sprint:
created: 2026-12-20
closed:
links: [stdlib-591]
---

In the result laws, bind var first = ReadResultDigit(input, start) inside ReadResultPair and match (first) on Ok and Err. The interpreter reports match subject is not a sum type. The same expression as a typed parameter works. Check local type inference before sum resolution, then cover both the local and inline call forms.
