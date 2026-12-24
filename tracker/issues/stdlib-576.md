---
id: stdlib-576
title: stdlib foundation candidates from plato-brep: overflow-checked Integer sum and product, LowerBound and sorted membership, sorted intersection, distinct of a sorted array
type: idea
status: idea
priority: "?"
effort: "?"
risk: "?"
area: stdlib
sprint: 
created: 2026-11-28
closed:
links: [plato-brep TKT-1271, plato-brep TKT-1262]
---

Found by the reuse search over plato-brep `library/` (MOV 7393ecdfe7da and the sorted-array helpers); the facts and the plan are in plato-brep TKT-1271. `stdlib/foundation` has plain Integer arithmetic only (`intrinsics.library.plato:104-128`), `Sort` and `SortedIndices` (`sorting.library.plato`), and a linear `Contains`; it has no checked arithmetic, binary search, lower bound, sorted set operation or distinct.

What plato-brep wrote for itself, as witnesses of the need:

```
// -1 means invalid; inputs nonnegative; a negative input propagates.
WorkSumOrInvalid(a: Integer, b: Integer): Integer
    => a < 0 || b < 0 ? -1 : (b > Integer.MaxValue - a ? -1 : a + b);
WorkProductOrInvalid(a: Integer, b: Integer): Integer
    => a < 0 || b < 0 ? -1 : (a == 0 || b == 0 ? 0 : (a > Integer.MaxValue / b ? -1 : a * b));

// First position with xs[i] >= x, or xs.Count; xs ascending.
LowerBound(xs: Array<Integer>, x: Integer): Integer
{
    var lo = 0;
    var hi = xs.Count;
    while (lo < hi)
    {
        var mid = lo + (hi - lo) / 2;
        if (xs[mid] < x) { lo = mid + 1; } else { hi = mid; }
    }
    return lo;
}
```

`LowerBound` is written at least four times there under different names, sorted membership three times, plus about fifteen binary searches over other keys. Open design question before anything moves: how a checked operation reports failure in the stdlib (a sentinel is plato-brep's convention, not a general one; a generic sum is the alternative, see compiler-577), and whether the sorted helpers are generic over an ordered element.
