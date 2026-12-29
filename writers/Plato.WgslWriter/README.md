# Plato.WgslWriter

Emits WGSL, the shader language of WebGPU, from typed Plato programs.

```bat
dotnet run --project src\Plato.CLI -c Release -- <inputFolder> <outputFolder> --wgsl
```

| Output | Contents |
|---|---|
| `plato.wgsl` | Structs and functions, then a comment for everything that was not emitted, with the reason |
| `plato.layout.json` | The size and field offsets of each struct in a storage buffer, for the host that fills it |

The module has no bindings or entry points. Append them by hand, as the [ray tracer's shell](../../demos/webgpu-raytracer/shell.wgsl) does.

## How Plato maps to WGSL

| Plato | WGSL |
|---|---|
| `Number`, `Integer`, `Boolean` | `f32`, `i32`, `bool` |
| `Angle` | `f32`, in radians |
| `Vector2D`, `Vector3D`, `Vector4D`, and the names without `D` | `vec2f`, `vec3f`, `vec4f` |
| Another concrete type whose fields all map | A struct |
| A sum type whose cases carry no data | `i32`, with a constant for each case |
| An `Array<T>` parameter | `ptr<storage, array<T>, read>`: pass `&binding` |
| `Twice(x: Number)` | `Twice_Number`: WGSL has no overloads, so a name carries its parameter types |
| `c ? a : b` | `select` when both sides are cheap, else an `if`, so only the chosen side runs |

`Number` has 32 bits here and 64 in the TypeScript output, so the two agree closely, not exactly. Integers wrap in WGSL and do not in TypeScript: apply `BitwiseOr(0)` where they must agree.

Array parameters need the WGSL language feature `unrestricted_pointer_parameters`.

## Named choices

A sum type whose cases carry no data becomes an `i32`. Its cases are numbered from 0 in the order they are declared.

```plato
type Look = Matte | Gold | Glass;
type Item { Center: Vector3D; Look: Look; }

IsMetal(look: Look): Boolean => look == Look.Gold;
Shine(look: Look): Number => match (look) { Matte => 0.0; Gold => 0.5; Glass => 0.9; };
```

```wgsl
const Look_Matte: i32 = 0;
const Look_Gold: i32 = 1;
const Look_Glass: i32 = 2;
```

Such a type can be a parameter, a result, a local, a struct field, or the element of an array parameter. Its functions carry its own name, as in `Shine_Look`. Code written by hand uses the constants: `if (item.Look == Look_Gold)`.

The layout gives the field the type `i32`. A case in the [TypeScript output](../Plato.TypeScriptWriter/README.md#named-choices) converts to the same number, so the code that writes an `Integer` field, `bytes.setInt32(at, item.Look, true)`, writes this one too. Adding or reordering cases changes the numbers: regenerate both outputs together.

Limits:

- `==`, `!=` and `match` are the only built-in operations. A case has no built-in conversion to or from `Integer`: write a function with a `match`, and call it by name, because a function that relies on an implicit conversion is left out. In WGSL nothing stops a hand-written shell from passing an `i32` that is no case, and `match` treats it as the last one declared.
- A generic type (`type Seen<T> = Yes | No;`) and a type with any case that carries data are not emitted.
- A type is left out, with the reason, when one of its constants would have the name of a type or of another constant. A function whose name is that of a constant is left out too.

## Not emitted

Function values, strings, array literals, arrays anywhere but in a parameter, `List` and `Buffer`, sum types whose cases carry data, static calls such as `Number.Pi` (but `Look.Gold` is emitted), recursion, and every function that calls one of these. Each is listed at the end of `plato.wgsl`, except the functions of a type that is itself listed.

## Files

`WgslWriter.cs` chooses the functions and writes the files. `WgslBodyWriter.cs` renders one body, `WgslTypes.cs` holds type names and layouts, and `WgslIntrinsics.cs` the operators and built-in functions. Tests are in [WgslWriterTests.cs](../../tests/PlatoTests/Emission/WgslWriterTests.cs).
