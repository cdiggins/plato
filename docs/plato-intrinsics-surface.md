# Plato intrinsic surface — every function a backend must supply

An **intrinsic** is a function the language declares but does not define: a signature
terminated by `;` with no `=>` body, inside a `library` block. The host runtime supplies the
implementation. This file is the complete contract a backend must satisfy — for C# that is the
handwritten `Plato.Intrinsics`; for a new backend (C++, GLSL, Rust) it is the porting
checklist.

**Rule 1: an intrinsic may mention only `primitive` types.** Number, Integer, Boolean,
Character, String, Array, Buffer, List, Function0-9, Type — the set declared in
`foundation/primitives.plato`. Anything else has a portable Plato body instead.

**Rule 2 (plato-378): an intrinsic must not be expressible in Plato from the other
intrinsics.** If a portable reference body exists, the function belongs in a `*.library.plato`
file and a backend recovers native speed through its override table (plato-368), not by
re-adding a bodiless declaration. Before adding one, write the body; if the body compiles,
that is your answer.

**65 intrinsics in one file** (stdlib as of 2026-07-31): `foundation/intrinsics.library.plato`
is the only file in the library that contains bodiless declarations, and it stays that way.
Every other bodiless signature in the stdlib sits inside a `interface`, where it is an obligation
on the implementer rather than a host contract.

There is no longer an exception to rule 1. `Array2D` / `Array3D` were the last one — opaque,
field-less, so their construction and traversal could not be written in Plato. They now declare
a flat `Elements: Array<T>` store plus extents named for the obligations they discharge
(`ColumnCount` / `RowCount` / `LayerCount`), and their whole surface is ordinary Plato in
`foundation/primitives.library.plato`.

## What is NOT here any more

**Since 2026-07-31 (plato-378), 76 signatures left** for reference bodies over the surviving
kernel. The contract went from 141 to 65.

| Was intrinsic | Now a reference body in |
|---|---|
| `Abs`, `Sign`, `CopySign`, `Min`, `Max`, `Square`, `Reciprocal`, `Cbrt`, `Ceiling`, `Truncate`, `Log`, `Log2`, `Log10`, `Tan`, `Sinh`, `Cosh`, `Tanh`, the six `*Radians` inverse forms, `Zero`, `One`, `Tau`, `E`, `IsFinite` | `foundation/primitives.library.plato` |
| `Abs`, `Sign`, `Min`, `Max`, `Zero`, `One`, `Range` on Integer | `foundation/primitives.library.plato` |
| `Map`, `MapPairs/Triplets/Quartets`, `Zip` (2 and 3), `Take`, `Skip`, `Drop` (now `DropLast`, see below), `TakeLast`, `SubArray`, `Slice`, `EveryNth`, `AtModulo`, `Repeat`, `Append`, `Prepend`, `Concatenate`, `All`, `Any`, `Slices`, `CartesianProduct`, and the whole `Array2D`/`Array3D` surface including `MakeArray2D` | `foundation/primitives.library.plato` |

The array sub-range family was also corrected on the way out. The old contract
declared `Skip` and `Drop` with no stated difference, and `Drop` had no runtime
counterpart at all — `Ara3D.Collections.LinqArray` defines `Skip` and `DropLast`
and has no `Drop` — which is why nothing in either stdlib generation called it.
It is now `DropLast(n) => Take(Count - n)`, completing the 2x2 that `Take` /
`Skip` / `TakeLast` were already three quarters of, and agreeing by name and by
definition with `CollectionsContainers.DropLast(Sliceable)`.

`Sliceable` was brought into line in the same change, on two counts:

- Its `Drop` (`Slice(count, Count - count)`) is the same remove-from-the-front
  operation `Array` spells `Skip`, so it is now `Skip` there too. Across both
  vocabularies `Skip` removes from the front and `DropLast` from the back, and
  the name `Drop` no longer appears in the tree.
- Its `Slice` took a `(start, count)` pair where `Array.Slice` took endpoints —
  one name, two meanings. The obligation is now
  `Slice(x: Self, from: Integer, exclusiveTo: Integer)`, so **everything named
  `Slice` is half-open by endpoint** and `Array.SubArray(from, count)` is the
  single count-based sub-range. `Sliceable.SubRange` was deleted as a duplicate
  of the new `Slice`.

The endpoint convention won because every call site in the tree already used it
(`Slice(offsets[i], offsets[i+1])`, `Slice(n.Items.Start, n.Items.End)`); the
interface was the outlier and had no implementer.
| `Equals`, `ExclusiveOr`, `Compare`, `Hash` on Boolean | `foundation/primitives.library.plato` |
| `NotEquals` on every primitive | `foundation/core.library.plato`, once, over `Equatable` |
| `LessThan`, `GreaterThan`, `GreaterThanOrEquals`, `Compare`, `Clamp` on Number and Integer | already generic over `Orderable` in `foundation/core.library.plato` — deleted outright, not re-derived |

The array kernel is the load-bearing part: `MapRange` is the ONLY constructor and every
reshaping function is a reindexing of it. `Reduce` and `FlatMap` stay bodiless: neither is a
reindexing of `MapRange`, so neither follows the others out of the contract.

**The reason originally given for that no longer holds, and is worth stating precisely.** It
used to read "a Plato body is a pure expression with no loop and no recursion". Only the
recursion half is true. A body may use `var`, `while`, `if`, `new List<T>()` /
`new Buffer<T>(n)` and `Add` / `Set` / `Freeze` — see
[`stdlib/LIBRARIES.md`](../stdlib/LIBRARIES.md) ground rule 2, and the ear-clipping
triangulator in `geometry/triangulation.library.plato`, which is a full accumulate-and-patch
loop over a node pool. What a body may not do is **recurse** (GLSL forbids recursion outright),
which is why the tree builders in `geometry/spatial-structures.library.plato` carry an explicit
work stack rather than recursive calls. Whether `Reduce` and `FlatMap` are now expressible from
the procedural vocabulary — and so, under the plato-378 admission rule, belong in a
`*.library.plato` file rather than the contract — has not been re-examined.

**Cost, stated plainly.** A derived view is a closure per element. On C# these used to bind to
`Ara3D.Collections`, which is faster. The reference body fixes the SEMANTICS; recovering the
speed is the backend override table, `plato-368`, which is a prerequisite for using this file
in a hot path rather than an optimization on top of it. Likewise `All` / `Any` are folds now
and no longer short-circuit, and `Log10` / `Log2` / `Cbrt` / the inverse-trig family are
identities that typically land a few ulp off a native call.

**Until 2026-07-30 this file also listed 189 signatures** on `Angle`, `Number2/3/4/8`,
`Vector2D/3D`, `Matrix3x2/4x4` and `Quaternion` — types that are ordinary `type` declarations,
not primitives. Those have portable Plato reference bodies too:

| Types | Reference bodies |
|---|---|
| `Angle` (trig, arithmetic) and the `Angle`-returning inverse trig on `Number` | `foundation/angles.library.plato` |
| `Number2`, `Number3`, `Number4`, `Number8` | `foundation/vectors.library.plato` |
| `Vector2D`, `Vector3D` | `foundation/vectors.library.plato` |
| `Matrix3x2`, `Matrix4x4` | `foundation/matrices-ops.library.plato` |
| `Quaternion` | `foundation/rotations-ops.library.plato` |
| `CombineHash`, used by the per-type `Hash` bodies | `foundation/hashing.library.plato` |

A backend is free to substitute a verified native implementation (C# uses `System.Numerics`)
through its representation map and override table — that is an optimization, and the reference
body remains the semantics it must agree with. Backend-side reconciliation is `plato-368`.

Note the split this created in the trig surface. The scalar kernel is intrinsic and works in
radians (`Cos(self: Number): Number`); the inverse family carries a `Radians` suffix
(`AcosRadians`) because the public `Acos(self: Number): Angle` shares the receiver type and
differs only in return type. The `Angle`-typed surface is Plato, in `angles.library.plato`.

Policy (from `intrinsics.library.plato`): a function may be declared intrinsic only if
every priority-1..4 backend — C#, C++, CUDA, TypeScript — can supply it natively or with a
trivial shim. Host-specific things (C# SIMD types, IEEE `nextafter`-grade functions,
midpoint-rounding variants) are deliberately excluded.

This list is GENERATED. Regenerate rather than hand-edit, so it cannot drift:

```bash
grep -rEc "^\s+[A-Za-z_][A-Za-z0-9_]*\(.*\)\s*:\s*[^;=]+;\s*$" stdlib/*/*.library.plato | grep -v ":0$"
```

## `foundation/intrinsics.library.plato` (65)

**Number** (26)

- `Add(a: Number, b: Number): Number`
- `Subtract(a: Number, b: Number): Number`
- `Multiply(a: Number, b: Number): Number`
- `Divide(a: Number, b: Number): Number`
- `Modulo(a: Number, b: Number): Number`
- `Negative(n: Number): Number`
- `LessThanOrEquals(a: Number, b: Number): Boolean`
- `Equals(a: Number, b: Number): Boolean`
- `Hash(self: Number): Integer`
- `Floor(self: Number): Number`
- `Round(self: Number, digits: Integer): Number`
- `Sqrt(self: Number): Number`
- `Exp(self: Number): Number`
- `NaturalLog(self: Number): Number`
- `Pow(self: Number, power: Number): Number`
- `FusedMultiplyAdd(self: Number, y: Number, z: Number): Number`
- `Sin(self: Number): Number`
- `Cos(self: Number): Number`
- `Atan2Radians(self: Number, x: Number): Number`
- `MinValue(_: Number): Number`
- `MaxValue(_: Number): Number`
- `Epsilon(_: Number): Number`
- `Pi(_: Number): Number`
- `IsNaN(self: Number): Boolean`
- `IsInfinite(self: Number): Boolean`
- `ToInteger(self: Number): Integer`

**Integer** (18)

- `Add(a: Integer, b: Integer): Integer`
- `Subtract(a: Integer, b: Integer): Integer`
- `Multiply(a: Integer, b: Integer): Integer`
- `Divide(a: Integer, b: Integer): Integer`
- `Modulo(a: Integer, b: Integer): Integer`
- `Negative(n: Integer): Integer`
- `LessThanOrEquals(a: Integer, b: Integer): Boolean`
- `Equals(a: Integer, b: Integer): Boolean`
- `Hash(self: Integer): Integer`
- `BitwiseAnd(a: Integer, b: Integer): Integer`
- `BitwiseOr(a: Integer, b: Integer): Integer`
- `BitwiseXor(a: Integer, b: Integer): Integer`
- `BitwiseNot(x: Integer): Integer`
- `ShiftLeft(x: Integer, bits: Integer): Integer`
- `ShiftRight(x: Integer, bits: Integer): Integer`
- `MinValue(_: Integer): Integer`
- `MaxValue(_: Integer): Integer`
- `ToNumber(self: Integer): Number`

**Boolean** (3)

- `And(a: Boolean, b: Boolean): Boolean`
- `Or(a: Boolean, b: Boolean): Boolean`
- `Not(b: Boolean): Boolean`

**Character and String** (2)

- `LessThanOrEquals(a: Character, b: Character): Boolean`
- `LessThanOrEquals(a: String, b: String): Boolean`

**Bytes** (13, TKT-1143 and plato-brep TKT-1596)

An immutable view of a byte array (the array, a start and a count); C# `Bytes` over `byte[]`, C++ `plato::Bytes`
(a pointer and a count), the interpreter's `PlatoBytes`. Equals, Compare and LessThan come from the ordinal
order; ToBytes, Slice, ParseNumber and ParseInteger are Plato (`foundation/bytes.library.plato`). The last five copy in bulk,
and a backend must give the same bytes as the others: little-endian, an Integer as its low 32 bits in two's complement,
a Number as an IEEE 754 double.

- `Count(b: Bytes): Integer`
- `At(b: Bytes, n: Integer): Integer`
- `SubBytes(b: Bytes, start: Integer, count: Integer): Bytes`
- `FromIntegers(xs: Array<Integer>): Bytes`
- `LessThanOrEquals(a: Bytes, b: Bytes): Boolean`
- `Hash(b: Bytes): Integer`
- `NumberFromBytes(b: Bytes): Number`
- `ToText(b: Bytes): String`
- `JoinBytes(parts: Array<Bytes>): Bytes`
- `Int32sToBytes(xs: Array<Integer>): Bytes`
- `BytesToInt32s(b: Bytes): Array<Integer>`
- `Float64sToBytes(xs: Array<Number>): Bytes`
- `BytesToFloat64s(b: Bytes): Array<Number>`

**Array** (5)

- `Count(xs: Array<$T>): Integer`
- `At(xs: Array<$T>, n: Integer): $T`
- `MapRange(n: Integer, f: Function1<Integer, $T>): Array<$T>`
- `Reduce(xs: Array<$T>, acc: $U, f: Function2<$U, $T, $U>): $U`
- `FlatMap(xs: Array<$T1>, f: Function1<$T1, Array<$T2>>): Array<$T2>`

**List<T> (growable builder)** (7)

- `Count(xs: List<$T>): Integer`
- `At(xs: List<$T>, n: Integer): $T`
- `Add(xs: List<$T>, x: $T): List<$T>`
- `AddRange(xs: List<$T>, values: Array<$T>): List<$T>`
- `Set(xs: List<$T>, i: Integer, x: $T): List<$T>`
- `Freeze(xs: List<$T>): Array<$T>`
- `EmptyList(xs: Array<$T>): List<$T>`

**Buffer<T> (fixed-size builder)** (4)

- `Count(xs: Buffer<$T>): Integer`
- `At(xs: Buffer<$T>, n: Integer): $T`
- `Set(xs: Buffer<$T>, i: Integer, x: $T): Buffer<$T>`
- `Freeze(xs: Buffer<$T>): Array<$T>`
