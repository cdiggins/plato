# Compact Plato

Nine rules for writing function bodies, most useful first. Most are enforced by the simplifier, so run it instead of checking by eye:

```bash
dotnet run --project src/Plato.Navigation.CLI -c Release -- simplify --check --changed --root stdlib
```

This fails when text you changed can be written shorter; `--write` in place of `--check` makes the edits. `plato_check` runs the same check in its `compact` gate, and `plato_simplify` shows or applies the edits. Changed text means every line that differs from git's `HEAD`.

| Rule | Codes | Fixed for you |
|---|---|---|
| 1 conditions | SIM005 | yes |
| 2 return types and `new` | SIM001, SIM009 | yes, except a tuple as an argument or in a branch |
| 3 operators | SIM006 | yes, except `0 - x` when `x` may be a `Number` |
| 4 condition chains | SIM007 | yes |
| 5 empty arrays | SIM008 | yes, except the seed of a `Reduce` |
| 6 library functions | SIM010, SIM011 | `Filter` only; other folds are reported |
| 7 `With` functions | SIM012 | reported |
| 8 one body per interface | SIM003, SIM004 | exact duplicates only; the rest are reported |
| 9 needless `var` | SIM013 | reported, when the whole block could be one expression |

A report never fails a check: read it and decide. An edit that would delete a comment also becomes a report.

Read elsewhere: what constructs mean ([`SEMANTICS.md`](SEMANTICS.md)), what values mean ([`CONVENTIONS.md`](../stdlib/CONVENTIONS.md)), and comments, array literals and named constants ([`STYLE_GUIDE.md`](../stdlib/STYLE_GUIDE.md)).

## 1. Write conditions with `&&`, `||` and `!`, not `? :` with `true` or `false`

`&&` and `||` skip the right side once the left decides, so they guard an index or a lookup.

```plato
// before
newOf.IsValidIndex(i)
    ? (newOf.IsValidIndex(j)
        ? (i != j && newOf[i] >= 0 && newOf[j] >= 0 ? newOf[i] != newOf[j] : true)
        : true)
    : true
// after
!newOf.IsValidIndex(i) || !newOf.IsValidIndex(j)
    || i == j || newOf[i] < 0 || newOf[j] < 0 || newOf[i] != newOf[j]
```

`c ? x : false` is `c && x`; `c ? true : x` is `c || x`; `c ? x : true` is `!c || x`; `c ? false : x` is `!c && x`.

**Not when:**

- flipping a comparison of `Number`s that may be not-a-number: `!(x < 1.0)` is then true and `x >= 1.0` false. Keep the `!`.
- the other branch is a table of conditions or a `match`: `a ? true : b ? x : c ? y : z` stays a table

## 2. Do not repeat the return type: return a tuple

```plato
// before
Divide(a: Rational, b: Rational): Rational
    => Rational(a.Numerator * b.Denominator, a.Denominator * b.Numerator);
// after
    => (a.Numerator * b.Denominator, a.Denominator * b.Numerator);
```

This works for the whole `=>` body and for a `return`. It also works for an argument, but use it there only for coordinates; elsewhere the type name tells the reader what the argument is.

**Not when:**

- another branch of the same `? :` or `match` has a named type: use tuples in every branch or in none
- the value is an array element or a lambda's result: write `[Point2D(1.0, 2.0)]`
- the type has one field: write `VertexIndex(i)`
- an argument needs its name: a tuple has none, so write `Circle(Center: p, Radius: 2.0)`; the simplifier drops only the `new`
- the function called is overloaded: `F((1.0, 2.0))` silently picks one overload

Where the name is needed, write `T(x)`, not `new T(x)`. That includes `List<T>()` and `Buffer<T>(n)`. A function named `T` never hides the constructor: one with the constructor's argument types is an error. SIM001 is more careful and leaves `new` wherever a function named `T` takes as many arguments.

### Naming arguments

Write `name: value` for a literal whose meaning the function's name does not give, and for a literal beside another argument of the same type, which the checker cannot tell from it: `s.Fit(low: 0.1, high: 2.0)`. Do not name the only argument, or one that a variable already names: `Lerp(a, b, t)`, not `Lerp(a, b, t: t)`. No tool checks this. [`SEMANTICS.md`](SEMANTICS.md) has the rules for matching names.

## 3. Use operators, not their method names

Write `!x`, `a && b`, `a == b`, `-x`; not `x.Not`, `a.And(b)`, `a.Equals(b)`, `0 - x`.

```plato
// before
(costs[j] < costs[i]).Or((costs[j] == costs[i]).And(j < i))
// after
costs[j] < costs[i] || (costs[j] == costs[i] && j < i)
```

**Not when** defining the operator, or adding to a `List` (`xs = xs.Add(v)`). A minus sign applies last: `-1.5.Abs` is -1.5, so write `(-1.5).Abs`. For `Number`, `0.0 - x` and `-x` differ in the sign of zero.

## 4. Write a chain of conditions as a flat table

```plato
// before
a < 0 || b < 0 ? -1
    : (a == 0 || b == 0 ? 0
        : (a > IndexCountLimit(0) / b ? -1 : a * b))
// after
a < 0 || b < 0 ? -1
    : a == 0 || b == 0 ? 0
    : a > IndexCountLimit(0) / b ? -1
    : a * b
```

**Not when** the nested condition is in the middle (`a ? (b ? x : y) : z`): keep those parentheses. The rows of an `&&` or `||` chain also start in one column. When the conditions ask which case a sum type holds, use `match`, which reports a missing case.

## 5. Write an empty array as `[]`

```plato
// before
=> Invalidation(0.MapRange(k => BrepEdgeIndex(k)), m.FaceSet(fs), false);
// after
=> ([], m.FaceSet(fs), false);
```

The element type comes from the context: a parameter, a return type or the other branch. It also replaces `xs.Take(0)`, `Repeat(0, x)` and `Integer.NoIndices`.

**Not when** nothing else gives the element type, because the generated C# then does not compile: in a lambda of a generic function (`[x].Take(0)` in the body of `Filter`), or in a call whose other arguments are all empty too (`SameElements([0].Take(0), [7].Take(0))`).

## 6. Call the library function instead of writing the fold

| Hand-written | Library |
|---|---|
| `xs.FlatMap(x => p ? [x] : [])` | `xs.Filter(x => p)` |
| `xs.Map(x => p ? 1 : 0).Reduce(0, (a, b) => a + b)` | `xs.Filter(x => p).Count` |
| `xs.Reduce(0.0, (a, b) => a + b)` | `xs.SumOf` (`Number` only) |

```plato
// before
self.CornerCount.MapRange(c => CornerIndex(c))
    .Reduce(Repeat(0, 0.0),
        (acc, c) => self.IsCanonicalCorner(c) ? acc.Append(self.CornerEdgeLength(c)) : acc)
// after
self.CornerCount.MapRange(c => CornerIndex(c))
    .Filter(c => self.IsCanonicalCorner(c))
    .Map(c => self.CornerEdgeLength(c))
```

`Append` in a fold copies the array at every step. Search for a function before writing one, with `plato_search_symbols` or in `stdlib/types-and-concepts.txt`.

**Not when** the fold must stop early or carries more than one value.

## 7. Change one field of a record through a `With` function

Repeating every other field hides the change, and each new field breaks every copy.

```plato
// before
=> BrepModel(m.Geometry.CacheProjectionGrids().CacheSurfaceMemos(m.Tolerances), m.Vertices, m.Edges, m.Loops,
    m.Faces, m.Shells, m.Bodies, m.Tolerances, m.Unit);
// after
=> m.WithGeometry(m.Geometry.CacheProjectionGrids.CacheSurfaceMemos(m.Tolerances));
```

You must write `WithGeometry` yourself, once, beside the type: Plato source has no built-in setters, although `SEMANTICS.md` section 2 says so.

**Not when** the type has two or three fields; a tuple is as short.

## 8. Write one body for the interface, not one per type

```plato
// before: this body for each of Quad2D, Polygon2D and ConvexPolygon2D
Perimeter(q: Quad2D): Number
    => q.Points.ChainLength(true);
// after
Perimeter(x: IPointSet2D): Number
    => x.Points.ChainLength(true);
```

A type with a better formula keeps its own version, which wins, even when called from another interface-level body.

**Not when** the body calls something the interface does not provide (error CHK201). Creating a new interface for this is a design decision, not a style fix.

## 9. Drop a `var` whose name says no more than its expression

```plato
// before
MakeArray2D(columns: Integer, rows: Integer, f: Function2<Integer, Integer, $T>): Array2D<$T>
{
    var elements = MapRange(columns * rows, i => f(i % columns, i / columns));
    return (elements, columns, rows);
}
// after
    => ((columns * rows).MapRange(i => f(i % columns, i / columns)), columns, rows);
```

**Not when:**

- the value is used inside a lambda or loop: moved there, it is computed for every element
- the name carries mathematical meaning, as in `var longest = a.Distance(b).Max(b.Distance(c)).Max(c.Distance(a));`
- the result no longer reads in one pass. Shorter is not the goal; a long one-line expression is worse than three named steps.

## Do not shorten this

Keep the lambda in `xs.Map(x => PgWrap(x))`. `xs.Map(PgWrap)` passes the type checker and fails when run, as does `Reduce(9.0, Min)`. Some functions can be passed by name (`Map(Abs)`), but neither library does it.

## Changing a rule

Each rule is one function in [`src/Plato.Navigation/Analysis/Compact`](../src/Plato.Navigation/Analysis/Compact), with its cases in `CompactRulesTests`. A rule that rewrites must keep the program's meaning everywhere; one that needs judgement is a report. Existing code is held by the `compact` ratchet in [`stdlib/verification.json`](../stdlib/verification.json).

How often each pattern occurred, and the test behind each rule, are recorded in the plato-brep repository under `docs/plans/plato-style-guide-2026-12-24/`.
