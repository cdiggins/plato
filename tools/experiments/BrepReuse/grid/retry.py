"""Give only timed-out inputs six minutes, keeping the original checkpoints."""
import json
import shutil
import subprocess

from grid_source import replace_once, work
from run import run


if __name__ == "__main__":
    rows = [json.loads(line) for line in (work / "runs.jsonl").read_text().splitlines()]
    pending = {r["id"] for r in rows if r["status"] == "timeout"}
    if pending:
        target = work / "retry"
        target.mkdir(exist_ok=True)
        shutil.copy(work / "worker/Grid.csproj", target)
        source = (work / "worker/Program.cs").read_text()
        (target / "Program.cs").write_text(replace_once(source, "120000", "360000"))
        subprocess.run(["powershell", "-ExecutionPolicy", "Bypass", "-File",
                        work / "tools/dotnet-build-record.ps1", "-Project", "retry/Grid.csproj",
                        "-TargetName", "retry"], check=True)
        run("retry", pending)
