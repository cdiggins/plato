# How plato-brep can measure progress in Plato

**Assessment, 20 December 2026.** Adopt [plato-brep](https://github.com/cdiggins/plato-brep/tree/7bacafccf) as the main downstream integration test for the [language strategy](../design/plato-language-strategy.md). Keep the point-transform exercise as the beginner test and the standard library as the broad compatibility test. A CAD specialist's ability to mesh a STEP file tells us little about a newcomer's ability to write a first function.

The mesher turns exact curves, surfaces and topology into triangles. A faster result could simply have omitted faces. Its value as a benchmark comes from the ability to inspect *which* faces were meshed, where their vertices came from and whether the geometry still meets the requested tolerance. The [project scope](https://github.com/cdiggins/plato-brep/blob/7bacafccf/PROJECT.md) covers reading and tessellation. Other workloads are needed for editing solids, GPU programs and applications outside geometry.

## Choose the correct comparison

At consumer revision `7bacafccf`, three different answers to “which Plato?” are legitimate.

| Question | Evidence |
|---|---|
| What produced the C# library? | [Regeneration defaults](https://github.com/cdiggins/plato-brep/blob/7bacafccf/tools/regen-step-brep.ps1) and [generated provenance](https://github.com/cdiggins/plato-brep/blob/7bacafccf/generated/Ara3D.StepBrep/PROVENANCE.txt) agree on Plato `3987b419`, parser `95b56ea4`, library `f74857b02` and .NET SDK 10.0.400. Use this control for C#. |
| What does dependency setup request? | [deps.json](https://github.com/cdiggins/plato-brep/blob/7bacafccf/deps.json) names Plato `61210af2` and Parakeet `278d154e`. The compiler commit itself points to parser `95b56ea4`. Record the actual resolved parser for each run. |
| What is available for integration? | This main checkout began at `7f13bad9`. Local `cpp-opt` at `fda48a51` includes later incremental checking work. See the [work assessment](plato-unfinished-work-2026-12-20.md) for the branch and tracker risks. |

Use [shipped-program.txt](https://github.com/cdiggins/plato-brep/blob/7bacafccf/library/tools/shipped-program.txt) for source selection. It combines foundation and geometry with explicit exclusions and layers 00 through 08. A run over every folder, or a prototype in a later layer, answers a different question.

## A small experiment worth keeping

In [TKT-1271](https://github.com/cdiggins/plato-brep/commit/f74857b02), two shared sorted-array operations replaced six hand-written searches. The [implementation](https://github.com/cdiggins/plato-brep/blob/7bacafccf/library/00-foundation/foundation-integer-capacity.library.plato) also uses an overflow-safe midpoint. Its [laws](https://github.com/cdiggins/plato-brep/blob/7bacafccf/library/00-foundation/foundation-integer-capacity.laws.plato) compare binary search with a linear scan, including duplicates and empty inputs.

I isolated these two files and used the existing Release CLI from the shared checkout. Its build revision is unverified. I changed only the library inputs between trials.

| Foundation supplied to that CLI | Observed result under cpu64i32, differential execution |
|---|---|
| Main checkout | Resolution stopped at the law's call to `Filter`. No laws ran. |
| Entire foundation exported from `3987b419` | C# compilation failed with CS1061 in `BytesText.g.cs(22,69)`. The runtime lacked `FromIntegers` for `IReadOnlyList<Integer>`. This mixed-version failure cannot be attributed to the matched compiler. |
| Main plus only the pinned two-line `Filter` definition in a temporary library | All six parameterless laws passed with zero interpreter/C# mismatches, 27.4 seconds total on this run. This checks finite examples. It proves neither binary search in general nor full consumer compatibility. |

Reproduce from the Plato root with the sibling consumer at the revision above. Run each case separately. The first two failures are useful controls.

```powershell
$root = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
$sample = New-Item -ItemType Directory -Path "$root/search" -Force
Copy-Item ../plato-brep/library/00-foundation/foundation-integer-capacity.*.plato $sample.FullName
$cli = 'src/Plato.CLI/bin/Release/net8.0/Plato.CLI.dll'
$options = @('--laws','--profile=cpu64i32','--differential','--filter=BrepIntegerCapacityLaws')
dotnet $cli run stdlib/foundation $sample.FullName @options
git archive --format=tar -o "$root/pin.tar" 3987b419 stdlib/foundation
tar -xf "$root/pin.tar" -C $root
dotnet $cli run "$root/stdlib/foundation" $sample.FullName @options
$body = Get-Content "$root/stdlib/foundation/primitives.library.plato" | Select-Object -Skip 237 -First 2
@('library FilterProbe {', $body[0], $body[1], '}') | Set-Content "$root/search/filter-probe.plato"
dotnet $cli run stdlib/foundation $sample.FullName @options
```

I also checked every local file against the [expansion manifest](https://github.com/cdiggins/plato-brep/blob/7bacafccf/scripts/mesher-expansion-cases.json). All 12 hashes matched. From the consumer root, `python library/tools/check_generated.py generated/Ara3D.StepBrep` found 19 throwing stubs across 18 listed bodyless names and zero degraded bodies. These names represent existing host obligations. A matching list cannot establish that a host supplies a working implementation. I did not regenerate the library or run full meshing.

## Proposed evaluation, from a small edit to a complete mesh

| Exercise | How to judge progress |
|---|---|
| Give a newcomer and an agent a sorted insertion task without naming the helpers. | Record time to find the operation, repair attempts, invented APIs, duplicated loops and correctness on unseen duplicate and boundary cases. Compare against the point exercise to separate CAD knowledge from tool usability. Hold model, tools and token budget fixed across repeated agent trials. |
| Change a local body, a public signature and an overload used in another layer. Undo each edit. | Measure median and tail feedback time and peak memory. Incremental and clean checks must agree on diagnostics, resolved calls and results after each edit. Include a deliberately broken edit. |
| State the search invariant and test it against an independent scan. | For ascending inputs require an index in [0, length], all earlier values smaller, all later values at least the key. Test rejection of a wrong duplicate rule. A proof also needs a shrinking interval, safe arithmetic and an explicit array model. Report sampled, exhaustive and proved results separately. |
| Regenerate and consume the library. | Reproduce the pinned C# output first. Generate the candidate into an isolated copy, compile the consumer, call it from host tests and compare law verdicts. Track changed public signatures, new stubs and ownership violations. Candidate source differences require review rather than automatic rejection. |
| Mesh a faceted part, a trimmed part and a spline, then run the whole manifest. | Start with `clip`, `servo-horn` and `nurbs-15`. Check expected closure per model, orientation, coverage, face provenance, failed faces and sampled chordal error. Preserve every failure and timeout. Check that repeated runs leave the input unchanged. |

### Decide whether to adopt a compiler revision

1. Establish a reproducible control with the consumer's generation and decoder test groups. Run a candidate with the same source, profile, flags, assets, machine and thread settings. If the candidate rejects a flag, record that incompatibility. Test changed defaults separately.
2. Use the [corpus harness](https://github.com/cdiggins/plato-brep/blob/7bacafccf/tools/step-corpus-harness/README.md) in host mode for face checks. Compare mesh digests for compiler-only changes. Investigate any difference before accepting speed results. A deliberate triangulation change needs a separate geometry review. Sampled error cannot certify a global bound.
3. Alternate control and candidate after warmup. Keep per-model medians, spread, allocations and peak memory. Separate compiler startup, checking, generation, host build, decoding, face meshing and validation. Preserve input hashes, flags, revisions and raw results with each row. Reject speed claims within run-to-run variation or based on fewer completed cases.
4. Promote a revision only when every required case still runs, no new correctness failure appears and the targeted improvement reproduces. Reduce regressions to a small Plato witness using the harness's `extract` command where possible. Add that witness to the fast compiler tests.

**First milestone.** Replay the unmodified search example and the three selected meshes with matched compiler, runtime and library revisions on both sides. Publish the differences before changing the consumer pin. Keep the [documentation audit](plato-documentation-audit-2026-12-20.md) alongside this exercise so the instructions a developer or agent follows are part of the evaluation.
