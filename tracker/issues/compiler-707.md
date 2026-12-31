---
id: compiler-707
title: A closer overload that returns another type breaks generic callers, and the checker says nothing
type: bug
status: ready
priority: p2
effort: M
risk: med
area: compiler
sprint: 
created: 2026-12-31
closed:
links: [compiler-690]
---

```plato
Weighed(x: IToken, y: IToken): Integer => 1;
Weighed(x: Coin, y: IToken): Number => 2.5;
WeighedOf(x: IToken, y: IToken): Integer => x.Weighed(y);
```

`WeighedOf` is checked with the first `Weighed`. For a coin the program runs the second (compiler-690), which gives a Number where the body was checked for an Integer. The interpreter goes on with 2.5. Generated code would convert it to 2, so the monomorphizer refuses the instance of `WeighedOf`, with the reason (`TirCallChoice.ChangesType`).

One way past that refusal is known from reading the code, and not reproduced: for a coin and a stamp, `TirInliner.BodyFor` puts in the unspecialized body of `WeighedOf`. The inliner then leaves the inner call alone, and the C++ compiler may choose the second `Weighed` and convert.

The program is at fault, so the checker should say so: an overload that is closer for some types must return a type that can stand for the result of the wider one. In the standard library `Compose` on `Motor3D` differs from the one on `IRigid3D` in this way, so decide first whether that is an error, or only a call of the wider one from a generic body.

## Done means
- [ ] The checker reports the program above at the second `Weighed` or at the call.
- [ ] The standard library passes, or its exceptions are named here.
