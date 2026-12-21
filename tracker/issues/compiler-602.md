---
id: compiler-602
title: Generic lambda resolves a record Count field to a collection intrinsic
type: bug
status: idea
priority: p2
effort: M
risk: "?"
area: compiler
sprint: 
created: 2026-12-20
closed:
links: [demos/pulse/plato/typed.plato, plato-601]
---

Save the following as a standalone probe and run the Release CLI with
`run stdlib/foundation <probe-folder> --laws --filter=Law_CountField`.
The first case (n = -1) raises Count(Bytes) with an invalid cast from PlatoRecord
to PlatoBytes at 4f4dc942. An older checkout selected Count(Array). The accessor
should return the stored integer. This blocks ordinary projections in typed
lenses unless the property is read through a named function with a concrete
receiver type, as in TapValueUI in the Pulse demo.

```plato
type Accessor<A, B> { Get: Function1<A, B>; }
type Counter { Count: Integer; }
library CountProbe
{
    ProjectCount(x: Counter): Accessor<Counter, Integer>
        => Accessor(c => c.Count);

    Law_CountField(n: Integer): Boolean
    {
        var record = Counter(n);
        var reader = record.ProjectCount;
        return reader.Get(record) == n;
    }
}
```
