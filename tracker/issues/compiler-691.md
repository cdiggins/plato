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

The pass runs on the typed intermediate representation (TIR) after generics are resolved, so
there is no dispatch left to reason about.

1. Given a function and a carrier, replace `Number` with the carrier throughout the function and
   everything it calls. Inside a record such as `Vector3D` the replacement is field by field; the
   lifted record is synthesized by the compiler and never named in the library.
2. Resolve overloads again. For each call: use the carrier's overload if the library has one,
   so `Sin(Number)` becomes the carrier's `Sin`, written in Plato; otherwise lift the callee's
   body.
3. An intrinsic, which has no body, with no overload for the carrier is a compile error that
   names the operation. That error is how a user learns a function is not differentiable or not
   boundable.

The rules for each carrier therefore have one home, the library, where laws can check them. The
compiler holds no table of derivatives or interval rules. The output is ordinary TIR, so every
backend and the optimizer see it as they see any other function.

## Open questions

- **Surface syntax.** How a caller asks for the lifted function: a compiler-recognized operation
  on a function value, or an annotation on a declaration.
- **Stored function values.** A type such as `FunctionSdf3D` holds an opaque lambda. Lifting it
  means lifting the closure and the record that stores it.
- **What stays unlifted.** Integers, Booleans and indexes stay as they are. A comparison needs
  the carrier to say what it means: a dual compares by its value.
- **Branches on an interval.** A comparison of two intervals can be undecided, so a branch cannot
  be chosen. Straight-line code and `Min`/`Max`/select lift directly; loops and general branches
  need both sides evaluated and joined, or a refusal. This is the hardest case and decides how
  general the facility can honestly claim to be.
- **Outward rounding.** A guaranteed interval needs each bound rounded away from the result.
  Shader targets give no control over rounding; see [[plato-254]].
- **Where the pass sits.** After generics are resolved and before the optimizer passes, so they
  shorten the lifted code. Whether the flat representation (`src/Plato.FlatIr/`) is a better
  place is open: it has no records or overloads left, so step 1 would be unnecessary, but step 2 could no
  longer find the carrier's rules by overload.
- **Code size.** Each lifted function is a second copy of its call tree.

## Suggested staging

1. Dual numbers on functions with no stored lambdas: this is the first stage of [[plato-252]].
2. Closures and the records that hold them.
3. Intervals on branch-free code, as the second client. A second carrier is the test of whether
   the pass is general or only a differentiation pass with a broad name.
4. Batches, if [[plato-247]] is taken up.

## Related

Robust predicates ([[plato-255]]) use an interval evaluation as their fast filter, so they are a
client of stage 3.
