---
id: plato-252
title: Automatic differentiation for Plato (forward mode by lifting to dual numbers; reverse mode deferred)
type: idea
status: idea
priority: "?"
effort: "?"
risk: "?"
area: plato
sprint: 
created: 2026-07-27
closed:
links: [compiler-691, plato-409, plato-410, plato-254, plato-249]
---

Proposed 2026-07-27 (agent idea, accepted by user for capture). Rewritten 2026-12-30 after an
evaluation against the current library and compiler. Untriaged.

## Why

Plato is pure and its generics are resolved before code generation, so differentiating a function
needs no analysis of aliasing, side effects or dispatch. The library needs derivatives and takes
them by central differences today, each use with its own step:

- Distance-field gradients, and so surface normals: `CentralDifference` and `NumericGradientAt`
  in `stdlib/geometry/implicit-sdf.library.plato`. The base step (`SdfGradientStep`) is constant;
  `DifferenceStep` widens it at large coordinates, where 32-bit numbers, the precision of the GPU
  targets, are too far apart for the base step. Accuracy drops there.
- Noise curl (`CurlStep` in `stdlib/geometry/noise.library.plato`), cloth collision
  (`NumericalGradientAt` in `stdlib/future/cloth.library.plato`, step from the caller), and
  `OffsetPoint` and `PathTangent` in `stdlib/geometry/surfaces.library.plato`.
- `stdlib/geometry/curves.library.plato` carries a TODO for analytic tangents and curvature.

An exact derivative costs one lifted evaluation per input, in place of two plain evaluations per
input, and has no step to tune.

## What exists

`DualNumber`, a value paired with its derivative, is in `stdlib/foundation/numbers.types.plato`,
and its differentiation rules are in the dual-number section of
`stdlib/foundation/numbers.library.plato`. As of 2026-12-30 nothing calls it and no law checks
it. It cannot reach geometry: `Vector3D` and `Point3D` fix their fields as `Number`, and types
such as `FunctionSdf3D` store a `Function1<Point3D, Number>`, so a dual cannot pass through a
distance field or a curve.

The rules are incomplete. `DualNumber` implements `INumerical`, which has no ordering, so it has
no comparison, `Floor`, `Round` or two-argument arctangent. `Number.Min` and `Number.Max` are
written with a comparison, so they have no dual form yet, and distance fields are built from
them.

[[plato-410]] (`FieldJet2D`/`FieldJet3D`, a value with its gradient, for fields) and its parent
[[plato-409]] hand-write gradients, and name forward-mode differentiation over dual numbers as
the long-term replacement. They assume that needs a library generic over its scalar. Lifting
would supply those gradients without it.

## Decision proposed

**Rejected: make the library generic over its scalar** (`Vector3D<T>`). It changes every
signature and loses the direct mapping from `Vector3D` to `vec3` in the shader targets.

**Proposed: forward mode by lifting.** The compiler replaces `Number` with `DualNumber` through a
function and resolves overloads again, so the rules written in Plato are the start of the
derivative table, and the compiler holds none. The mechanism is general and has its own ticket,
[[compiler-691]] (lift a function to another kind of number); this ticket is its first client.

Forward mode costs one pass per input, and geometry has one to three inputs: a curve parameter, a
surface's two, a point's three. The jet types in
`stdlib/geometry/differential-geometry.types.plato` (a jet is a value with its first few
derivatives) are shaped to hold the results: lifting twice fills `CurveJet2D` and `SurfaceJet3D`,
and `CurveJet3D`, which holds a third derivative for torsion, needs a third lift.

**Deferred: reverse mode.** It serves fitting, shape optimization, constraint solving
([[plato-249]]) and training, where inputs number in the hundreds. It needs a record of
intermediate values, which the shader targets cannot allocate. One untested option for the native
target only: Enzyme, a tool that differentiates LLVM code, applied to the output of
`writers/Plato.LlvmWriter/`.

## Open questions

- **Result types.** The derivative of a `Point3D` is a `Vector3D`, so the gradient of a function
  from `Point3D` to `Number` should be a `Vector3D`. A function from `Point3D` to `Vector3D`
  wants a Jacobian, the matrix of every output's derivative by every input. The library's split
  between points and vectors supplies the pairing of a type with its derivative type; write that
  pairing down before the pass.
- **A carrier with several derivatives.** `DualNumber` holds one derivative, so a gradient in
  three dimensions takes three lifted evaluations. A carrier holding a value and a `Vector3D` of
  derivatives would take one. Decide whether the first version needs it.
- **Kinks.** `Abs`, `Min`, `Max` and `Clamp` need a stated convention where the two sides meet.
  The derivative of the chosen side is what a normal needs; [[plato-409]] discusses the same
  seam and proposes picking one side at a tie. `Floor`, `Round` and comparisons: a zero
  derivative, or a compile error.
- **Iterative solvers.** Differentiating through each iteration of a root finder is wasteful and
  inherits its error. The implicit function theorem gives the derivative of a solved equation
  from the converged answer alone; decide whether solvers get hand-written dual overloads.
- **Sampled fields.** `SampledSdf2D` and `SampledSdf3D` hold a lattice of values. They keep
  differencing, or differentiate their interpolation; decide which.
- Surface syntax, stored lambdas, pass order and code size are questions of the mechanism and
  are listed in [[compiler-691]].

## Validation

For seeded random inputs, compare the lifted derivative with a central difference within a
tolerance. The law harness already generates seeded values, so this is a gate from the first
stage.

## Suggested staging

1. Finite-difference laws for the existing `DualNumber` rules, and the missing rules: comparison
   by value, `Min`, `Max`, `Floor`, `Round`, `Atan2Radians`. No compiler work. Done:
   `stdlib/tests/dual-numbers.laws.plato`.
2. The lift for functions with no stored lambdas ([[compiler-691]] stage 1): exact gradients of
   distance functions that are called directly.
   A prototype exists, uncalled; [[compiler-691]] says what it covers.
3. Closures, so `FunctionSdf2D` and `FunctionSdf3D` differentiate and their base step goes; then
   curve tangents. The prototype lifts closures. `GradientAt` still differences: it receives a
   field already made, and [[compiler-691]] says what that leaves to decide.
4. Second derivatives into the jet types. The prototype lifts twice. One evaluation of a curve
   gives every field of `CurveJet2D`, and three of a surface (along uu, uv and vv) give every
   field of `SurfaceJet3D`; `LiftingTests` checks both against known curvatures.
5. Reverse mode, only when a many-input use is taken up.
