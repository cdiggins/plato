# Plato.FlatIr.Lowering

Turns a checked Plato program into [flat functions](../Plato.FlatIr/README.md). `ProgramLowering.Lower` takes the names
of the functions a host calls, and gives a verified module of those and everything they need.

The bodies come from the compiler's typed representation, after the shared optimizer passes that the caller names
([OptimizedBodies](OptimizedBodies.cs)). This project adds no optimizer of its own, and resolves no calls: it takes the
overloads the checker chose. The interpreter chooses again from the types of the arguments, so where a closer overload
exists the two could differ, and the lowering refuses the call.

## What it covers

| In | How it is lowered |
|---|---|
| `Number`, `Integer`, `Boolean` | one flat value each |
| records, also generic and nested | their scalars as separate values, or a pointer to memory where one is passed whole and is large ([CallingConvention](CallingConvention.cs)) |
| `Array` of any of these | a pointer and a count |
| native functions on scalars | the table in [ScalarOperations](ScalarOperations.cs) |
| `if`, `while`, `? :`, `&&`, early `return` | blocks and branches |
| lambdas, and functions that take functions | lowered in place at each call, so no function value is left |
| `Map`, `MapRange`, `Reduce`, `All`, `Any`, a map with indices, a map over two arrays | counted loops |

Everything else ends the lowering with an `UnsupportedConstructException` that names the construct and the function it is
in: among others sum types, `String`, `Character`, `List`, `Buffer`, division and remainder of integers, equality of
records, functions kept in records or chosen by a condition, and lambdas that assign to a name outside them. Integer division is left out because it faults on a
divisor of 0, which nothing here handles yet.

## Rules it keeps

- Floating-point operations keep their order and are never merged.
- The second operand of `&&` and `||`, and each side of a conditional, run only when they are needed.
- A lambda has the values that the names around it had where it was written.
- A conversion that the program defines is called, and none is made up between two records.
- Reading an array outside its bounds is not checked, as in the C++ of a release build.
- An array is filled before its address is stored or passed on.
