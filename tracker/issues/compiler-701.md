---
id: compiler-701
title: Compare the shader output of a lifted box gradient with one that keeps vec3 tangents
type: problem
status: idea
priority: p2
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [compiler-691, plato-252, docs/design/automatic-differentiation-alternatives.md]
---

Filed 2026-12-30 from the comparison of designs for automatic differentiation
(`docs/design/automatic-differentiation-alternatives.md`). Untriaged.

## The question

There are two ways to carry a derivative through a function on vectors, and they give shaders different code:

- **Lifting** ([[compiler-691]], which has a prototype) replaces each `Number` that varies with a value and its
  derivative. A `Vector3D` becomes a struct of three such pairs, so it is no longer a `vec3`, and built-in functions
  such as `length` no longer apply.
- **Tangent parameters**, the way JAX and Slang work, keep the original `vec3` and pass its rate of change as a second
  `vec3`.

Is the lifted form clearly slower or larger in a shader? Nobody has looked. The lifting prototype has not been tried with
any code writer.

## Why it matters

Shaders are where exact surface normals are wanted most. If the lifted form costs much more there, tangent parameters
fit derivatives better, or lifting should lay out a lifted record as two whole records. Both are cheaper to
decide before the pass is connected to the writers.

Lifting has one advantage that this comparison does not measure: it also serves intervals. The hand-written experiment in
`docs/reports/interval-culling-2026-12-30.md` found those useful, and recommends them as a carrier if the pass is built.

## Simplest way to answer it

By hand, with no compiler work:

1. Write the gradient of `DistanceToBox` (`stdlib/geometry/implicit-sdf.library.plato`) in Plato in both forms, and also
   in a third: a value with a `Vector3D` derivative for each `Number`.
2. Generate WGSL for all three.
3. Compare the size of the output and the frame time in the ray marcher demo (`demos/webgpu-raymarcher/`), with today's
   central differences as the baseline.

## Done means

- [ ] A dated report in `docs/reports/` gives size and frame time for the three forms and the baseline.
- [ ] The three gradients agree at points outside, on and inside the box.
- [ ] [[compiler-691]] records which form a lifted record takes in a shader, and why.
