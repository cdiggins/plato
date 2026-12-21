# Fresh STEP mesher validation

**20 December 2026.** A fresh Release build of the committed C# for
[plato-brep at 7bacafccf](https://github.com/cdiggins/plato-brep/tree/7bacafccf)
meshed all 785 faces across the 12 files in its expansion manifest. Each file passed
the host's sampled contract check. This exercises a consumer of generated Plato code
independently of the pre-existing harness in the sibling checkout. A second
fresh host using Plato candidate `fda48a51` reproduced every mesh digest after
a private refresh of two dependency lock files. Those changes need review before
the consumer can adopt this revision.

## What was held fixed

The control uses the C# generator's Plato revision `3987b419`, library revision
`f74857b02`, Parakeet `95b56ea4`, SDK `98a90590`, .NET SDK 10.0.400, the
`cpu64i32` number profile and the script's default flags. The host used the consumer's
local pinned SDK package feed and MeshKernel source at `047670a7`. The manifest's
Plato dependency `61210af2` is separate from the script's C# pin. See the
[comparison design](plato-brep-language-assessment-2026-12-20.md).

The Release host built from a clean Git export with zero warnings and errors in
117.81 seconds of MSBuild time. A separate HTML status refresh in the archived
build recorder encountered a legacy text encoding error after writing the build
log and JSON. The measurements below come from the harness.

## Control observations

The [baseline tool](../../tools/bench-brep.md) checked the C# provenance and all
manifest hashes. It found 19 stubs representing 18 known host obligation names and
zero degraded bodies. The table retains the full-manifest run, one fresh process
per model. Timings are individual observations while other builds ran. The harness
reports the sampled contract duration separately from `TotalMs`.

| Model | Faces meshed | Mesh digest | Total ms | Contract ms | Allocated bytes |
|---|---:|---|---:|---:|---:|
| bearing-608 | 14 | `19202E02EB559867` | 955.8 | 24.3 | 6,629,056 |
| battery-aa | 12 | `C4B7AF4EB1B394A0` | 1012.6 | 65.6 | 2,918,048 |
| servo-horn | 22 | `B4C938FEAB163363` | 2890.7 | 62.4 | 25,405,736 |
| stepper-bracket | 43 | `3864168F4FFA51E7` | 1455.2 | 37.4 | 12,135,336 |
| concrete-canal | 12 | `0C7ADC0643CE61CF` | 1066.2 | 26.6 | 1,581,952 |
| led-5mm | 25 | `596912BA5B94F369` | 1760.4 | 42.7 | 5,106,608 |
| shower-pad | 23 | `E1BBA1F4CF6F7CAB` | 1942.1 | 126.1 | 38,134,888 |
| motor-mini | 7 | `8BA318DD44753252` | 1431.6 | 29.1 | 1,237,128 |
| as1-ac-small | 62 | `B4FD51A60F9F3ED1` | 1422.7 | 123.6 | 21,235,944 |
| schenkel | 409 | `D1C642E4A1D6BEC3` | 2031.8 | 143.1 | 185,374,416 |
| nurbs-15 | 1 | `7AB63D8D293AB5E8` | 712.9 | 12.6 | 63,864 |
| clip | 155 | `257E514382FE8E1A` | 682.7 | 125.0 | 10,006,200 |

The harness checks paired edge direction and the requested shell closure. The
manifest allows an open surface for `nurbs-15`. The sampled contract reported an
excused case on each of `stepper-bracket`, `concrete-canal`, `schenkel` and
`clip`. These results establish the harness's checks, without proving a global
distance bound or every property of the STEP pipeline.

## Regeneration and candidate constraints

I ran the consumer's [regeneration script](https://github.com/cdiggins/plato-brep/blob/7bacafccf/tools/regen-step-brep.ps1)
with the pinned compiler into a fresh output directory. It finished writing at
170.3 seconds, including compiler preparation. Comparing paths and SHA-256 digests
against the control export found all 1,806 generated and 14 runtime C# files
byte-identical. The provenance file also matched exactly.

The local candidate `fda48a51` initially stopped at locked restore with
`NU1004: The project reference plato.cppwriter has changed.` It drops the C++
writer's reference to the C# writer. Refreshing the restore locks with the
consumer's `regen-compiler.ps1 -UpdateLocks` in a private copy removed that edge in
`Plato.CLI.json` and `Plato.CppWriter.json`. The package versions stayed fixed.
A consumer update must include the reviewed lock changes with the compiler pin.
The sibling repository and its pins were left unchanged.

With the private lock refresh, candidate regeneration succeeded in 124.9 seconds.
**Every generated and runtime C# file matched the control byte for byte.**
Only `PROVENANCE.txt` changed, identifying the candidate and the new compiler
closure. Both compiler builds used the same .NET SDK and parser. The control
build ran with one logical processor exposed to .NET and the candidate with four,
so their wall times do not measure a compiler speedup.

The candidate host compiled in 78.00 seconds with zero warnings and errors. I
joined both fresh runs by case ID and checked that the manifest and model hashes
matched. All 12 candidate runs passed. The digest, topology checks, failures,
sampled contract text, boundary classification, edge counts, face counts and
meshed face counts agreed for every row. Six locally built DLLs differed at the
byte level across the separate build paths. The byte identity above refers to
**C# source**. This assessment did not test the C++ output or run the full
consumer test suite.

The [earlier search experiment](plato-brep-language-assessment-2026-12-20.md)
now runs with the original source. I copied only `foundation-integer-capacity.*.plato`
from the consumer's `library/00-foundation` into an empty directory. With each
regeneration cache's own Release CLI and foundation directory, all six laws passed
with zero interpreter/C# mismatches in 6.9 seconds for the control and 6.4 seconds
for the candidate. Neither run needed a replacement `Filter`. The examples are
finite and leave the universal search invariant open.

```powershell
dotnet $cli run $foundation $sample --laws --profile=cpu64i32 --differential --filter=BrepIntegerCapacityLaws
```

## Repeat the comparison

Use Windows and the SDK above. From Plato, prepare separate empty output folders
for the control and candidate. Export the consumer at `7bacafccf` into each with
`git archive`, including its build files, `deps.json`, `src`, `generated` and
`tools`. In each export create `deps/.deps-root`, export the pinned
`bim-open-data` into `deps/bim-open-data` and copy the pinned SDK package feed
under `deps/ara3d-sdk-packages/<SDK commit>`. The consumer's Git checkout remains
the source for committed library layers. Point `$control` and `$candidate` at
the two absolute export paths and `$cache` at a private compiler cache.

```powershell
$consumer = (Resolve-Path ../plato-brep).Path
$plato = (Get-Location).Path
$sdk = "$consumer/deps/ara3d-sdk"
$sdkPin = (Get-Content "$consumer/deps.json" -Raw | ConvertFrom-Json).'ara3d-sdk'.commit
$inputs = @{ PlatoRoot = $plato; SdkRoot = $sdk; LibraryRoot = "$consumer/library"
             LibraryCommit = '7bacafccf'; CompilerCacheRoot = $cache }
& "$control/tools/regen-step-brep.ps1" @inputs -PlatoCommit 3987b419 -OutputRoot "$control/repro"
& "$candidate/tools/regen-compiler.ps1" -PlatoRoot $plato -PlatoCommit fda48a51 -SdkRoot $sdk -SdkCommit $sdkPin -CacheRoot $cache -UpdateLocks
git diff --no-index "$control/tools/compiler-locks" "$candidate/tools/compiler-locks"
```

Review the lock diff. Compare `$control/repro` against the exported C# project's
`Generated`, `Intrinsics` and `PROVENANCE.txt` before running the candidate.
The next command replaces only the generated files inside the private candidate
export. Use a fresh log target for each build and stop on any failed command.

```powershell
& "$candidate/tools/regen-step-brep.ps1" @inputs -PlatoCommit fda48a51 -OutputRoot "$candidate/generated/Ara3D.StepBrep"
$cases = (Get-Content "$consumer/scripts/mesher-expansion-cases.json" -Raw | ConvertFrom-Json).cases
$selection = foreach ($case in $cases) { '--case'; $case.id }
foreach ($root in @($control, $candidate)) {
    $project = "$root/tools/step-corpus-harness"
    powershell -File tools/dotnet-build-record.ps1 -Project "$project/StepCorpusHarness.csproj" -TargetName "brep-$(Split-Path $root -Leaf)"
    if ($LASTEXITCODE) { throw 'Host build failed' }
    python tools/bench-brep.py --harness "$project/bin/Release/net8.0/step-corpus-harness.dll" @selection --timeout 45 > "$root/corpus.json"
    if ($LASTEXITCODE) { throw 'Review corpus.json for failures' }
}
```

The tool checks the sibling checkout as a control on both runs. Associate each
JSON file with its export's own provenance and harness hashes. Compare by case ID
and preserve missing or failed rows. Use repeated alternating runs under identical
resource limits before drawing any performance conclusion.
