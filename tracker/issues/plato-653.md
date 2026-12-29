---
id: plato-653
title: TypeScript writer drops the parentheses of a call when any type has a field of the same name
type: bug
status: ready
priority: p2
effort: S
risk: low
area: plato
sprint: 
created: 2026-12-28
closed:
links: []
---

`type Pixel { Square: Number; }` in one file, and the library function `Square(x: Number): Number` in
another, make the TypeScript writer print `x.Brightness().Square` for a call on a Number: a function, not
its value. Arithmetic on it then throws `this.Square.Add is not a function`. Nothing warns, because
generated files carry `@ts-nocheck`. The WGSL writer gets the same source right.

Found on 2026-12-28 in `demos/webgpu-raytracer/plato/denoiser.plato`, which avoids it by naming the field
`Squares`.

## Done means

- [ ] A call on a Number is written with parentheses whatever fields other types have
- [ ] A test holds a type and a function that share a name
