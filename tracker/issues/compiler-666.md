---
id: compiler-666
title: TypeScript writer: a constant that shares its name with a field loses its Constants prefix
type: bug
status: idea
priority: p2
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-29
closed:
links: []
---

Found on 2026-12-29 when uvp-field's gallery took in the ray tracer's denoiser: its `Pixel` has a field `Plain`, and the gallery had a
constant `Plain`. The page stopped with `ReferenceError: Plain is not defined`.

With `demos/webgpu-raytracer/plato/core.plato` and this file:

```plato
type Sample { Plain: Number; Count: Integer; }

library Looks
{
    Plain(): Integer => 6;
    Glossy(): Integer => 7;
    LookOf(i: Integer): Integer => i == 0 ? Plain : Glossy;
}
```

`--typescript` at 56d2537e writes `((this === 0)) ? Plain : Constants.Glossy`. It declares `Plain` in `Constants`, so the reference without
the prefix fails when it runs. The compiler reports nothing, and TypeScript is silent where the file has `@ts-nocheck`. `--wgsl` is right.
The gallery renamed its constant, so nothing waits for this.

## Done means

- [ ] `LookOf` above is written with `Constants.Plain`, and a test holds it.
