# Check the Plato-BRep baseline

Run from the Plato root on Windows with Python 3.11+, Git, Windows PowerShell and the
.NET SDK recorded by the consumer. Use a trusted sibling checkout at `../plato-brep`
or pass `--brep PATH`. The tool runs that checkout's scripts. Its pinned sources,
compiler submodule, SDK dependency and complete expansion corpus must already be
available locally. See the consumer README for setup.

```powershell
python tools/bench-brep.py
python tools/bench-brep.py --case clip --case servo-horn --case nurbs-15
```

The first command checks for local edits to the consumer inputs, compares the actual
`-ProvenanceOnly` resolution with the checked-in C# provenance, runs the consumer's
throwing-stub check and verifies every expansion file against its manifest hash.
The dependency manifest and C# generation script can intentionally pin different
compiler revisions. The JSON records both. This checks generation inputs only.
Full parity requires regenerating and comparing the emitted files separately.

The second command also runs the prebuilt Release `net8.0` corpus harness once per
selected case in a fresh process and temporary directory. Use `--harness PATH` for
another DLL or `--timeout SECONDS` to change the per-case limit. The checks require
all faces meshed, no reported failures, consistent orientation, manifold edges,
closed shells, closure where requested and the harness's sampled contract check.
The tool neither rebuilds nor downloads anything.

Redirect stdout to retain the JSON and check `$LASTEXITCODE` immediately. Zero
means every requested check passed. Results include harness DLL hashes and raw
mesh summaries. Treat timings as smoke observations. A prebuilt harness can
predate the recorded source. For compiler comparisons, build the host separately
from each verified revision and keep those build records with the results.
See the [evaluation protocol](../docs/reports/plato-brep-language-assessment-2026-12-20.md).
