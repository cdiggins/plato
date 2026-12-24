"""Compare the parser change with duplicate control workers on Windows."""
import ctypes as ct
from ctypes import wintypes as wt
import json
from statistics import median
from time import perf_counter_ns

from measure import inputs
from reader_pairs import run
from report import samples, write
from separators import trial, assembly, workers, root


def request_cost(pid):
    # Query the worker, not the Python process waiting for it.
    api = ct.WinDLL("kernel32", use_last_error=True)
    api.OpenProcess.restype = wt.HANDLE
    handle = wt.HANDLE(api.OpenProcess(0x1000, False, pid))  # PROCESS_QUERY_LIMITED_INFORMATION
    if not handle:
        raise ct.WinError(ct.get_last_error())
    try:
        created, exited, kernel, user, cycles = (ct.c_ulonglong() for _ in range(5))
        if not api.GetProcessTimes(handle, ct.byref(created), ct.byref(exited),
                                   ct.byref(kernel), ct.byref(user)):
            raise ct.WinError(ct.get_last_error())
        if not api.QueryProcessCycleTime(handle, ct.byref(cycles)):
            raise ct.WinError(ct.get_last_error())
        return dict(cpuMs=(kernel.value + user.value) / 10000, cycles=cycles.value,
                    wallMs=perf_counter_ns() / 1e6)
    finally:
        api.CloseHandle(handle)


def compare(selected, output):
    expected = {i: digest for i, _, digest in inputs() if i in selected}
    oracle = {r["id"]: r for r in map(json.loads, (root / ".temp/brep-mesh/corpus/runs.jsonl").read_text().splitlines())}
    control, candidate = workers()
    rows, requests = [], []
    counts = {}
    for block, (same, reverse) in enumerate([(True, False), (False, True), (False, False), (True, True)]):
        folder = output / str(block)
        folder.mkdir(parents=True, exist_ok=True)
        run(folder, selected, reverse, profile=False, binaries=[control, control if same else candidate],
            changed=None if same else assembly, observe=request_cost)
        pairs = list(map(json.loads, (folder / "pairs.jsonl").read_text().splitlines()))
        if [p["id"] for p in pairs] != list(expected):
            raise ValueError("Missing pairs or changed order")
        for index, pair in enumerate(pairs):
            i = pair["id"]
            if pair["first"] != (index + reverse) % 2 or len(pair["results"]) != 2:
                raise ValueError("Unexpected pair")
            for mode, result in enumerate(pair["results"]):
                label = dict(block=block, comparison="AA" if same else "AB", first=pair["first"], mode=mode)
                batch = list(samples(dict(result, id=i, hash=pair["hash"]), expected[i], oracle[i]))
                for s in batch:
                    if counts.setdefault(i, s["entities"]) != s["entities"]:
                        raise ValueError("Entity count changed")
                    rows.append(dict(**label, **s))
                request = result["request"]
                if min(request.values()) <= 0:
                    raise ValueError("Missing process counters")
                medians = {k + "Ms": median(s[k + "Ms"] for s in batch)
                           for k in ("parser", "decoder", "mesher", "total")}
                requests.append(dict(**label, id=i, **request, **medians))
    write("requests.csv", requests, output)
    write("samples.csv", rows, output)


if __name__ == "__main__":
    compare({91, 124, 169}, trial / "small-controls")
    compare({61}, trial / "large-controls")
