# Removing captures from STEP attribute readers

This experiment changes the handwritten STEP entity adapter in a scratch
copy of the pinned host. It tests a way to pass stable lambda captures that
could also apply to generated code. It leaves the parser, decoder logic,
meshing library and Plato compiler in place.

The original Numbers, Integers and Refs readers build callbacks that capture
the entity and attribute descriptor for each list. [The candidate](readers.py)
passes those values as arguments to static callbacks. It uses the existing
ToNumber and ToRef methods for flat lists and static lambdas for integer
conversion and nested lists. Token counting, traversal order, reference
resolution and validation are unchanged. This works because the bindings
are stable and the callbacks are invoked synchronously. A compiler must
also account for reassignments, escapes and the cost of copying large values.

## Reproduce

Prepare the [stage worker](README.md) with its pinned STEP corpus and
reference meshes. Run the following from the Plato root in PowerShell.

    $src = 'tools/experiments/BrepReuse/stages'
    python -B "$src/readers.py"
    python -B "$src/reader_pairs.py"
    python -B "$src/reader_report.py"
    python -B "$src/check_readers.py"
    python -B "$src/test_readers.py"

The first command needs a fresh .temp/readers directory. The second
resumes completed pairs there and checks the assembly and input hashes.
Two persistent .NET workers process one file at a time, alternating which
worker goes first by file. Only Ara3D.Step.Entities.dll differs. The workers
use one logical processor and disable tiered compilation. Each file gets
one warmup and three measurements per variant.

Both workers enable STEP_DECODE_PROFILE. The read timer covers occurrence
reader construction, geometry and topology traversal, including calls to
the attribute readers. Commit appends the resulting rows. Shortnames
includes resolving entity types on first access. Internal timers round
to tenths of a millisecond and exclude some overhead. Decoder wall time
includes writing these profiles, so compare within this experiment.
Managed allocations are cumulative bytes. The report selects the middle
decoder time per model and uses all other fields from that same run.

The report requires identical counts of contexts, occurrences, entities,
reached instances and faces. It checks each measured mesh against the
original position and connectivity digest and edge diagnostics. The tests
exercise the pinned entity suite plus missing, empty, invalid and dangling
list inputs. These checks do not prove equality of all intermediate tables.

## Measured results

The [stage totals](readers/summary.csv) sum one representative round per
file. Mode 0 is the original reader and mode 1 passes explicit arguments.
Across 169 models all 1,014 [timed samples](readers/samples.csv) matched
the reference meshes and decoder counts. Both builds passed the same 59
named tests including six additional boundary cases.

| Stage | Original seconds | Candidate seconds | Original GB | Candidate GB |
|---|---:|---:|---:|---:|
| Parse and index | 0.836 | 0.837 | 0.354 | 0.354 |
| Decode | 5.951 | 4.794 | 5.342 | 4.790 |
| Mesh | 23.642 | 23.013 | 51.446 | 51.446 |
| Total | 30.429 | 28.644 | 57.143 | 56.590 |

The [internal timers](readers/profile.csv) put most of the change in
occurrence reading, down from 4.098 to 3.094 seconds. Decoding allocated
less on every input and ran faster on 153. The [per-model results](readers/changes.csv)
include 16 slowdowns. For example, model 123 took 34.59 ms versus 26.19 ms.
Three samples per mode cannot establish whether that difference persists.
The mesher was unchanged, so the decrease in its time should not be counted
as a direct improvement to meshing.
