---
id: compiler-720
title: The default CUDA output skips basic vector operations of the standard library
type: debt
status: idea
priority: p2
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-31
closed:
links: [compiler-715]
---

## Problem

The default CUDA dialect (`--cuda`, with or without `--inline`) writes no code for several basic operations of
`stdlib/foundation`, and lists them under "Skipped". Anything that calls them is skipped as well.

- `Vector3D.Cross` and `Point3D.Offset` build a `Tuple3` on the way, which the writer does not write.
- With `--inline`, `Vector3D.Min`, `Max` and `Lerp` call `FromComponents(float3, Array<float>)`, which is not written.
  Many skip lines name `FromComponents` on `float2` to `float4`.
- `Vector3D.Magnitude` is written, but as a reduce over a fixed-capacity array of the components, where three
  multiplications and two additions would do. The signed distance functions of
  `stdlib/geometry/implicit-sdf.library.plato` inherit that cost.
- A static call (`Type.F(x)`) to a componentwise helper is not checked against the receiver's helper templates
  (`TirCppBodyWriter.cs`, the `UntrackedHofNames` test in the static-call path); `RecordCall` checks the other calls
  since compiler-715. No library code makes such a call today.

To see the list, generate the two tiers and search the end of `plato.cu` for `Tuple3(` and `FromComponents(`.

## Cost today

`experiments/interval-culling/plato/solids.plato` carries its own `LengthOf`, `CrossOf`, `Blend`, `LowerOf`,
`UpperOf` and three point distances over `Vector3D` for this reason.

## Done means

- [ ] `Cross`, `Min`, `Max`, `Lerp` and `Offset` on the native vector types are written in the default CUDA dialect.
- [ ] `Magnitude` on `float2` to `float4` is written without an array.
- [ ] The experiment's copies are deleted and it calls the library.
