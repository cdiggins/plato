"""Compile isolated reference groups with their declared inputs and run the nullary laws."""
import argparse
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

from check import ROOT, check_source_laws

sys.path.insert(0, str(ROOT))
from tools.reference.check_examples import FIXTURES, discover_groups, resolve_inputs


def check_group(bundle, folder, group):
    source = FIXTURES / group
    dependencies = resolve_inputs(source, FIXTURES, ROOT)
    inputs = [p for d in dependencies for p in sorted(d.glob("*.plato"))]
    examples = sorted(source.glob("*.plato"))
    names = [name for path in examples for name in
             re.findall(r"^\s*(Law_Reference\w*)\s*\(\s*\)", path.read_text(encoding="utf8"), re.M)]
    check_source_laws(bundle / "bootstrap.exe", folder, [*inputs, *examples], names, group, closed=True)


def check_groups(bundle, groups):
    failures = []
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        shutil.copy2(bundle / "boot.hpp", folder)
        for group in groups:
            print(f"Checking {group}", flush=True)
            try:
                check_group(bundle, folder, group)
            except subprocess.CalledProcessError as error:
                print(f"{group}: {Path(error.cmd[0]).name} exited with {error.returncode}", file=sys.stderr)
                failures.append(group)
            except subprocess.TimeoutExpired as error:
                print(f"{group}: {Path(error.cmd[0]).name} exceeded {error.timeout}s", file=sys.stderr)
                failures.append(group)
    if failures:
        raise SystemExit(f"Failed reference groups: {', '.join(failures)}")


if __name__ == "__main__":
    available = discover_groups(FIXTURES)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("--group", action="append", choices=available)
    args = parser.parse_args()
    if not available:
        parser.error("No reference groups found")
    check_groups(args.bundle.resolve(), args.group or available)
