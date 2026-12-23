"""Retest all previous decoder slowdowns without decoder profiling."""
import argparse
import csv
import json
from statistics import median

from build import here, root
from measure import inputs
from reader_pairs import run
from readers import trial
from report import samples, write


def recheck(output):
    with (here / "readers/changes.csv").open() as stream:
        selected = {int(r["id"]) for r in csv.DictReader(stream) if float(r["savedPct"]) < 0}
    oracle = {r["id"]: r for r in map(json.loads, (root / ".temp/brep-mesh/corpus/runs.jsonl").read_text().splitlines())}
    expected = {i: digest for i, _, digest in inputs()}
    rows, stamps = [], set()
    for block, reverse in enumerate([False, True, True, False]):
        folder = output / str(block)
        folder.mkdir(parents=True, exist_ok=True)
        run(folder, selected, reverse, profile=False)
        pairs = list(map(json.loads, (folder / "pairs.jsonl").read_text().splitlines()))
        if sorted(r["id"] for r in pairs) != sorted(selected):
            raise ValueError("Unexpected selection")
        for k, pair in enumerate(pairs):
            i = pair["id"]
            stamps.add(pair["stamp"])
            if pair["first"] != (k + int(reverse)) % 2 or len(pair["results"]) != 2:
                raise ValueError("Unexpected pair order or size")
            for mode, result in enumerate(pair["results"]):
                if result["profile"]:
                    raise ValueError("Decoder profiling was enabled")
                checked = samples(dict(result, id=i, hash=pair["hash"]), expected[i], oracle[i])
                rows.extend(dict(block=block, mode=mode, first=pair["first"], **r) for r in checked)
    if len(stamps) != 1:
        raise ValueError("Mixed builds")
    write("samples.csv", rows, output)
    changes = []
    for i in sorted(selected):
        group = [r for r in rows if r["id"] == i]
        if len({r["entities"] for r in group}) != 1:
            raise ValueError("Changed entity count")
        def middle(field, mode, block=None):
            return median(r[field] for r in group if r["mode"] == mode and (block is None or r["block"] == block))
        values = dict(id=i)
        for key in ("parserMs", "decoderMs", "mesherMs", "decoderBytes"):
            values[key + "Before"], values[key + "After"] = round(middle(key, 0), 6), round(middle(key, 1), 6)
        values["blocksFaster"] = sum(middle("decoderMs", 1, b) < middle("decoderMs", 0, b) for b in range(4))
        values["savedPct"] = round(100 * (1 - middle("decoderMs", 1) / middle("decoderMs", 0)), 3)
        changes.append(values)
    write("changes.csv", changes, output)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", type=int, default=1, help="Use a new number to repeat instead of resuming")
    recheck(trial / f"unprofiled-{parser.parse_args().run}")
