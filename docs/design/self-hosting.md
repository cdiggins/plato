# Source processing for a Plato compiler and interpreter

[stdlib-589](../../tracker/issues/stdlib-589.md) covers source byte processing.
[compiler-588](../../tracker/issues/compiler-588.md) covers recovery from malformed sum declarations.
The experiments below are [a proposal for review](../../tracker/issues/plato-590.md).
They do not authorize new syntax, a runtime redesign or a change to source file policy.

## What a scanner can use

On main before the C++ integration (`e1282057`), the interpreter and C# indexed
UTF-16 code units, while the C++ CPU prelude indexed bytes. The integrated
`cpp-opt` revision (`fda48a51`) brings UTF-16 views to that CPU target. See
[the CPU string representation](../../writers/Plato.CppWriter/prelude/plato_core.hpp)
and [the byte view](../../writers/Plato.CppWriter/prelude/plato_bytes.hpp).
This comparison concerns the host CPU profile only.

Keep the original UTF-8 source as `Bytes`. Store half-open byte ranges in tokens.
Check [ValidUtf8PrefixLength](../../stdlib/foundation/utf8.library.plato) before
scanning. A result below the view length points at the start of the first malformed
or incomplete sequence. Add the view's base offset for a file diagnostic. A byte
order mark passes validation. Whether to skip it belongs to the scanner.
The [ASCII predicates](../../stdlib/foundation/ascii.library.plato) operate on the
integer returned by `At`. They define an ASCII identifier subset and leave Unicode
identifier rules open. ASCII punctuation cannot occur inside a valid multibyte sequence.

For example, in `a😀b` the offset of `b` is 5 bytes, 3 UTF-16 code units or
2 Unicode scalars. Keep display columns separate from all three. A slice that
cuts a scalar needs validation even if the original file was valid.
`ToText` widens each byte as Latin-1. `ToBytes` takes each code unit's low byte.
Neither converts UTF-8. The CPU host's `StringFromUtf8` aborts on malformed input,
and `StringToUtf8` replaces isolated surrogates. A compiler needs recoverable
diagnostics before calling a partial conversion.

## Migration options

- **Explicit codecs first.** Preserve ordinal comparison, indexing, substring,
  literal emission and host signatures. Offer checked UTF-8 decode and encode
  alongside Latin-1 conversion. Return the failing byte or code-unit offset.
  Test embedded NUL, supplementary scalars, unpaired surrogates and malformed
  input. Round-trip valid scalars without normalization.
- **Validated views if repeated validation matters.** Retain byte offsets and
  validate once at the boundary. Require proof that construction and slicing
  preserve scalar boundaries. A public wrapper around arbitrary bytes alone
  cannot establish that invariant.
- **Changing String would require a separate decision.** Define indexing,
  ordering, hashing, character width, unpaired surrogates, literal escaping and
  host interoperability together. Compare old and new programs on non-ASCII
  inputs before selecting a versioning and migration policy. UTF-8 storage
  alone does not specify any of these semantics.

## Proposed independent experiments

Start with explicit result values and output construction in parallel.
Use the same fixtures on the interpreter, generated C# and generated C++ CPU.
Each row names the evidence needed before a dependent change.

| Work | Existing support and dependency | Acceptance |
| --- | --- | --- |
| Library error handling | [Generic sums](../../tracker/decisions/2026-10-23-generic-sums-monomorphize-per-use.md) and exhaustive match already exist. Extend the [generic sum experiment](../../tracker/issues/compiler-577.md) with a result carrying a value or a diagnostic. | Instantiate different success and error types together. Chain two reads, retain the first failure and its offset, and show the second read never runs on failure. |
| Library output | Start with a local affine list, freeze once and use `FromCharacters` or `FromIntegers`. Reuse number parsing and shortest formatting. | Escape quotes, backslashes, controls and non-ASCII text for a named target. Round-trip output through its reader. Check integer limits and growth in copied bytes as input doubles. |
| Collections | [IMap and ISet](../../stdlib/foundation/collections.concepts.plato) describe operations. Resolve [concrete dictionary semantics](../../tracker/issues/plato-381.md) using an explicit missing-key result. | Compare insert, overwrite, remove and lookup against a linear reference. Force hash collisions and growth. Verify set membership and duplicate handling independently of iteration order. |
| Interning | Use byte equality after a hash match, with a table of stable typed symbol indices. Start after keyed lookup works. | Equal slices from different buffers share an ID. Distinct colliding spellings survive growth. Specify who retains the bytes before discarding a file. |
| Indexed syntax | Use distinct node and symbol indices, arrays of sum values and [packed child rows](../../stdlib/foundation/collections-jagged.types.plato). Construct a fixture independently of parsing. | Reject invalid indices and cycles. Traverse a deep expression without host recursion. Compare interpretation with emitted C++ on a conditional whose unchosen branch would fail. |
| CPU lifetime | Host storage backs wrapped bytes. Static literals survive resets. Arena storage expires on reset, rollback past allocation or thread exit. Views inherit their backing lifetime. | Copy retained text, byte buffers and nested array contents into owned storage before reset or thread transfer. Verify the copies afterwards and repeat with a second compilation. Never probe freed views. |

## Language decisions after the experiments

Keep [builder ownership](../affine-types.md) explicit. First pass immutable state
between functions and rebind each local builder on update. Test that aliasing,
use after freeze and inconsistent ownership across branches are detected.
If this prevents practical state transfer, specify consumption on every return
path before considering user-defined unique records.

Compare any proposed error propagation operator with the explicit match.
Require single evaluation, identical first-error behavior, compatible error
types and no lost builder on early return. Keep the existing
[indexed tables proposal](indexed-tables-language-proposal.md) separate.
Only investigate recursive indirection for an example the table representation
cannot reasonably express. That experiment needs finite layouts, a lifetime
model, and defined equality and traversal for sharing and cycles.

## Reproduce the source checks

Run from the repository root. Include the other shipping tiers because the law
folder also contains geometry and graphics clients.

```powershell
dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation stdlib/geometry stdlib/graphics stdlib/tests --laws --filter=Law_SourceAscii,Law_SourceUtf8,Law_SourceEncoding --profile=cpu64i32 --differential
dotnet test tests/PlatoTests -c Release --filter "FullyQualifiedName~DuplicateSumCaseTests|FullyQualifiedName~SumTypeCheckingTests"
```

The differential runner compares the interpreter and C#. For native execution,
run this in a Visual Studio x64 developer shell from the repository root.
Each witness is a parameterless Boolean function. A missing root, a link
failure or a false return must fail the check.

```powershell
$work = New-Item -Type Directory (Join-Path .temp ([guid]::NewGuid()))
$inputs = New-Item -Type Directory (Join-Path $work laws)
$output = New-Item -Type Directory (Join-Path $work cpu)
Copy-Item stdlib/tests/ascii.laws.plato,stdlib/tests/utf8.laws.plato,stdlib/tests/text.laws.plato $inputs
$roots = Get-ChildItem "$inputs/*.plato" | Select-String ' (Law_Source\w+)\(' |
    ForEach-Object { $_.Matches[0].Groups[1].Value }
if (!$roots) { throw "No source laws found" }
dotnet run --project src/Plato.CLI -c Release -- stdlib/foundation $inputs --cpp --profile=cpu64i32 "--cpp-roots=$($roots -join ',')" "--out=$output"
if ($LASTEXITCODE) { throw "Generation failed" }
Push-Location $output
try {
    $calls = ($roots | ForEach-Object { "plato::$_()" }) -join ' && '
    '#include "plato_types.hpp"', '#include "plato_functions.hpp"', "int main(){return $calls ? 0 : 1;}" |
        Set-Content check.cpp -Encoding ascii
    cl /EHsc /bigobj /std:c++17 /Gy check.cpp plato_functions_*.cpp plato_strings.cpp /link /OPT:REF
    if ($LASTEXITCODE) { throw "Compilation failed" }
    .\check.exe
    if ($LASTEXITCODE) { throw "Source law failed" }
} finally {
    Pop-Location
}
```
