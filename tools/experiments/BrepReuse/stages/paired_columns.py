"""Repeat one model with both implementations from the same binary."""
import json
import os
import subprocess
import sys
from statistics import median

from columns import trial
from measure import inputs, root
from report import samples, write


def compare(model_id, trial=trial):
    _, path, expected = next(r for r in inputs() if r[0] == model_id)
    previous = root / ".temp/brep-mesh/corpus/runs.jsonl"
    oracle = next(r for r in map(json.loads, previous.read_text().splitlines()) if r["id"] == model_id)
    rows = []
    env = dict(os.environ, DOTNET_PROCESSOR_COUNT="1", DOTNET_TieredCompilation="0")
    env.pop("STEP_DECODE_PROFILE", None)
    for run, mode in enumerate((0, 1, 1, 0)):
        process = subprocess.run(
            ["dotnet", trial / "worker/Stages.dll"], text=True, encoding="utf8",
            env=dict(env, PLATO_COLUMNS=str(mode)),
            input=f"{model_id}|{path}|{expected}\n", stdout=subprocess.PIPE, check=True)
        result = json.loads(process.stdout)
        result.update(id=model_id, hash=oracle["hash"])
        group = [dict(run=run, mode=mode, **s) for s in samples(result, expected, oracle)]
        rows.extend(group)
        print(run, mode, median(r["mesherMs"] for r in group), flush=True)
    write(f"paired-{model_id}.csv", rows, trial)
    for mode in (0, 1):
        print(mode, {key: median(r[key] for r in rows if r["mode"] == mode)
                     for key in ("parserMs", "decoderMs", "mesherMs", "mesherBytes", "totalMs")})


if __name__ == "__main__":
    compare(int(sys.argv[1]))
