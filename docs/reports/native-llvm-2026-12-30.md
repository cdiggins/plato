# Compiling Plato to native code without C++

Plato can now reach native code through a flat low-level form and LLVM, with no C++ in between
([Plato.LlvmWriter](../../writers/Plato.LlvmWriter/README.md)). It is a prototype for part of the language. Three goals
were set for it, compared with the C++ that Plato generates today:

| Goal | Verdict | In short |
|---|---|---|
| Compile in a tenth of the time | **Missed** | One batch at a time, the native part of a clean build takes a tenth to a quarter of the time of whole C++, and up to about a third of that of pruned C++. With several at once the lead is smaller. A whole build, with Plato's own time, takes about a quarter to a half when clean. After an edit it can take longer than with `cl`. |
| Run at least as fast | **Not met for every function** | Two of seven functions are faster, among them the ray marcher by 9% to 30%. One is probably slower, by about a fifth. Four are not settled. |
| Give identical results | **Met against clang** | No number differs in 3.6 million calls for each pass list. `cl` differs in one function, by its own mistake. The interpreter differs in one, where the new path does what the C++ does and which is right is undecided. |

**These times come from a machine that other work kept about 90% busy.** The paths took turns, so that they
suffered alike, but single times vary by a factor of two and more. Read the ratios as rough. A rerun on an idle machine
is needed before anyone relies on a difference below about 30%.

## What was measured

| Program | What it does | Timed functions |
|---|---|---|
| statistics | sums and maps over 10,000 numbers, and a loop | `Variance`, `Standardized`, `CubicArea` |
| marcher | the ray marcher of [`demos/webgpu-raymarcher`](../../demos/webgpu-raymarcher/): arithmetic on small records | `PixelColor` |
| denoiser | the denoiser of [`demos/webgpu-raytracer`](../../demos/webgpu-raytracer/): reads arrays of records | `Smoothed`, `FirstEstimate`, `Carried` |

- **The new path** runs LLVM 19.1.0 (`opt`, then `llc`) with a short list of passes, and with LLVM's own `-O2` list to compare.
- **The C++ path** is `Plato.CppWriter` with `--cpp --profile=cpu64i32`, compiled by clang (24.0.0git, `-O2 -ffp-contract=off`) and by
  Microsoft's `cl` (toolset 14.51, `/O2 /fp:precise`). *Whole* is what the writer gives by default. *Pruned* leaves out what the timed
  functions do not need.
- **Both** target plain x86-64 and use Microsoft's linker.
- **The machine** has an Intel Core Ultra 7 155H with 22 logical processors, Windows 11 and .NET 8.
- **Rounds:** five builds for statistics, and three for marcher and denoiser. Times are medians, with the range in brackets.
- **Source:** commit bb696cbd.

Things to know when reading the numbers:

- clang and the new path have different versions of LLVM.
- Plato's `Hash(Integer)` was renamed for all paths, because its C++ does not compile (compiler-682).
- "One at a time" means one batch at a time. `opt` and `llc` are two processes that overlap a little.
- All timed calls go through a small C function, whose cost is in every number.

To repeat it (see the README for the tools), compare the results and measure three builds and one session of calls:

```powershell
dotnet run -c Release --project tools/benchmarks/native -- all --calls=full --runs=3
```

The five builds of statistics, and each further session of calls:

```powershell
dotnet run -c Release --project tools/benchmarks/native -- times --program=statistics --runs=5 --skip=calls
```

```powershell
dotnet run -c Release --project tools/benchmarks/native -- times --skip=builds
```

## Where C++ build time goes

Seconds as the compilers report them, for whole programs, in a run apart from the timed ones.

| Program | clang front end | optimizer | code generation | Front end's share | `cl` front end | optimizer and code generation | Front end's share |
|---|---:|---:|---:|---:|---:|---:|---:|
| statistics | 8.8 | 0.4 | 0.2 | 94% | 4.3 | 1.8 | 70% |
| marcher | 13.9 | 0.4 | 0.5 | 94% | 5.1 | 1.6 | 77% |
| denoiser | 9.1 | 1.1 | 0.9 | 82% | 4.6 | 3.0 | 61% |

The front end is well over half, so dropping C++ was the right thing to go for. It is not enough alone. For the denoiser, what clang does
after its front end already takes more than a tenth of the time, and for `cl` this holds for every program.

## Compile time

The native part is compiling and linking, in seconds.

| Clean build, one at a time | New path | clang | Times faster | `cl` | Times faster |
|---|---:|---:|---:|---:|---:|
| statistics | 1.0 (0.7 to 1.8) | 9.4 (7.3 to 16.2) | 9.1 | 7.4 (5.6 to 16.8) | 7.1 |
| marcher | 2.6 (1.8 to 5.3) | 25.3 (9.6 to 213.6) | 9.8 | 10.9 (7.1 to 19.7) | 4.2 |
| denoiser | 3.5 (1.0 to 9.6) | 17.7 (11.6 to 40.4) | 5.1 | 22.6 (7.3 to 31.8) | 6.5 |

The fastest round of each suffers least from other work. By those, the new path is 9.8, 5.4 and 11.8 times faster than clang, and
7.4, 4.0 and 7.4 times faster than `cl`.

| Clean build, several at once | New path | clang | Times faster | `cl` | Times faster |
|---|---:|---:|---:|---:|---:|
| statistics | 2.1 (0.5 to 2.9) | 5.1 (2.7 to 8.7) | 2.4 | 3.3 (2.0 to 6.0) | 1.6 |
| marcher | 2.2 (0.8 to 2.3) | 13.1 (3.5 to 32.2) | 6.0 | 4.5 (3.9 to 4.8) | 2.0 |
| denoiser | 2.2 (0.7 to 2.6) | 5.1 (3.9 to 7.6) | 2.4 | 7.9 (4.1 to 8.3) | 3.6 |

Several at once gains C++ more, because it has three large files to share out. The new path has little left to share, and
no processor was free.

| One function edited | Functions compiled again | New path | clang | Times faster | `cl` | Times faster |
|---|---:|---:|---:|---:|---:|---:|
| statistics | 2 of 6 | 1.1 (0.6 to 1.7) | 5.2 (3.7 to 6.8) | 4.6 | 3.8 (2.8 to 5.6) | 3.3 |
| marcher | 10 of 29 | 1.7 (1.6 to 5.4) | 7.7 (4.8 to 8.9) | 4.6 | 3.4 (2.5 to 6.9) | 2.1 |
| denoiser | 2 of 24 | 1.4 (0.8 to 2.3) | 5.7 (5.2 to 5.8) | 4.2 | 6.7 (4.5 to 8.1) | 4.9 |

The C++ path compiles again only the files whose text changed. All paths ran several at once here. With nothing changed, the native part of
the new path takes 0.02 to 0.11 s, which finds the finished library by its key. The C++ path was not timed for that case.

**Pruned C++ is the closer comparison**, because the new path too compiles only what the timed functions need. One at a time, the lead over
clang is then 13.5 times for statistics, 5.8 for marcher and 2.7 for denoiser. Over `cl` it is 7.2, 4.5 and 3.0 times.

**With Plato's own time.** Plato starts, checks, and lowers or writes C++, in about 3 to 9 s here on either path. That makes a
whole clean build, one at a time:

| | New path | clang | `cl` |
|---|---:|---:|---:|
| statistics | 5.0 | 18.9 | 11.7 |
| marcher | 7.1 | 29.8 | 20.9 |
| denoiser | 12.0 | 22.4 | 28.3 |

Whole builds after one edit, and with nothing changed:

| | New path, edit | clang, edit | `cl`, edit | New path, nothing changed |
|---|---:|---:|---:|---:|
| statistics | 5.6 | 12.1 | 6.8 | 3.7 |
| marcher | 9.4 | 12.1 | 6.4 | 3.0 |
| denoiser | 6.8 | 9.2 | 10.0 | 5.5 |

For marcher, the edit takes longer on the new path than with `cl`, by the median and by the fastest round (5.7 against 4.6 s). Even if LLVM
took no time, Plato's own time would keep a whole build above a tenth.

**Nothing here speaks for the short list of passes.** With LLVM's `-O2` list, the native part of the same clean builds took 0.9, 1.9 and 2.9 s, which
is less than with the short list for all three programs, though within the noise. `Standardized` also ran faster with it in every session.

## Run time

Nanoseconds for a call. Each function was timed in three sessions of 15 rounds. The first number is the median of the three medians, the
second the fastest round.

| Function | New path | New path, `-O2` list | clang | `cl` |
|---|---:|---:|---:|---:|
| `PixelColor` | 16,048 / 9,708 | 16,034 / 10,475 | 21,123 / 13,514 | 22,113 / 13,181 |
| `FirstEstimate` | 205 / 144 | 200 / 160 | 218 / 183 | 290 / 238 |
| `CubicArea` | 3,542 / 1,656 | 3,809 / 1,616 | 3,312 / 1,786 | 3,952 / 1,796 |
| `Variance` | 18,692 / 13,430 | 19,181 / 12,981 | 20,787 / 13,133 | 18,749 / 13,227 |
| `Smoothed` | 515 / 367 | 478 / 368 | 515 / 364 | 510 / 386 |
| `Standardized` | 40,049 / 24,016 | 35,636 / 23,886 | 37,052 / 24,966 | 34,291 / 25,244 |
| `Carried` | 189 / 129 | 184 / 129 | 178 / 119 | 203 / 132 |

- `PixelColor` is faster than the better C++ compiler in every session, by 30%, 9% and 24%.
- `FirstEstimate` is ahead by the median and by the fastest round, by 6% and 21%.
- `Standardized` is probably slower. Its median is behind the better C++ compiler in every session, by 20%, 17% and 23%. The cause was not looked for. The
  `-O2` list is closer, so the short list may lack a pass that this function needs.
- `Carried`, `CubicArea`, `Smoothed` and `Variance` are not settled: which path is ahead changes with the session or the measure.

## Accuracy

Every function that takes and returns data was called with generated arguments, among them 0, -0, infinities, NaN, denormal and very
large numbers. All 64 bits of each result were compared.

| Program | Functions | Calls against the interpreter | Against each C++ compiler |
|---|---:|---:|---:|
| statistics | 34 | 17,550 | 590,000 |
| marcher | 58 | 31,380 | 1,052,000 |
| denoiser | 107 | 59,640 | 1,996,000 |

The short list and the `-O2` list gave the same numeric differences. For either list they are:

| Where | Times | Cause |
|---|---:|---|
| `Abs(-0)` against `cl` | 74 in each program | `cl` turns `0.0 <= x ? x : -x` into an absolute value and gives 0. The interpreter, clang and the new path give -0, which is right. |
| `BinOf` against the interpreter | 8 in the denoiser | A NaN becomes an integer: the smallest one in the interpreter, 0 in C++ and the new path (compiler-684). |

- **Elementary functions:** no last-bit difference between .NET and the C runtime showed up in `sin`, `cos`, `exp` or `pow`.
- **NaN:** its sign or payload differed in a further 2 to 549 calls for each combination of program, passes and compiler. IEEE 754 leaves these bits
  open. The functions are `Around`, `Dot`, `Drop`, `LensBlur`, `NormalAt`, `OffPlane`, `RayThrough`, `Smoothed`, `SphereVertex`, `ThroughGlass` and `VertexAt`.
- **Not compared:** `BuildTree` and `Thread` of the denoiser. They use a `Buffer`, which the new path refuses.

The work also found wrong results in today's C++. The shared inliner can take a less specific overload than the interpreter runs, without an
error (compiler-690). The new path refuses such calls.

## What is covered

Numbers, integers, booleans, records, arrays, conditionals, loops, calls, lambdas and the usual array functions. Not covered, among
others: sum types, strings, lists, buffers and integer division. The
[lowering's README](../../src/Plato.FlatIr.Lowering/README.md#what-it-covers) has the list. Whatever is not covered stops the build with its name.
No whole standard library was compiled, so how far the subset reaches is unknown.

## What would change the verdicts

- **Compile time.** First shorten Plato's own time, the largest part of most builds here: keep the compiler running between builds, and reuse
  what did not change (compiler-689). Then call LLVM in process, since starting `opt`, `llc` and the linker is a fixed cost of each build
  (compiler-686). Whether both reach a tenth was not tested.
- **Run time.** Time the calls on an idle machine, and find out what slows `Standardized`. Use the `-O2` list until a shorter one proves itself (compiler-695).
- **Coverage.** Lists and buffers come first, because the denoiser needs them (compiler-685).
