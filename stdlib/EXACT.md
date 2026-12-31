# Using exact arithmetic and adaptive signs in Plato

Suppose you are building a convex hull. You need to decide which way a
boundary turns, even when three points nearly lie on a line. Start with
`OrientationSign`. It checks whether ordinary floating-point arithmetic
can settle the question and pays for exact arithmetic only when needed.

If you need to keep the **value** for later calculations, choose a type
according to what the calculation must preserve.

| What you need | Use | What you get |
|---|---|---|
| Which side of a directed line a point lies on | `OrientationSign(a, b, c)` | Exact sign for the stored finite coordinates |
| Sign of a 2 × 2 determinant | `DeterminantSign(a, b, c, d)` | Exact sign of ad − bc |
| An integer larger than the machine range | `ToBigInt(n)` | Exact signed integer arithmetic |
| An exact sum or product of finite binary values | `x.ToDyadic` | An integer coefficient times a power of two |
| A quotient with a chosen absolute error bound | `x.DivideTo(y, k)` | A dyadic value with k fractional bits and an exactness flag |

All examples use [foundation](foundation/). Each code block is a complete
Plato library. To try them, save any or all of the Plato blocks together
in `.temp/exact-guide/examples.plato` and run this from the repository root.

```powershell
dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation .temp/exact-guide --laws --filter=Law_Guide --differential
```

Each `Law_Guide` function checks its own expected result. The command runs
the examples through the interpreter and compiled C# and compares them.

## Decide which way a path turns

Pass the original points in traversal order. In a Cartesian plane with
positive Y upward, a positive sign means C lies to the left of the directed
line AB. A negative sign means right. Zero means collinear, including
coincident points. If A and B coincide, they define no direction, so
handle that case separately when your algorithm requires a line.

```plato
library GuideTurns
{
    Law_GuideTurn(): Boolean
    {
        var a = Point2D(0.0, 0.0);
        var b = Point2D(4.0, 0.0);
        var c = Point2D(2.0, 3.0);
        var turn = OrientationSign(a, b, c);
        return turn.Valid && turn.Sign == 1;
    }
}
```

Read `Valid` first. A NaN or infinity gives an invalid result whose zero
sign must never be interpreted as collinearity. When `Valid` is true,
both evaluation paths give the same guarantee. Use `Escalated` for
profiling. It tells you whether the exact path ran.

For a hull, decide separately whether to keep points on a straight edge.
Discarding a point on a zero turn is a boundary policy. Replacing a small
nonzero turn with zero can change the hull.

## Recognize cancellation

For a matrix with rows (a, b) and (c, d), use `DeterminantSign` when
you only need the sign. Here the two products round to the same value
even though the exact determinant is negative.

```plato
library GuideCancellation
{
    Law_GuideCancellation(): Boolean
    {
        var h = Number.UnitRoundoff * 2.0;
        var result = DeterminantSign(1.0 + h, 1.0, 1.0, 1.0 - h);
        return result.Valid && result.Escalated && result.Sign == -1;
    }
}
```

Expanding the expression gives (1 + h)(1 − h) − 1 = −h². The first
product rounds to 1, so ordinary subtraction gives zero. The predicate
recomputes the products exactly from the inputs.

For a turn, computing coordinate differences yourself before calling
`DeterminantSign` can already lose information. `OrientationSign` retains
the original coordinates and can redo the subtractions exactly.

## Grow an integer beyond the machine range

Convert before the first operation that might overflow. Here `ShiftLeft`
multiplies by a power of two. The example checks an identity with an
intermediate product far beyond a machine integer.

```plato
library GuideIntegers
{
    Law_GuideLargeProduct(): Boolean
    {
        var one = ToBigInt(1);
        var n = one.ShiftLeft(200);
        var product = (n - one) * (n + one);
        var expected = one.ShiftLeft(400) - one;
        return (product - expected).Sign == 0;
    }
}
```

Use addition, subtraction, negation, multiplication and nonnegative left
shifts. For signed ordering, inspect `(a - b).Sign`. The function
`CompareMagnitude` ignores signs.

Prefer `ToBigInt` for machine integers. When importing larger values,
`BigInt(1, [1, 2])` represents 1 + 2 × 32768 = 65537. Each limb is a
base-32768 digit in the range 0 through 32767, least significant first.
A nonzero value needs sign −1 or +1 and a nonzero final limb. Zero has
sign 0 and an empty array. Raw constructors assume these invariants.

## Preserve a small contribution to a sum

A dyadic is a number of the form m × 2ᵉ. The coefficient m is a `BigInt`
and the exponent e is an `Integer`. Convert each finite input before
adding it to preserve terms that would disappear in a rounded sum.

```plato
library GuideSums
{
    Law_GuideSmallTerm(): Boolean
    {
        var one = 1.0.ToDyadic;
        var small = Number.UnitRoundoff.ToDyadic;
        var recovered = (one + small) - one;
        return (recovered - small).Coefficient.Sign == 0;
    }
}
```

Ordinary round-to-nearest arithmetic rounds 1 + `Number.UnitRoundoff`
back to 1. Converting that rounded sum to a dyadic would be too late.
Likewise, `0.1.ToDyadic` preserves the stored binary approximation of
one tenth. To request a fresh approximation at a chosen precision,
divide the integers 1 and 10 as shown below for one third.

`ToDyadic` requires a finite input. Check `x.IsFinite` on untrusted
data. Both signed zeros represent zero. Addition, subtraction, negation
and multiplication are exact. Compare values using the sign of their
difference because `Dyadic(ToBigInt(3), -1)` and
`Dyadic(ToBigInt(6), -2)` both represent 1.5.

## Set an error budget for division

`DivideTo` takes a count of **fractional binary bits**. With k bits,
the quotient is a multiple of 2⁻ᵏ, truncated toward zero. Its absolute
error is strictly less than 2⁻ᵏ. For example, 20 bits suffice for an
absolute error below 0.000001 because 2⁻²⁰ is about 0.000000954.

```plato
library GuideDivision
{
    Law_GuideThird(): Boolean
    {
        var one = Dyadic(ToBigInt(1), 0);
        var three = Dyadic(ToBigInt(3), 0);
        var q = one.DivideTo(three, 8);
        return q.Valid && !q.Exact && q.Value.Exponent == -8
            && (q.Value.Coefficient - ToBigInt(85)).Sign == 0;
    }
}
```

At eight bits the result is 85/256, since 256 divided by 3 leaves a
remainder of 1. For −1/3 the result is −85/256. A zero divisor or
negative bit count makes `Valid` false. Only read `Value` and `Exact`
after checking validity.

For thousands of bits, use the same call with a larger k, for example
`one.DivideTo(three, 4096)`. The remainder for one third never vanishes.
**Stop when the error budget is met.** Waiting for `Exact` to become true
would loop forever. In contrast, one eighth becomes exact at three
fractional bits.

The bound applies to one division. A tiny nonzero quotient can truncate
to zero, and multiplying by a large value magnifies any previous error.
When possible, keep sums and products exact and divide once at the end.

## Cost and limits

The coefficient can grow as storage permits. Intermediate exponents,
shift distances, counts and index calculations must fit the profile's
`Integer` and the backend's array limits. Adding dyadics with widely
separated exponents may require a large aligned integer. Multiplication
takes work proportional to the product of the limb counts. Construct
small integer divisors directly as in the example to use the single-limb
division path.

Timings depend on the machine and input distribution. Run
[`./tests/exact-arithmetic/check.ps1`](../tests/exact-arithmetic/check.ps1)
from the repository root to measure both turn paths and compare generated
C# with an independent integer reference. See the
[arithmetic laws](tests/exact.laws.plato) for extreme values and the
[type declarations](foundation/exact.types.plato) for the result records.

## Why the filter is safe

Assume IEEE round-to-nearest with gradual underflow, no reassociation and
no flush to zero. Write u for Number.UnitRoundoff. A normal product of
two rounded differences accumulates at most three rounding factors.
A subnormal difference between representable inputs is exact because
both inputs are multiples of the smallest subnormal. For a finite rounded
product p, the error relative to the original exact product is bounded by
4u |p| plus one Number.Epsilon for possible underflow. Subtracting the
products adds at most u times their magnitude sum plus one Number.Epsilon.
The existing RoundingErrorAt bound allows 32u times the rounded magnitude
sum, with a floor of MinNormal. This covers rounding in the bound itself
and the additive underflow terms. A strict comparison excludes equality.
Overflow of a product or magnitude sum prevents certification. The fallback
rebuilds each coordinate from its bits before doing any subtraction.
