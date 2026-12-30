---
id: compiler-678
title: TypeScript: a field that shares its name with a function drops the call's parentheses
type: bug
status: done
priority: p2
effort: S
risk: med
area: compiler
sprint: 
created: 2026-12-30
closed: 2026-12-30
links: []
---

A record with a field named like a function without other arguments breaks calls of that function inside the record's own functions. TypeScript shows it here; GLSL and Rust have a wider form of it, in a ticket of their own:

```plato
type Room { Floor: Number; }
library Rooms { Above(r: Room, x: Number): Number => x.Floor + r.Floor; }
```

The WGSL is right, `floor(x) + r.Floor`. The TypeScript is `x.Floor + this.Floor`: without its parentheses, `x.Floor` is the function itself, so the result is not a number. Nothing warns.

Cause: `HasFieldNamed(TypeExpression, string)` in `writers/Plato.TypeScriptWriter/TypeScriptTypeWriter.cs` also accepts a field of the type being written, whatever the receiver is. That fallback is for a receiver whose declared type is a concept.

Fix: use the fallback only when the receiver's type is a concept or is not known. Test with the record above, compiled with `demos/webgpu-raytracer/plato/core.plato`.
