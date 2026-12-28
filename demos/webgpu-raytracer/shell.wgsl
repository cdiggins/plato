// Bindings and entry points. Everything they call is generated from Plato.

struct Progress { samples: i32 }

@group(0) @binding(0) var<storage, read> camera: Camera;
@group(0) @binding(1) var<storage, read> nodes: array<Node>;
@group(0) @binding(2) var<storage, read> triangles: array<Triangle>;
@group(0) @binding(3) var<storage, read> normals: array<Normals>;
@group(0) @binding(4) var<storage, read> materials: array<Material>;
@group(0) @binding(5) var<storage, read_write> sums: array<vec4f>;
@group(0) @binding(6) var<uniform> progress: Progress;
@group(0) @binding(7) var<storage, read> day: Daylight;

// Adds one sample to every pixel.
@compute @workgroup_size(8, 8)
fn addSample(@builtin(global_invocation_id) id: vec3u) {
    let pixel = vec2i(id.xy);
    if (pixel.x >= camera.Columns || pixel.y >= camera.Rows) { return; }
    let i = pixel.y * camera.Columns + pixel.x;
    let light = Sample_Camera_Integer_Integer_Integer_Daylight_ArrayNode_ArrayTriangle_ArrayNormals_ArrayMaterial(
        camera, pixel.x, pixel.y, progress.samples, day, &nodes, &triangles, &normals, &materials);
    let before = select(vec4f(), sums[i], progress.samples > 0);
    sums[i] = before + vec4f(light, 1.0);
}

struct Corner { @builtin(position) position: vec4f }

@vertex
fn wholePicture(@builtin(vertex_index) i: u32) -> Corner {
    return Corner(vec4f(vec2f(f32(i & 1u), f32(i >> 1u)) * 4.0 - 1.0, 0.0, 1.0));
}

@group(0) @binding(0) var<storage, read> shownCamera: Camera;
@group(0) @binding(5) var<storage, read> shownSums: array<vec4f>;

@fragment
fn show(@builtin(position) position: vec4f) -> @location(0) vec4f {
    let sum = shownSums[i32(position.y) * shownCamera.Columns + i32(position.x)];
    return vec4f(ShownColor_Vector3D(sum.rgb / max(sum.a, 1.0)), 1.0);
}
