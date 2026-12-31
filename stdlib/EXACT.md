# Exact arithmetic and adaptive signs

Use `OrientationSign(a, b, c)` on Point2D values for a left turn (+1),
right turn (-1) or collinearity (0). `DeterminantSign(a, b, c, d)` gives
the sign of ad − bc. Check `Valid` before reading `Sign`. Any infinity or
NaN invalidates the result. `Escalated` reports whether exact arithmetic
was needed. Both paths answer for the stored binary coordinates. Precision
lost before the call cannot be recovered.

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

## Choosing precision

- `ToBigInt(n)` converts any Integer. Addition, subtraction, negation,
  multiplication and nonnegative left shifts are exact. To construct a
  larger integer directly, supply least-significant-first base 32768 digits
  with a nonzero last digit and sign ±1. Use empty digits and sign 0 for zero.
- `ToDyadic(x)` requires finite x. Signed zeros denote the same value.
  `Dyadic(n, e)` means n times 2^e. The same arithmetic except shifting
  works directly. Test numeric equality with `(a - b).Coefficient.Sign == 0`
  because different exponents can represent the same value.
- `Dyadic(ToBigInt(1), 0).DivideTo(Dyadic(ToBigInt(3), 0), 4096)`
  truncates one third toward zero at 4096 fractional bits. For k bits the
  absolute error is less than 2^(-k). The bound is per division. `Exact`
  reports zero remainder. A negative k or zero divisor returns Valid false.
  Use integer coefficients directly for compact divisors. One-limb division
  scans the numerator once. Longer divisors use binary long division.

All intermediate exponents, shift distances, counts and index calculations
must fit the profile Integer and the backend's array limits. Storage must
be available. Large exponent gaps expand aligned operands. Multiplication
takes work proportional to the product of limb counts.

Run `./tests/exact-arithmetic/check.ps1` in PowerShell from the repository
root to generate fresh cpu64 C#, compare with System.Numerics.BigInteger
and time filtered and escalated turns. Run the Plato laws with
`dotnet run --project src/Plato.CLI -c Release -- run stdlib/foundation stdlib/geometry stdlib/graphics stdlib/tests --laws --filter=ExactArithmeticLaws --differential`.
