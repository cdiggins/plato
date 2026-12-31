# LLVM IR from the compiler written in Plato

The bootstrapped compiler ([experiments/plato-core](../../experiments/plato-core/README.md)) is the Plato compiler
written in Plato. It printed only C++. It now also [prints LLVM IR](../../experiments/plato-core/llvm/README.md) for the
part of the language that needs neither text, generic functions nor arrays of its own. This report compares the time to
rebuild after one edit with the C# compiler's native path ([Plato.LlvmWriter](../../writers/Plato.LlvmWriter/README.md)).

**Plato's own share of a rebuild falls from seconds to between 10 and 430 milliseconds. The whole rebuild is about twice
as fast at 10 functions, about a third shorter at 100, and slower at 400**, because the new route has no
function cache and gives LLVM the whole program again.

## Results

Median milliseconds from saving the edit to a linked library, with the range. "Kept" means that the compiler
stays running between builds.

| Functions | Compiler | Whole rebuild | Before LLVM | LLVM and link |
|---:|---|---:|---:|---:|
| 10 | C#, kept | 4,144 (4,115 to 10,734) | 1,732 (1,090 to 4,993) | 2,778 |
| 10 | bootstrapped, kept | 1,808 (1,491 to 4,464) | 10 (10 to 15) | 1,793 |
| 100 | C#, kept | 4,272 (3,780 to 4,383) | 2,125 (1,847 to 2,630) | 1,791 |
| 100 | bootstrapped, kept | 2,952 (2,059 to 3,068) | 113 (37 to 166) | 2,902 |
| 400 | C#, kept | 10,575 (4,235 to 21,565) | 5,626 (2,862 to 15,776) | 4,871 |
| 400 | bootstrapped, kept | 13,514 (13,094 to 15,927) | 429 (76 to 553) | 13,086 |

Started afresh for each build:

| Functions | C# | bootstrapped | bootstrapped, through C++ and `cl` (kept) |
|---:|---:|---:|---:|
| 10 | 13,242 (8,954 to 35,820) | 1,522 (1,222 to 3,226) | 14,767 (4,839 to 44,770) |
| 100 | 9,208 (7,939 to 14,668) | 3,811 (3,379 to 4,520) | 16,883 (15,302 to 19,656) |
| 400 | 11,319 (7,144 to 15,347) | 16,628 (8,335 to 28,281) | 175,319 (67,958 to 198,704) |

## How far to trust them

- Three rounds each, on a machine that was slow and busy all day. Single times vary by a factor of two and more. The
  difference before LLVM is far larger than that. The whole-rebuild order at 400 functions is not settled: the ranges overlap.
- The medians of the columns are taken separately, so they do not add up.
- The two compilers do different work before LLVM. The C# one also reads a small core library, checks the full language, and
  hashes each function for its cache. It leaves printing the IR out of that column. The bootstrapped one checks a small subset,
  and its column includes printing.
- The C# folder watch also waits for the files to be still, which only the whole time includes.
- The program is generated: one record, one loop, one choice and integer arithmetic in every pair of functions.
- The C# tool was built on 2026-12-30, before the fix to the inliner's choice of overload (compiler-690).

## Correctness

One test program was printed as C++ and as LLVM IR by the same compiler, and both were linked into one executable. All
93,530 calls agreed. An index before or after an array, a division by zero and an overflowing division each stop the
program. Four unsupported programs are refused with a message, and four of the 13 existing examples compile.

## What follows

The fast route needs both halves: the bootstrapped compiler's short time before LLVM, and the C# compiler's function
cache after it. Neither alone keeps a rebuild short as a program grows.

Coverage limits this route more than speed does. The core form has no floating-point numbers, so none
of the programs of the [first LLVM report](native-llvm-2026-12-30.md), such as the ray marcher, can take it yet.

Reproduce with `experiments/plato-core/llvm/measure.py`.
