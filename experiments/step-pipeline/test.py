"""End-to-end positive and negative cases for both generated libraries."""
from benchmark import OUT, ROOT, library, measure

data = (ROOT/"experiments/step-cuda/tetrahedron.stp").read_bytes()
for target in ("cpu", "gpu"):
    run = library(OUT/(target+".dll"))
    result = measure(run, data)
    print(target, result, flush=True)
    assert result["paired"] and result["triangles"] == 4 and result["vertices"] == 4
    assert abs(result["volume"] - 1/6) < 1e-12
    assert result["degenerate"] == 0
    for altered, error in [
            (data.replace(b"#1=CARTESIAN", b"#2=CARTESIAN"), "duplicate"),
            (data.replace(b"tetrahedron',#66", b"tetrahedron',#999"), "reference"),
            (data.replace(b"#1=CARTESIAN", b"#1?CARTESIAN"), "syntax")]:
        rejected = measure(run, altered)
        assert rejected.get("error") == error, rejected
    assert measure(run, data, limit=1)["error"] == "capacity"
    assert measure(run, data)["paired"]
