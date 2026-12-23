"""Profile one process per STEP input, then compare balanced groups of mesh runs."""
import json
import os
import statistics
import subprocess
import sys

from prepare import brep, host, work

samples = brep / "data/step-samples"
inputs = ["steptools-ap203/bull.stp", "occt/linkrods.step", "steptools-ap203/moon_buggy_asm.stp",
          "u-blox/SHO/NORA-B101.step", "steptools-ap203/block.stp"]
exe = host / "bin/Release/net8.0/step-corpus-harness.dll"


def run(path, rounds, modes):
    selected = list(map(int, modes.split(",")))
    if len(set(selected)) != 3 or len(selected) != 3 or not set(selected) <= set(range(6)):
        raise ValueError("Select three distinct modes from 0 through 5")
    out = work / f"{path.stem}-{rounds}-{modes}.jsonl"
    with out.open("w") as stream:
        subprocess.run(["dotnet", exe, path, str(rounds), modes], stdout=stream, check=True, timeout=240,
                       env=dict(os.environ, DOTNET_TieredCompilation="0", DOTNET_PROCESSOR_COUNT="1"))
    rows = [json.loads(line) for line in out.read_text().splitlines()]
    assert len(rows) == 1 + rounds * 3
    profile = rows[0]
    counts = profile["counts"]
    widths = {k:v for k,v in counts.items() if k.startswith("width:")}
    print(path.name, profile["digest"]["Vertices"], profile["failures"], profile["check"], widths,
          sorted(counts.items(), key=lambda pair: -pair[1])[:8], flush=True)
    for mode in selected:
        timed = [r for r in rows if r["round"] >= 1 and r["mode"] == mode]
        if timed:
            print(mode, statistics.median(r["ms"] for r in timed),
                  statistics.median(r["bytes"] for r in timed), flush=True)


if __name__ == "__main__":
    for name in sys.argv[3:] or inputs:
        run(samples / name, int(sys.argv[1]), sys.argv[2])
