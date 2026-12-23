"""Run the pinned PlatoBrep solution twice, with one generated method changed."""
from collections import Counter
import json
import os
import shutil
from pathlib import Path
import subprocess
import tempfile
import xml.etree.ElementTree as ET

from prepare import brep, export, root
from variants import direct_index


def test(work, label):
    folder = work / label
    folder.mkdir()
    with (folder / "test.log").open("w") as log:
        run = subprocess.run(["dotnet", "test", "PlatoBrep.sln", "-c", "Release", "-m:1",
                              "--logger", "trx", "--results-directory", folder],
                             cwd=work, stdout=log, stderr=subprocess.STDOUT)
    results = Counter()
    for path in folder.glob("*.trx"):
        for row in ET.parse(path).iterfind(".//{*}UnitTestResult"):
            results[row.get("testName"), row.get("outcome")] += 1
    totals = Counter()
    for (_, outcome), n in results.items():
        totals[outcome] += n
    print(label, totals, flush=True)
    if len(list(folder.glob("*.trx"))) != 4 or not totals["Passed"]:
        raise RuntimeError(f"Incomplete test run, see {folder / 'test.log'}")
    return results, run.returncode


def compare(signature="        public static Number SurfaceOffPiece_c56fe58c(", transform=direct_index):
    work = Path(tempfile.mkdtemp(prefix="step-", dir=root / ".temp"))
    print(work, flush=True)
    export(work, "PlatoBrep.sln", "tests", "library/adapter/fixtures", "library/03-step")
    for relative in ["mesher-expansion/bearing-608.step", "step-samples/steptools-ap214/io1-tc-214.stp"]:
        target = work / "data" / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy(brep / "data" / relative, target)
    corpus = sorted((brep / "data/ublox-benchmark").glob("3D-Step-Models-Library-*"))
    if len(corpus) == 1:
        os.environ.setdefault("STEP_CORPUS", str(corpus[0]))
    path = work / "generated/Ara3D.StepBrep/Generated/CallbackSpecializations.g.cs"
    source = path.read_text()
    start = source.index(signature)
    end = source.index("\n        }", start)
    replacement = transform(source[start:end])
    if replacement == source[start:end]:
        raise ValueError("No change in candidate body")
    before, first = test(work, "before")
    path.write_text(source[:start] + replacement + source[end:])
    after, second = test(work, "after")
    diff = {"removed": list((before - after).elements()), "added": list((after - before).elements())}
    (work / "comparison.json").write_text(json.dumps(diff, indent=2))
    print(diff)
    return first or second or int(before != after)


if __name__ == "__main__":
    (root / ".temp").mkdir(exist_ok=True)
    raise SystemExit(compare())
