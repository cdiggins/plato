---
id: compiler-577
title: Generic sums: AGENTS.md says sums are non-generic (CHK306) while stdlib/CONVENTIONS.md says they compile since TKT-443; no shipped generic sum exists to prove the C# flags and the C++ route (plato-brep wants Decided<T>)
type: debt
status: idea
priority: "?"
effort: "?"
risk: "?"
area: compiler
sprint: 
created: 2026-11-28
closed:
links: [plato-brep TKT-1270, plato-brep TKT-1262]
---

`AGENTS.md:189-191` says sums are non-generic (CHK306) and that there is no `Optional<T>`/`Maybe<T>`; `stdlib/CONVENTIONS.md:29-35` and `tracker/decisions/2026-10-23-generic-sums-monomorphize-per-use.md` say generic sums type-check, run and compile since TKT-443. One of them is stale. The only generic sums in the repository are compiler tests (`tests/plato-test-sum/option.plato`); neither the stdlib nor plato-brep declares one, so the C# optimizer flags plato-brep generates with and the C++ route have not been shown on a generic sum in shipped code.

plato-brep has 39 monomorphic copies of `Decided(Value: P) | Undecided(Reason: UndecidedReason)` written because "Plato has no Option<T>" (its `library/00-foundation/foundation-decided.types.plato:4`). Witness to try on both backends with those flags:

```
type Decided<T>
    = Decided(Value: T)
    | Undecided(Reason: Integer);

library DecidedWitness
{
    IsDecided(d: Decided<$T>): Boolean
        => match (d) { Decided(value) => true; Undecided(reason) => false; };
    ValueOr(d: Decided<$T>, fallback: $T): $T
        => match (d) { Decided(value) => value; Undecided(reason) => fallback; };
    Law_DecidedWitness(_: Integer): Boolean
        => Decided<Number>.Decided(1.5).ValueOr(0.0) == 1.5;
}
```

(The constructor spelling in the law is a guess; the test files have the real one.) Ask: correct whichever document is stale, and say whether a stdlib `Maybe<T>` is wanted. The plan on the consumer side is plato-brep TKT-1270.
