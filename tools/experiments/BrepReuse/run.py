"""Run from any directory with the sibling plato-brep checkout available."""
import csv
import os
from pathlib import Path
from statistics import median
import subprocess
import sys

here = Path(__file__).resolve().parent
root = here.parents[2]
scratch = root / ".temp/brep-reuse"
revision = "0fe961250d01e6f69ab2057105b4aa3c0413fb0f"


def summarize(path):
    with path.open(encoding="utf-8-sig") as stream:
        rows = list(csv.DictReader(stream))
    variants = ["capture", "cached", "generated", "nested", "rolling", "cell", "control", "rollingCell"]
    print(path, *variants)
    for n in ("4", "8", "32"):
        group = [r for r in rows if r["size"] == n]
        assert len(group) == 16 * len(variants)
        for i in range(16):
            batch = {r["variant"]: r for r in group if int(r["round"]) == i}
            for names in (variants[:5], variants[5:]):
                assert len({batch[name]["checksum"] for name in names}) == 1
        print(n, *(round(median(float(r["nsPerCall"]) for r in group if r["variant"] == name), 1)
                   for name in variants))


def run(*args, **kwargs):
    subprocess.run(args, cwd=here, check=True, **kwargs)


if __name__ == "__main__":
    if "--summary" in sys.argv:
        for name in ("default", "untiered"):
            summarize(here / f"{name}.csv")
        sys.exit()

    scratch.mkdir(parents=True, exist_ok=True)
    archive = scratch / "input.tar"
    run("git", "-C", root.parent / "plato-brep", "archive", "-o", archive, revision,
        "generated/Ara3D.StepBrep", "Directory.Build.props")
    run("tar", "-xf", archive, "-C", scratch)
    run(sys.executable, "cells.py")
    for name in ("default", "untiered"):
        env = os.environ.copy()
        env.pop("DOTNET_TieredCompilation", None)
        if name == "untiered":
            env["DOTNET_TieredCompilation"] = "0"
        output = scratch / f"{name}.csv"
        with output.open("w") as stream:
            run("dotnet", "run", "-c", "Release", "--no-launch-profile",
                *(["--no-build"] if name == "untiered" else []), env=env, stdout=stream)
        summarize(output)
