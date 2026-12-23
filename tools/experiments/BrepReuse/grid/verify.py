"""Run the four BREP test projects on the original and the exact output + stack candidate."""
import sys
from grid_source import clone, here, method, root

sys.path.insert(0, str(here.parent / "mesh"))
from compare_tests import compare


def candidate(body):
    return clone(body, 3).replace(method + "_3(", method + "(", 1)


if __name__ == "__main__":
    (root / ".temp").mkdir(exist_ok=True)
    signature = "        public static Counted<IReadOnlyList<Boolean>> " + method + "("
    raise SystemExit(compare(signature, candidate))
