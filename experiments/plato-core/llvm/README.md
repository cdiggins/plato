# LLVM IR from the bootstrapped compiler

A printer, written in Plato, that turns the bootstrapped compiler's checked core form into LLVM IR.
It stands beside the [C++ printer](../cpp) and reads the same program, so the two can be compared.

In a C++17 developer shell, with the Release CLI built as the [parent folder](../README.md) describes:

```
python experiments/plato-core/llvm/build.py .temp/corellvm
python experiments/plato-core/llvm/check_llvm.py .temp/corellvm
.temp/corellvm/corellvm.exe input.plato output.ll
```

With an output that ends in `.cpp` it prints C++ instead. With `--serve` it stays running, reads lines of
`input<TAB>output`, and answers each with `ok <microseconds>` or `error <message>`.
`measure.py` times rebuilds against the C# compiler's native path.

## What it takes

Integers, Booleans, characters, records, sums, matches, branches, loops, calls, recursion, and reading arrays of integers
or records. A bad index, a division by zero, and an overflowing division stop the program with a trap.

It refuses, naming the place, whatever needs memory of its own or a type parameter: text, builders, array literals,
arrays of characters, and generic functions. The core form has no floating-point numbers, so neither does this.

## How it works

- `facts` finds, for each node, how LLVM represents it, and what is refused.
- `sharing` refuses a node with two parents, because a node is written where its parent uses it.
- `values` writes expressions, and `functions` writes statements, functions and the module.

A record or sum is a flat array of 32-bit slots. An array is a pointer and a count. Locals live in stack slots, which
LLVM's first passes turn into registers. The functions are named `CoreFn0`, `CoreFn1` and so on, in source order,
as in the C++. `corellvm.exe` itself is still built from C++ that the C# CLI prints.
