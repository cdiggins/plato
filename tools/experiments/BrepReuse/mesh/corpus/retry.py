"""Retry input paths that did not reach the parser under a verified ASCII alias."""
import hashlib
import json
import os
import subprocess
import tempfile
import time
from pathlib import Path

from run import dll, work


def recover(records, inventory):
    for row in records:
        if row["status"] != "FileNotFoundException":
            continue
        path = inventory[row["hash"]]
        if str(path).isascii():
            continue
        stamp = hashlib.sha256(dll.read_bytes() + (dll.parent / "Ara3D.StepBrep.dll").read_bytes()).hexdigest()
        if row["stamp"] != stamp:
            raise ValueError("Changed worker")
        checkpoint = work / f"retry-{row['hash']}.json"
        if checkpoint.exists():
            retry = json.loads(checkpoint.read_text())
            if retry["stamp"] != stamp:
                raise ValueError("Stale retry")
        else:
            with tempfile.TemporaryDirectory(dir=work) as folder:
                alias = Path(folder) / "input.step"
                alias.write_bytes(path.read_bytes())
                if hashlib.sha256(alias.read_bytes()).hexdigest() != row["hash"]:
                    raise ValueError("Changed STEP contents")
                start = time.monotonic()
                process = subprocess.run(["dotnet", dll, "90"], input=str(alias) + "\n", text=True,
                                         stdout=subprocess.PIPE, encoding="utf8",
                                         env=dict(os.environ, DOTNET_TieredCompilation="0", DOTNET_PROCESSOR_COUNT="1"))
                retry = json.loads(process.stdout) if process.stdout else {"status": f"exit{process.returncode}"}
                retry.update(stamp=stamp, elapsed=round(time.monotonic() - start, 2))
                checkpoint.write_text(json.dumps(retry))
        print("Filename retry", row["id"], retry["status"])
        row.update(retry)
