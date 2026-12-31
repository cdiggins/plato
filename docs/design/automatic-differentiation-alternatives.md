---
kind: brainstorm
question: Which design should Plato use for automatic differentiation, and does any alternative beat lifting?
answer: Lifting, changed to lift only what depends on the input, carry a generic derivative, take whole-function rules, and lift stored functions where they are created; SIMD batches leave the pass.
verified: 2026-12-30
cites: [tracker/issues/compiler-691.md@63d8eeedb491, tracker/issues/plato-252.md@9a74b52df00c, stdlib/foundation/numbers.library.plato@7f6f03367f26, stdlib/foundation/algebra.concepts.plato@c3a7e961d10b, stdlib/geometry/implicit-sdf.library.plato@ce58ef5046bc, tracker/issues/plato-410.md@031380f7c756, stdlib/tests/dual-numbers.laws.plato@d9e4eb7d6149]
tags: [autodiff, dual-numbers, compiler]
---

# Automatic differentiation: alternatives to lifting

**Status: a brainstorm and a recommendation, not an accepted decision.** A prototype of lifting has been written since;
compiler-691 says what it covers, and it already lifts only what depends on the input. It challenges the design in
[compiler-691](../../tracker/issues/compiler-691.md) (lift a function to another kind of number) and
[plato-252](../../tracker/issues/plato-252.md) (automatic differentiation). Those tickets remain the authority on
the proposed design. This document states no timings, because none were taken.

**The goal.** Given a Plato function over `Number`, get its exact derivative on every backend, without rewriting the
function. Where the same machinery allows it, also run the function over other stand-ins for `Number`, such as
intervals.

**The proposed design, "lifting".** A compiler pass on the typed intermediate representation (TIR) copies a function
and everything it calls, replacing `Number` with a *carrier*: a type that holds a number and something extra. For
derivatives the carrier is `DualNumber`, a value and its derivative. The rule for each operation, such as
`Sin(x: DualNumber)`, is ordinary Plato in the library.

## Recommendation

Build lifting, with five changes. No alternative beats it as a whole, but several have a part worth taking. The numbers in
brackets are the ideas, listed below, that each change comes from.

1. **Lift only what depends on the input**, not every `Number` (10). Match a rule by its exact signature, with no
   implicit conversions.
2. **Make the derivative part of the carrier generic** (20, Ceres jets): a number paired with a `$T` that can only be added
   and scaled. One set of scalar rules then gives a directional derivative or a whole gradient, and keeps reverse mode
   reachable.
3. **Let the library give the derivative of a whole function** (10, 17), written with types it can already name. Without this
   a solver is differentiated step by step, which is wasteful and inherits its error.
4. **Lift a stored function where it is created** (5), and store the derivative beside it.
5. **Drop SIMD batches from the pass**, and treat intervals as a separate experiment that shares its code. This one comes
   from looking at how branches behave, not from an alternative.

Hand-written gradients stay, as overrides, wherever they are shorter or faster.

## Ideas, unjudged

Changing the library:

1. Make every geometric type generic over its scalar: `Vector3D<T>`.
2. Generic functions over the existing `IReal` and `IVector` interfaces, with concrete types left alone.
3. A second, parallel set of types for derivatives, generated once and committed.
4. Hand-written gradients behind `IDifferentiableScalarField3D` and `IDifferentiableCurve3D`, or a hand-written value with
   its gradient, `FieldJet3D`, as [plato-409](../../tracker/issues/plato-409.md) and
   [plato-410](../../tracker/issues/plato-410.md) propose.
5. A function value that carries its own derivative, so that composing two functions composes both parts.
6. Restrict differentiable shapes to data: a tree of primitives and combinators, differentiated by a `match`.
7. Differentiate only polynomials and splines, whose derivatives are again polynomials and splines.

Changing the compiler:

8. Lifting, as proposed.
9. A derivative table in the compiler, with a source-to-source transform (Tapenade, Zygote).
10. A transform that adds a *tangent* parameter to each function, `f(x, dx)`, where `dx` is the rate at which `x` changes, with
    its rules in the library (JAX, Slang).
11. Reverse mode first.
12. Forward mode first, then reverse mode by running the derivative part of the program backwards, from output to inputs
    (JAX, Dex). This is called *transposing* it.
13. Differentiate the flat representation in `src/Plato.FlatIr/`.
14. Run Enzyme on the LLVM output.
15. Symbolic differentiation with simplification, printed as Plato source, reviewed and committed.
16. Truncated Taylor series in place of dual numbers, for second and higher derivatives (JAX's `jet`).
17. Whole-vector rules: treat `Dot` and `Magnitude` as primitives, not sums of scalars.

Working at run time or in the host:

18. Differentiate in the interpreter only, by running it on dual values.
19. Record a tape of operations and replay it backwards (PyTorch; Dr.Jit records and then compiles).
20. Operator overloading in each host language, using the generated code (Ceres jets as C++ templates).
21. Let the shader do it: `dFdx`, or rebuild the normal from neighbouring depths.
22. An expression tape with one evaluator each for values, gradients and intervals (Fidget, libfive).

From other fields and from extremes:

23. Surveying: measure the slope with four samples at the corners of a tetrahedron, not six along the axes.
24. Accounting: double entry. Every forward rule is posted with its reverse, and an audit checks that the two agree.
25. Ten lines of code: the complex-step method, since the library has `Complex`.
26. A year's work: a differentiable language in the style of Dex, with linearity in the type system.
27. Do nothing except scale the finite-difference step better.
28. Deliberately bad: have a language model write each derivative and trust it. Inverted: let anything propose a
    derivative, and let a law accept it only when it agrees with the original function.

## What decides it

- **One definition or several.** A user writes a function once. A second hand-kept copy will drift.
- **Shaders.** They have no function values, heap or recursion, so derivatives must be resolved at compile time.
- **Exactness against special points.** A finite difference is approximate everywhere and wrong almost nowhere. An
  exact derivative can be NaN at points that people do evaluate.
- **Generality.** Derivatives, intervals and batches look alike in straight-line arithmetic, and differ at every branch.

These remove many ideas early:

| Ideas | Why they stop here |
|---|---|
| 18, 19, 22: run-time designs | They cannot reach shaders. The interpreter could still serve as an independent check of the pass. |
| 20: host overloading | One implementation per language, and WGSL has no user-defined overloads. |
| 21: screen-space derivatives | They need a rasterizer. |
| 25: complex step | A dual number with extra rounding; it breaks on `Abs` and comparisons. |
| 2: generic functions over `IReal` | It leaves the concrete types alone, but a function reaches a carrier only if its points and vectors do too, which leads back to idea 1 or 3. |
| 3: parallel set of types | Idea 1's copies, kept in source. Lifting makes the same copies on demand. |
| 6, 7: only trees, only polynomials | Good special cases that exclude a user's own function. |
| 9: derivative table in the compiler | Same reach as 10, but laws could not check the rules. |
| 11: reverse mode first | Wrong for one to three inputs, and the harder half to build. |
| 16: Taylor series | A later replacement for lifting two or three times. It changes the carrier, not the pass. |
| 23, 27: better finite differences | The fallback if this is not built. Four samples are cheaper than six, and still approximate. |
| 24, 28: audited rules | Kept, as laws. |
| 26: a differentiable language | The generic carrier takes the useful part, linear rules, without a new type system. |

## The contenders

- **A. Lifting, as proposed** (idea 8).
- **B. Scalar-generic library** (1).
- **C. Tangent parameters**: a compiler transform with library rules (10, 17).
- **D. Low-level**: flat representation or Enzyme (13, 14).
- **E. Written gradients and jets**: by hand, or symbolic output checked in (4, 15). Partly built already.
- **F. Lifting with the five changes** (8 with 5, 10, 12 and 17).

| | A. Lifting | B. Generic library | C. Tangent parameters | D. Low-level | E. Written gradients | F. Recommended |
|---|---|---|---|---|---|---|
| Rules live in | library | library | library | compiler or Enzyme | each function | library |
| Checked by | laws on each rule | laws on each rule | laws on each rule | tests of the native output | one law per function | laws on each rule and each whole-function rule |
| Backends | all, once lifted records are ordinary types | all but the shader writers, which skip generic types today | all | native only | all | as A |
| Library signatures | unchanged | nearly all change | unchanged | unchanged | unchanged | unchanged |
| Work to build | medium | large, and paid by every author | medium to large | large (flat) or external (Enzyme) | small each, but one per operation, forever | medium to large |
| Code size | a full second call tree | one copy per scalar used | original kept, tangent code added | after optimization, so smallest | smallest | second tree for the dependent part only |
| Stored lambdas | open question | the stored type must be generic too | could be lifted where created, as F | flat form refuses them | need a stored gradient | lifted where created |
| Kinks and special points | per scalar rule only | per scalar rule only | per function | fixed by the tool | author decides | per function |
| Intervals too | yes, for straight-line code | yes, same limit | no | no | no | yes, same limit |
| Reverse mode later | possible, not planned for | possible with a tape scalar | natural: transpose the tangent code | Enzyme has it | by hand | kept open by the generic carrier |

**B, the generic library.** The ticket rejects it for changing signatures and for losing the mapping from `Vector3D` to
`vec3`. The first reason is decisive: a user's own function over `Number` still could not be differentiated. The second
is weaker than stated. After generics are resolved, `Vector3D<Number>` is a single concrete type that a writer could map
to `vec3`; the shader writers just do not handle generic types yet.

**C, tangent parameters.** This is the strongest rival, and for derivatives alone it is arguably cleaner. The original
values stay in `vec3`, untouched, and the derivative of a `Point3D` is a `Vector3D` without further work. It cannot
express an interval, which has no "original value" to keep. Its best parts, exact dependency tracking and whole-function
rules, can be moved into lifting; lifting's reach cannot be moved into C. If intervals are never wanted, that argument falls
away and C should win, which is why the order of work tests intervals first.

**D, low-level.** The flat representation has lost the overloads that let rules live in the library. It also covers only
part of the language and feeds only the native prototype. Enzyme could add reverse mode there, but only for that one
target, and it must match the LLVM version in use. Whether it works with this repository's Windows tools was not
established: Enzyme's own site could not be reached.

**E, written gradients and jets.** This is the contender with work already done, so it deserves the closest look. A *jet* is
a value with its derivatives. Plato-409 connected gradients to distance fields; plato-410 proposes
`FieldJet3D`, a value with a `Vector3D` gradient, and names its own costs:

- Every distance operator (`UnionDistance`, `SmoothUnionDistance` and the rest) needs a second version for jets, and the
  two must agree for as long as both exist.
- A domain warp, such as a twist, needs the matrix of its derivatives written by hand.
- A function a user wrote this morning gets nothing.

Lifting removes all three. In return, a written gradient is unbeatable for one simple shape: a sphere's is just a
normalized vector. `TpmsNodalGradient` in `stdlib/geometry/lattices.library.plato` already works this way. The
interfaces let both exist, with lifting as the default and a written gradient as the override.

The jet type itself is worth keeping. `FieldJet3D` has the same two fields as the carrier recommended below, so it should
be that carrier under a domain name, not a second type with a second family of operators. Both tickets assume that writing
a field once needs a library generic over its scalar. Lifting does not need that.

## Where lifting is weakest

The rule set is also incomplete, as plato-252 records: when this was written `DualNumber` had no comparison, `Floor`, `Round`
or two-argument arctangent. Comparison matters most, because `Min` and `Max` are built on it and distance fields are built
on them. This counts against lifting's readiness, not its design: the pass cannot handle a single box until the rules
exist. The missing rules are few, since only operations without a Plato body need one.

### 1. It returned NaN where the library is used most

`DistanceToBox` in `stdlib/geometry/implicit-sdf.library.plato` clamps each offset with `Max(0.0)` and takes the
`Magnitude`. At every point inside the box, and on its faces, that is the square root of zero. The rule for `Sqrt` at the time divided the incoming derivative, 0, by twice the root, 0. The result is NaN, which then spreads through the sum.

This was run, not only reasoned: one component of that expression, written by hand with the `DualNumber` rules of that time and
evaluated by the interpreter, gave a NaN derivative. Today's central difference handles these points. So lifting without
a fix would make the box worse, on the very surface where normals are asked for. `DistanceToRoundedBox` has the same form.

**Since fixed.** This document first said that only a rule for `Magnitude` as a whole could repair this. That was wrong. The
`Sqrt` rule now returns zero when the value and its derivative are both zero, which covers this case. JAX documents
the same trap for functions that are defined piecewise.

### 2. It lifts constants

If every `Number` becomes a dual, so do literals, radii and exponents. Three things follow:

- `x.Pow(3.0)` fails to compile. It becomes `Pow(DualNumber, DualNumber)`, and the library has only
  `Pow(x: DualNumber, power: Number)`. The `Multiply`, `Divide` and `Lerp` overloads that take a plain `Number` become
  unreachable in the same way.
- Multiplications by a zero derivative stay in the output. The optimizer passes that fold constants
  leave floating arithmetic alone, and with reason: dropping `x * 0.0` changes the result when `x` is infinite. A shader
  compiler may drop them.
- An infinite constant can spoil a derivative. With `c` infinite, `x / c` has derivative 0, but the rule for two duals
  computes infinity over infinity, which is NaN.

The fix is to track which arguments depend on the input and lift only those. This is called activity analysis. In a pure
language with resolved calls it is a simple forward pass; loops need it repeated until nothing changes.

Exact matching belongs with it. After generics are resolved every call already has a chosen target. The pass should look
for a rule with exactly the lifted parameter types, else lift the target's body, else report an error. Running general
overload resolution again could pick a conversion that silently discards a derivative.

### 3. A gradient takes three passes

`DualNumber` carries one direction, so the gradient at a point in space takes three passes and computes the value three
times. Plato-252 lists a wider carrier as an open question. The answer proposed here is yes, from the start. For each
multiplication in the original function:

| Method | Multiplications | Additions |
|---|---|---|
| Central differences, six evaluations | 6 | 0 |
| Differences at four tetrahedron corners | 4 | 0 |
| `DualNumber`, three passes | 9 | 3 |
| Value with a `Vector3D` derivative, one pass | 7 | 3 |

So fewer evaluations does not mean less work: a lifted evaluation costs more than a plain one. The case for exact derivatives is
accuracy, with no step to tune. A speed gain is possible where a function is dominated by `Sqrt`, `Sin` or `Exp`: the one-pass
form needs one root per root in the original, and a sine and a cosine per sine. (The present rules for `Sqrt` and `Exp` write
the call twice; a local variable removes the repeat.)

Ceres uses the one-pass form and calls it a jet. In Plato it can be one generic type:

```plato
type Dual<T> where T: IAdditive, T: IScalable { Value: Number; Tangent: T; }
```

With `T = Number` it is today's `DualNumber`; with `T = Vector3D` it holds a whole gradient. The rules are the same text. A
throwaway version with `Add`, `Multiply` and `Sqrt` passed the checker and gave the right gradient of a vector's length
in the interpreter, for both choices of `T`. Emitting it was not tried. Shader writers skip generic types, so
the pass must hand them a concrete type for each use.

The bound does more than save typing. A scalar rule that knows only that `T` adds and scales cannot do anything nonlinear to
the derivative. That is the property reverse mode depends on (see below). `IScalable` also includes `Modulo`, which is not
linear, so the bound should be a narrower interface
([stdlib-700](../../tracker/issues/stdlib-700.md)).

### 4. Its rules cannot name what they need

Compiler-691 says the lifted form of a record is never named in the library. Plato-252 considers hand-written dual
overloads for iterative solvers. Most of those take or return points and vectors, so their overloads would have to name exactly
those records.

A *tangent rule* avoids this. It is a function on existing types that takes the inputs and their rates of change, and
returns the rate of change of the result:

```plato
// The rate of change of Magnitude(v) while v moves at rate dv. Zero at the zero vector.
MagnitudeTangent(v: Vector3D, dv: Vector3D): Number
```

It takes one direction, so with a whole-gradient carrier the pass calls it once per axis, and computes the value once. Its
linearity in `dv` is not guaranteed by its type, as it is for the scalar rules, so a law has to check it.

How the compiler links the rule to its function (a name, an annotation) is a syntax decision. The pairing of a type with
the type of its rate is mostly declared already: `Point3D` implements `IOriginBased<Vector3D>`, which inherits
`IDifference<Vector3D>`. Plato-252 asks for that pairing to be written down first, and this interface can be its home.

The same hook covers kinks, solvers (through the implicit function theorem) and lookup tables. Slang and JAX both have
it, which suggests that it is needed early.

### 5. Stored functions

`FunctionSdf3D` holds an opaque function, so a gradient requested later has no body to lift. The body is visible where the
lambda is written. Lift it there, and store value and derivative together. `Union`, `SmoothUnion` and the others then
combine both parts, since they too build a lambda. A function supplied by the host keeps the numeric gradient. This costs
a second stored function per field, and changes a public type or adds a sibling to it. It does not help shaders, which
cannot store functions at all.

### 6. One pass does not serve every carrier

Lifting is general over arithmetic. It is not general over decisions:

| Carrier | `a < b` gives | A branch needs |
|---|---|---|
| Dual | a `Boolean` | nothing new |
| Interval | yes, no or undecided | both sides evaluated and joined, or a refusal |
| Batch | one answer per lane | both sides and a mask; loops run until every lane is done |

For batches, `Boolean` must change type too, and control flow must be rewritten. That is a vectorizer, as in ISPC. It is
better placed at the flat representation, and shaders already run in parallel. A SIMD goal should not shape this pass.

Intervals fit better but have their own limits. `x * x` over [-1, 1] gives [-1, 1], where `Square` gives [0, 1]: the lifted
result is a valid bound but can be too wide to use. A sound bound also needs outward rounding. Keep the pass parametric in
its carrier, but do not claim generality until an interval version of a real distance field gives usable bounds.

## Reverse mode

Plato-252 defers it, and that is right for geometry with one to three inputs. Two points deserve correction:

- *"It needs a record of intermediate values, which the shader targets cannot allocate."* That is true only when the
  record's size is unknown. Slang, a shader language, supports reverse mode by requiring a bound on each loop, and
  allocates for that bound.
- Enzyme is the only route it names. There is another: reverse mode can be derived from forward mode: separate the part of the program that is
  linear in the derivatives, and transpose it. Radul and others report this as a general result, and JAX uses it: one forward
  rule serves both modes. The generic `Dual<T>` keeps the scalar rules in the required form; tangent rules need the law below.

## How to verify it

Four laws, each run on seeded values by the existing harness:

1. Each scalar rule agrees with a central difference. The laws in `stdlib/tests/dual-numbers.laws.plato` do this. They stay away
   from the zero of `Sqrt` and `Abs`, which is where law 4 is needed.
2. The value part of a lifted function equals the original function exactly, bit for bit.
3. Each tangent rule agrees with a central difference and is linear: for rates `a` and `b` and numbers `s` and `t`, the rule at
   `a * s + b * t` equals `s` times the rule at `a` plus `t` times the rule at `b`, within rounding.
4. No derivative is NaN where the value is finite, except at points the library lists. Random inputs seldom hit
   such points by accident, so include the origin, box centres, faces and edges.

## Order of work

1. Two experiments by hand, before any compiler work. Write the box's gradient as lifting would and again with `vec3` tangents, and
   compare the shader output ([compiler-701](../../tracker/issues/compiler-701.md)). Write the box over intervals, and see whether
   its bounds are tight enough to use; the [interval culling report](../reports/interval-culling-2026-12-30.md) has since done
   this by hand, with good results. These decide between this recommendation and contender C.
2. The missing scalar rules with their laws, then `Dual<T>` with a narrower bound.
3. The pass, with dependency tracking and exact matching, on free functions: sphere, box, torus.
4. Tangent rules, before any solver is lifted.
5. Stored functions, lifted where they are created.

## What would change this recommendation

- **To C (tangent parameters):** the shader output for a lifted scene is clearly slower or larger than the same function
  with `vec3` tangents, or the interval experiment fails. Derivatives would then be the only client, and C fits them better.
- **To E (written gradients and jets):** the functions that people differentiate turn out to be a short, stable list of
  library shapes, with no domain warps.
- **To D (Enzyme):** the main need becomes fitting with hundreds of inputs, on the native target only.
- **To dropping change 1 (lift only what depends on the input):** the prototype shows that lifted constants cost nothing after
  the optimizer and the shader compiler have run. The other four changes would remain, and `Pow` would need another answer.
- **To doing less:** finite differences with a scaled step meet the accuracy the 32-bit targets need.

## Decisions for the owner

- **Derivative at a kink.** Default: that of the side the code takes, unless the library has its own rule for the operation.
  `Abs` shows the difference at zero: its body gives 1, its hand-written rule gives 0, and the rule wins.
- **`Floor`, `Round` and conversion to `Integer`.** Default: a compile error, unless the caller marks the value as
  constant. A silent zero is the harder mistake to find. Noise functions need the marker.

## Sources

In this repository: `stdlib/foundation/numbers.library.plato` (dual rules), `stdlib/foundation/algebra.concepts.plato`
(`IDifference`, `IScalable`), [the inlining notes](../optimizer/inlining.md) (floating arithmetic does not fold), and the
READMEs of [FlatIr.Lowering](../../src/Plato.FlatIr.Lowering/README.md),
[LlvmWriter](../../writers/Plato.LlvmWriter/README.md), [GlslWriter](../../writers/Plato.GlslWriter/README.md) and
[WgslWriter](../../writers/Plato.WgslWriter/README.md).

Read for this document:

- Slang, [Automatic differentiation](https://docs.shader-slang.org/en/latest/external/slang/docs/user-guide/07-autodiff.html):
  derivative types, custom derivatives, `no_diff`, bounded loops.
- JAX, [Custom derivative rules](https://docs.jax.dev/en/latest/notebooks/Custom_derivative_rules_for_Python_code.html) and
  [`jet`](https://docs.jax.dev/en/latest/jax.experimental.jet.html).
- Dr.Jit, [Automatic differentiation](https://drjit.readthedocs.io/en/latest/autodiff.html).
- Ceres, [Interfacing with automatic differentiation](https://ceres-solver.readthedocs.io/latest/interfacing_with_autodiff.html).

Seen only as abstracts or search excerpts:

- Radul and others, [You Only Linearize Once](https://arxiv.org/abs/2204.10923): reverse mode as transposed forward mode.
- van den Berg and others, [Forward- or reverse-mode automatic differentiation: what's the difference?](https://arxiv.org/abs/2212.11088):
  dual numbers generalized to any type that adds and scales.
- JAX, [FAQ](https://docs.jax.dev/en/latest/faq.html): NaN gradients in piecewise functions.
- Ceres, [Automatic derivatives](https://ceres-solver.readthedocs.io/latest/automatic_derivatives.html): jets.
- Keeter, [Massively Parallel Rendering of Complex Closed-Form Implicit Surfaces](https://mattkeeter.com/research/mpr) and
  [Fidget](https://docs.rs/crate/fidget/latest): interval and gradient evaluation of one expression.

Statements about Tapenade, Zygote, Dex, ISPC, PyTorch, libfive and the internals of Enzyme are from general knowledge and were
not checked. Halide's automatic differentiation was not examined.
