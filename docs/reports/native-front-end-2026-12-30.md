# Plato's own time in a native build

A build through LLVM ([Plato.LlvmWriter](../../writers/Plato.LlvmWriter/README.md)) spent more time in Plato than in LLVM
(see the [first report](native-llvm-2026-12-30.md)). This is where that time went, and what
compiler-689 (Plato's own time dominates a small native build) did about it.

## Answer

| Build | Plato's own time before | Now | Now, with `--watch` |
|---|---:|---:|---:|
| One function edited | 2.3 to 5.0 s | 1.8 to 3.8 s | **0.6 to 3.1 s** |
| Nothing changed | 3.4 to 4.8 s | **0.3 to 1.2 s** | nothing to build |
| Edit taken back | | | **0.1 s** |

Each range covers the medians of the three benchmark programs, and with `--watch` of two edits each. **The machine was 99 to 100% busy with other work**, and single
builds took ten times the median and more. So the gain is certain only where nothing changed or an edit was taken back. For an edit, the fastest rounds suffer least
from other work: 1.8 to 3.8 s before, 1.3 to 2.0 s now, and 0.3 to 0.9 s with `--watch`.

## Where the time went

One process ran the front end several times on the ray marcher (3 files, about 400 lines), at a quieter moment. Milliseconds:

| | Parse | Resolve names | Check types | Prepare lowering | Lower | All |
|---|---:|---:|---:|---:|---:|---:|
| First time | 441 | 88 | 70 | 239 | 235 | 1,073 |
| Second to eighth time | 152 to 242 | 5 to 9 | 18 to 35 | 3 to 8 | 21 to 32 | 200 to 315 |

- **Most of a first run is .NET compiling Plato's compiler.** The same work takes less than a third of the time once it has run.
- **Most of a later parse was waste.** Before each parse on several threads, Plato asked the grammar for all its 196 rules, and the grammar builds each again when it is
  read: 135 to 160 ms every time, and 230 to 280 ms in a new process, where the native path did it twice. Parsing one of these files takes about 5 to 20 ms.
- **The rest is short.** Resolving, checking and lowering the whole program again takes about 60 ms in a process that has done it before.

## What was done

1. **The grammar's rules are made once in a process**, and only those that parsing can reach. All Plato commands gain from this, not only native builds.
2. **A record on disk leads from a program to its library.** It is found by a hash of the source texts, the roots, the compiler and the tools. An
   unchanged program is not even parsed.
3. **`build --watch` keeps the compiler running** and builds after each save. Files that did not change stay parsed.

Checked and lowered functions are not reused one by one. That would save at most the 60 ms above, and a mistake in it would give wrong code. compiler-699 says when
to look at it again.

Compiling Plato's assemblies ahead of time (ReadyToRun) was tried too. In three pairs of first runs it cut the time .NET spent compiling by 61 to 74%, but
all processor time by 1 to 25% only. It was not adopted.

## All times

Seconds, as the median of five rounds, with the range in brackets. Old and new took turns.

| Program | Build | Before, all | Before, Plato | Now, all | Now, Plato |
|---|---|---:|---:|---:|---:|
| statistics | clean | 6.7 (3.8 to 11.6) | 5.6 | 4.6 (3.2 to 48.8) | 3.1 |
| marcher | clean | 6.4 (3.9 to 21.0) | 5.2 | 6.0 (4.3 to 24.1) | 4.7 |
| denoiser | clean | 4.3 (2.6 to 35.4) | 3.8 | 7.6 (3.4 to 54.6) | 3.2 |
| statistics | one edit | 5.9 (4.0 to 27.3) | 5.0 | 4.3 (2.7 to 8.1) | 3.1 |
| marcher | one edit | 6.7 (5.5 to 41.5) | 4.2 | 5.6 (3.5 to 24.8) | 3.8 |
| denoiser | one edit | 4.4 (2.3 to 65.8) | 2.3 | 2.3 (1.8 to 64.1) | 1.8 |
| statistics | nothing changed | 4.8 (2.8 to 48.3) | 4.8 | 0.6 (0.4 to 4.4) | 0.6 |
| marcher | nothing changed | 3.6 (2.9 to 22.8) | 3.5 | 1.2 (0.4 to 3.1) | 1.2 |
| denoiser | nothing changed | 3.4 (2.0 to 48.1) | 3.4 | 0.3 (0.3 to 5.4) | 0.3 |

With `--watch`, from just before the save to the report of the library:

| Program | First edit, all | Plato | Second edit, all | Plato | Edit taken back |
|---|---:|---:|---:|---:|---:|
| statistics | 2.0 (1.6 to 2.7) | 0.8 | 2.3 (1.5 to 5.1) | 0.9 | 0.09 |
| marcher | 4.3 (2.3 to 12.4) | 1.5 | 6.5 (1.8 to 12.4) | 3.1 | 0.08 |
| denoiser | 2.4 (0.9 to 31.0) | 0.6 | 2.0 (0.7 to 21.0) | 1.2 | 0.07 |

The machine and tools are those of the first report. "Before" is commit 6c4557ef. The short list of passes was used.

## Results stay the same

- The accuracy tests compare every function of the benchmark programs with the interpreter bit by bit, and pass.
- A kept compiler gives the library of a fresh one after each of two edits, and lowers the marcher to the same text three times in a row.
- A mistake in the program, a failed tool and a lost library leave no wrong record behind.

## What is left

**LLVM and the linker are now more than half of a watched edit** for statistics and the marcher: 0.6 to 3.4 s over all watched edits, most of it starting three processes on a full machine. Calling LLVM in process
(compiler-686) comes next. Whether an edit then takes a tenth of the time of a C++ build was not shown.

An idle machine is needed for times that can be compared closely. `times --skip=calls` in `tools/benchmarks/native` now measures watched edits as well.
