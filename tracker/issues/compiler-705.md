---
id: compiler-705
title: The default C++ and CUDA target leaves number limits and Hash unmapped, and Round ignores its digits
type: bug
status: idea
priority: p3
effort: S
risk: low
area: compiler
sprint: 
created: 2026-12-30
closed:
links: [writers/Plato.CppWriter/CppWriter.cs, tracker/issues/compiler-694.md]
---

Found 2026-12-30 while fixing compiler-694 (no mapping for `Sin`, `Cos`, `ToInteger`). Untriaged.

## What is wrong

With `--cuda` or the default `--cpp`, the standard library's intrinsics (`stdlib/foundation/intrinsics.library.plato`)
that are still listed under "Skipped: intrinsic without a CUDA mapping" are:

- `Number.MinValue`, `Number.MaxValue`, `Number.Epsilon`. `Number` is `float` in these dialects and `double` in the
  C# runtime, so which limits to write is a decision, not a lookup.
- `Number.Hash` and `Integer.Hash`. The writer already has `plato::hash_float` for its generated `GetHashCode`;
  whether `Hash` must give the same bits as the C# runtime is undecided.
- The text functions (`Substring`, `NumberFromText`, `NumberToShortestString` and the like) and `Count` and `At` of
  the vector types.

Two mappings that exist differ from the C# runtime at the edges:

- `Number.Round(digits)` is written `roundf(x)` and ignores `digits`.
- `ShiftLeft` and `ShiftRight` by a negative count or by 32 or more are undefined in C++; C# masks the count.
  `ToInteger` of a NaN or of a value outside the range of `int` is likewise undefined.

## Cost

Every function that reaches an unmapped intrinsic is left out of the output, with exit code 0. `Round` with digits
gives a different number from every other target.

## Done means

- [ ] The limits and `Hash` are mapped, or a decision records why not.
- [ ] `Round` honours `digits`, with a test that compares it to the interpreter.
