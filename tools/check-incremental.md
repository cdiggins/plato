# Check incremental law execution

Use [check-incremental.py](check-incremental.py) with Python 3.11+, .NET and a candidate
that includes the navigation CLI's `bodybench` command. Point it at the source root
used for the Release build so the compiler and its foundation library agree.

```powershell
python tools/check-incremental.py --root .temp/wave1/src/fda48a51
```

If the build lives elsewhere, also pass `--cli <path-to-Plato.Navigation.CLI.dll>`.
The default is `src/Plato.Navigation.CLI/bin/Release/net8.0/Plato.Navigation.CLI.dll`
under the specified root. The script creates and removes its own temporary files.
It prints each run and returns a failing exit code for missing or unexpected results.

## What a passing run establishes

The interpreter checks both LF and CRLF copies of a library and a separate file of laws.
It compares incremental execution with a second runner that recompiles after edits.
The profile is `cpu64i32`, with type checking enabled for changed files.

- The initial laws pass. The unchanged check reuses the parsed files.
- Changing the generic function's result breaks both callers. Undo restores both.
  These two steps must use body replacement.
- Adding an integer-array overload before the generic function changes one verdict.
  Removing it restores both. Both declaration changes must trigger a full compilation.
- An unresolved call must name `AbsentProbe` on line 3 of `checks.plato`. The two
  runners compare errors at this step. No elaborated program exists to compare.
  Undo must recover both passing laws.
- Swapping the caller declarations and undoing that swap both force recompilation.
  The script matches the declarations without line terminators and checks restoration
  against the original bytes, including line endings.

The checker examines law counts and fallback reasons in addition to the comparison
verdict. If the CLI output format changes, inspect the actual steps before changing
the parser. A run with an empty filter result cannot establish equivalence.

## Integration check on 20 December 2026

For [plato-585](../tracker/issues/plato-585.md), the fresh `fda48a51` navigation DLL
(SHA-256 prefix `E5F90F00A8B40093`) passed all steps for both line endings. The
intentional failures and the unresolved call were observed, and every undo recovered.
This check covers interpreter state and the CLI's comparison of elaborated program
text. It excludes generated C# and editor reference positions. The separate NUnit
fixture in [compiler-584](../tracker/issues/compiler-584.md) still matches a literal
LF after a semicolon. Passing this exercise does not fix that candidate-only test.

The [isolated merge simulation](../docs/reports/plato-integration-preflight-2026-12-20.md)
was repeated using `bf3a251a` and `fda48a51`. Only `tracker/DONE.md` conflicted.
Placing main's plato-580 and plato-579 closure rows ahead of the candidate rows preserved
both histories. Running `python tools/track.py index` on the temporary merged tracker
reproduced the merged backlog byte for byte. The resolved tree fingerprint was
`e3910d9c60c77941ef04e130424b13928a0825d0`. It differed from the candidate only in
documentation, tools and the tracker. The test used the candidate build. No merge
commit or permanent Git object was created.
