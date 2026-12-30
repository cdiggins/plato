"""Runs the timing program over scene sizes, layouts, targets and ways of culling, and writes one JSON object per line.

    python run.py <output.jsonl> [tiles] [levels] [bounds] [large] [grid] [cells] [cpu]

With no group named, all run. A named group replaces its own lines in the output and leaves the others. Build first
with build.py.
"""
from pathlib import Path
import json
import subprocess
import sys

program = Path(__file__).resolve().parents[2] / ".temp/interval-culling/interval-culling.exe"
output = Path(sys.argv[1])
groups = sys.argv[2:] or ["tiles", "levels", "bounds", "large", "grid", "cells", "cpu"]
known = ["tiles", "levels", "bounds", "large", "grid", "cells", "cpu"]
if set(groups) - set(known):
    sys.exit(f"unknown group: {', '.join(set(groups) - set(known))}. The groups are {', '.join(known)}.")
sizes = [10, 100, 1000, 10000]
layouts = ["spread", "clustered"]

output.parent.mkdir(parents=True, exist_ok=True)
made = []


def run(group, *options):
    line = subprocess.run([str(program), *options], capture_output=True, text=True, check=True).stdout.strip().splitlines()[-1]
    row = {"group": group, **json.loads(line)}
    made.append(json.dumps(row))
    print(group, *options, "->", row.get("speedup", row["culled_ms"]), flush=True)


if "tiles" in groups:
    # Lists for tiles of the picture, on the card at 1920 by 1080. The noise floor marches the whole scene once more,
    # so the largest scene goes without.
    for solids in sizes:
        for layout in layouts:
            run("tiles", "--repeats=9", f"--solids={solids}", f"--layout={layout}", *(["--floor"] if solids <= 1000 else []))
if "levels" in groups:
    # Which levels of tiles pay. The picture is the same, so the whole scene is not marched again.
    for solids in [1000, 10000]:
        for tiles in ["8", "32,8", "128,8", "128,32,8", "128,16", "128,32", "256,64,16,4"]:
            run("levels", "--repeats=9", "--no-plain", f"--solids={solids}", "--layout=spread", f"--tiles={tiles}")
if "bounds" in groups:
    # The tiles' question asked of the ball around each solid and of the solid itself, for the mixed solids and for
    # long thin boxes.
    for shape in ["mixed", "beams"]:
        for solids in [1000, 10000]:
            # Each pair twice, turn about, so that a drift of the machine does not look like a difference.
            for bound in [[], ["--bound=ball"], [], ["--bound=ball"]]:
                run("bounds", "--repeats=9", "--no-plain", f"--shape={shape}", f"--solids={solids}", "--layout=spread", *bound)
if "large" in groups:
    # Past what the whole scene can be marched with in reasonable time.
    for solids in [100000, 1000000]:
        for layout in layouts:
            run("large", "--no-plain", f"--solids={solids}", f"--layout={layout}")
if "grid" in groups:
    # Lists for the cells of a grid in space, which rays other than the eye's can use: without and with a shadow ray.
    for shadows in [[], ["--shadows"]]:
        for solids in sizes:
            for layout in layouts:
                run("grid", "--cull=grid", f"--solids={solids}", f"--layout={layout}", *shadows)
if "cells" in groups:
    # How fine the grid should be.
    for solids in [1000, 10000]:
        for cells in [16, 32, 64, 128]:
            run("cells", "--cull=grid", "--shadows", "--no-plain", f"--solids={solids}", "--layout=spread", f"--grid={cells}")
if "cpu" in groups:
    # The tiles on one thread of the processor, with a sixteenth of the pixels. One thread, because the timings of
    # many threads follow whatever else the machine is doing.
    for solids in sizes:
        for layout in layouts:
            run("cpu", "--target=cpu", "--threads=1", "--columns=480", "--rows=270", "--repeats=3", f"--solids={solids}",
                f"--layout={layout}", *(["--no-plain"] if solids > 1000 else []))

# A group's old lines go only now that its new ones exist.
kept = [line for line in output.read_text().splitlines() if json.loads(line)["group"] not in groups] if output.exists() else []
output.write_text("".join(line + "\n" for line in kept + made))
