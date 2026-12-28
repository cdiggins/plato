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
| An `Array<T>` parameter | `ptr<storage, array<T>, read>`: pass `&binding` |
| `Twice(x: Number)` | `Twice_Number`: WGSL has no overloads, so a name carries its parameter types |
| `c ? a : b` | `select` when both sides are cheap, else an `if`, so only the chosen side runs |

`Number` has 32 bits here and 64 in the TypeScript output, so the two agree closely, not exactly. Integers wrap in WGSL and do not in TypeScript: apply `BitwiseOr(0)` where they must agree.

Array parameters need the WGSL language feature `unrestricted_pointer_parameters`.

## Not emitted

Function values, strings, array literals, arrays anywhere but in a parameter, `List` and `Buffer`, sum types, static calls such as `Number.Pi`, recursion, and every function that calls one of these. Each is listed at the end of `plato.wgsl`.

## Files

`WgslWriter.cs` chooses the functions and writes the files. `WgslBodyWriter.cs` renders one body, `WgslTypes.cs` holds type names and layouts, and `WgslIntrinsics.cs` the operators and built-in functions. Tests are in [WgslWriterTests.cs](../../tests/PlatoTests/Emission/WgslWriterTests.cs).
