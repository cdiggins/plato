---
id: compiler-691
title: Lift a function to another kind of number (duals, intervals, batches) as one compiler pass
type: idea
status: idea
priority: "?"
effort: "?"
risk: "?"
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [plato-252, plato-254, plato-255, plato-247]
---

Proposed 2026-12-30 from an evaluation of automatic differentiation (plato-252), accepted by the
user for capture. Untriaged.

## The idea

Several wanted features are the same operation: take a function written over `Number` and run it
over a different carrier, a type that stands in for `Number` and carries extra information.

| Carrier | What the lifted function computes | Ticket |
|---|---|---|
| `DualNumber` (value and derivative) | exact derivatives | [[plato-252]] |
| an interval `[lo, hi]` (interval arithmetic, not the existing `NumberInterval` range type) | bounds that are guaranteed to hold the true result | [[plato-254]] |
| an interval of derivatives | a Lipschitz bound, a limit on how fast the field can change, which gives a safe step for ray marching | both above |
| a fixed-width batch of numbers | the same function over several inputs at once, for SIMD | [[plato-247]] |

Build the operation once in the compiler and let each carrier be an ordinary library type.

## How it would work

The pass runs on the typed intermediate representation (TIR). It recomputes each expression's type
from the concrete argument types as it goes, so it needs no separate pass to resolve generics
first.

1. Given a function, a carrier and the arguments that vary, replace `Number` with the carrier in
   every value that depends on a varying argument, in the function and in everything it calls.
   Constants stay `Number`, so `x.Pow(3.0)` finds `Pow(DualNumber, Number)` and `height == 0.0`
   needs no rule. A function called with different sets of varying arguments gets one version per
   set. Inside a record such as `Vector3D` the replacement is field by field; the
   lifted record is synthesized by the compiler and never named in the library.
2. Resolve overloads again. For each call: use the carrier's overload if the library has one,
   so `Sin(Number)` becomes the carrier's `Sin`, written in Plato; otherwise lift the callee's
   body.
3. An intrinsic, which has no body, with no overload for the carrier is a compile error that
   names the operation. That error is how a user learns a function is not differentiable or not
   boundable.

Two functions of a carrier are known to the compiler by name: the one that makes a carrier from a
constant (`DualConstant`), used where a constant meets a value that varies, and, for a carrier that
can answer, the one that `==` on Numbers becomes (`HasSameValue`).

The rules for each carrier therefore have one home, the library, where laws can check them. The
compiler holds no table of derivatives or interval rules. The output is ordinary TIR, so every
backend and the optimizer see it as they see any other function.

## Prototype

`src/Plato.Compiler/Checking/Lifting/` implements this. Nothing in the pipeline calls it.
`LiftingTests` runs lifted distance functions and stored distance fields in the
interpreter against `NumericGradientAt`, compares second derivatives with closed forms, and its
explicit test `Survey_of_the_library` tries the whole library and groups what is refused by reason.

- **Lifts:** records, generic calls, local variables, loops, recursion, branches, lambdas with an
  expression or a statement body, passed on or stored, and arrays of constants used beside
  varying values.
- **Stored functions** are lifted where they are written. A function that applies a stored function
  to a varying value asks its caller for the lifted form, and the request goes back, through
  combinators such as `SmoothUnion`, to the lambda. The lifted closure returns the value together
  with its derivative, so no second closure is stored beside the plain one, and `FunctionSdf3D`
  keeps its declaration. Lifting a function that makes a field, with no argument varying, gives a
  function that makes the lifted field, which can be stored and evaluated many times.
- **Lifts twice:** a lifted function can be lifted again, which over `DualNumber` gives second
  derivatives, mixed ones included. No new rule is needed.
- **Refuses, by name:** a stored function whose body is not known (one passed to the function being
  lifted, or supplied by the host), sums that hold a `Number`, a varying value put in a field,
  local, parameter, array, branch or result of an interface type, recursive types, and `==` on
  arrays and sums that vary.
- **`==` compares by value** (decided by the owner, 2026-12-30), as `<=` does, and records field by
  field, so a branch takes the side the plain function takes. It is a rule of its own,
  `HasSameValue`, because `==` on `DualNumber` itself compares both fields and hashing relies on
  that. The price: a rule that tests its derivative for zero gets a wrong second derivative
  wherever that derivative passes through zero, and nothing reports it. The `Sqrt` rule had this
  form and was rewritten; a new rule must test the value.
- **A second carrier, `NumberEnclosure`** ([[plato-254]]), needed no change to the pass: a library type,
  its rules, and one line that names them in `NumberCarrier`. `EnclosureTests` lifts branch-free
  distance functions and checks that the bounds hold. What does not carry over is reach: far more of
  the library is refused than for duals, because intervals cannot decide a comparison.
- **Code writers are untried.** A lifted record has no library members, so a writer must supply the
  ones the lifter keeps by shape: `At`, `Count` and `FromComponents`.

## Open questions

- **Surface syntax.** How a caller asks for the lifted function: a compiler-recognized operation
  on a function value, or an annotation on a declaration.
- **`GradientAt` on a field already made.** A `FunctionSdf3D` that reaches a caller as a plain value
  holds a compiled lambda and nothing to lift. Its maker has to be lifted instead, so the compiler must see
  the expression that made it. If a gradient is wanted from any field at run time, the field has to
  store its lifted form too, which changes a public type; that is not decided.
- **What stays unlifted.** Integers, Booleans and indexes stay as they are. A comparison needs
  the carrier to say what it means: a dual compares by its value. The carrier must declare
  `LessThan` as well as `LessThanOrEquals`, because the generic `<` is `a <= b && a != b` and `!=`
  on a record compares every field.
- **Branches on an interval.** A comparison of two intervals can be undecided, so a branch cannot
  be chosen. Straight-line code and `Min`/`Max` lift directly. A function that compares is refused
  today; to lift it, both sides have to be evaluated and joined, which is work for the pass and not
  for a carrier's rules. The pass is general over arithmetic and not yet over branches.
- **Outward rounding.** Done in plain arithmetic for targets that round to nearest; see
  [[plato-254]] for where that fails.
- **Where the pass sits.** After elaboration and before the optimizer passes, so they
  shorten the lifted code. Whether the flat representation (`src/Plato.FlatIr/`) is a better
  place is open: it has no records or overloads left, so step 1 would be unnecessary, but step 2 could no
  longer find the carrier's rules by overload.
- **Code size.** Each lifted function is a second copy of its call tree.

## Suggested staging

1. Dual numbers on functions with no stored lambdas: this is stage 2 of [[plato-252]].
2. Closures and the records that hold them.
3. Intervals on branch-free code, as the second client. A second carrier is the test of whether
   the pass is general or only a differentiation pass with a broad name.
4. Batches, if [[plato-247]] is taken up.

## Related

Robust predicates ([[plato-255]]) use an interval evaluation as their fast filter, so they are a
client of stage 3.
