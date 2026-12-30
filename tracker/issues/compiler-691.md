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

One function of the carrier is known to the compiler by name: the one that makes a carrier from a
constant (`DualConstant`), used where a constant meets a value that varies.

The rules for each carrier therefore have one home, the library, where laws can check them. The
compiler holds no table of derivatives or interval rules. The output is ordinary TIR, so every
backend and the optimizer see it as they see any other function.

## Prototype

`src/Plato.Compiler/Checking/Lifting/` implements this for functions with no stored function
values. Nothing in the pipeline calls it. `LiftingTests` runs lifted distance functions in the
interpreter against `NumericGradientAt`, and its explicit test `Survey_of_the_library` tries the
whole library and groups what is refused by reason.

- **Lifts:** records, generic calls, local variables, loops, recursion, branches, and lambdas
  passed straight to a call, including ones that capture a varying value.
- **Refuses, by name:** stored function values, sums that hold a `Number`, lambdas with a statement
  body, stored arrays of constants used beside varying values, a varying value put in a
  field, local, parameter or result of an interface type, recursive types, and `==` on values that vary.
- **Code writers are untried.** A lifted record has no library members, so a writer must supply the
  ones the lifter keeps by shape: `At`, `Count` and `FromComponents`.

## Open questions

- **Surface syntax.** How a caller asks for the lifted function: a compiler-recognized operation
  on a function value, or an annotation on a declaration.
- **Stored function values.** A type such as `FunctionSdf3D` holds an opaque lambda. Lifting it
  means lifting the closure and the record that stores it.
- **What stays unlifted.** Integers, Booleans and indexes stay as they are. A comparison needs
  the carrier to say what it means: a dual compares by its value. The carrier must declare
  `LessThan` as well as `LessThanOrEquals`, because the generic `<` is `a <= b && a != b` and `!=`
  on a record compares every field.
- **Branches on an interval.** A comparison of two intervals can be undecided, so a branch cannot
  be chosen. Straight-line code and `Min`/`Max`/select lift directly; loops and general branches
  need both sides evaluated and joined, or a refusal. This is the hardest case and decides how
  general the facility can honestly claim to be.
- **Outward rounding.** A guaranteed interval needs each bound rounded away from the result.
  Shader targets give no control over rounding; see [[plato-254]].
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
