---
id: compiler-598
title: Preserve generic product arguments when emitting constructors in generic updates
type: bug
status: done
priority: "?"
effort: M
risk: "?"
area: compiler
sprint:
created: 2026-12-20
closed: 2026-12-20
links: [stdlib-596]
---

With SmallSet<T> storing Items: Array<T>, generate the extension-style C# for
    Add(s: SmallSet<$T>, item: $T): SmallSet<$T>
        => s.Contains(item) ? s : SmallSet(s.Items.Append(item));
The writer emits an unbound constructor argument. CS0246 reports that _T0 could not be found. CS1503 cannot convert IReadOnlyList<T> to IReadOnlyList<_T0>. The map version leaks _T1 as well. Test the conditional and direct constructor forms in generic methods and make the generated library compile without leaking solver names.

## Done means
- [x] Apply the same receiver type bindings in C# bodies and signatures.
- [x] Compile and execute map and set updates in C# and verify optimizer documentation freshness.
