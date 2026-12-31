---
id: compiler-708
title: C#, Rust and TypeScript write a call whose overload the open argument types do not decide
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
Painted(x: IToken, p: IInk): Integer => 1;
Painted(x: IToken, p: RedInk): Integer => 2;
Paint(x: IToken, p: IInk): Integer => x.Painted(p);
```

In `Paint` made for a coin the type of `p` is still open, so the call keeps the first `Painted`. The interpreter gives 2 for a red ink. The C++ writer makes a template, which chooses for the type of the argument. C# binds a call for the declared types, so it is expected to give 1, without a message. Found by reading while reviewing compiler-690, and not reproduced: first compile the example with the C# writer. Rust and TypeScript are to be checked too.

`Monomorphizer.SpecializeCall` knows when the types do not decide (`OverloadChoice.TryCloser` is false) and keeps the callee, because inlining may settle the types later. Record such calls, and let the writers for languages that bind early refuse those that are left, or make the function for each type of the open argument.

## Done means
- [ ] The example runs on the C# backend and gives what the interpreter gives, or is refused with a message.
- [ ] Rust and TypeScript: the same.
