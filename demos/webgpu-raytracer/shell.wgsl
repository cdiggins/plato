// Bindings and entry points. Everything they call is generated from Plato.

// carried is 1 where samples of the previous picture may be kept.
struct Progress { sample: i32, carried: i32 }

@group(0) @binding(0) var<uniform> camera: Camera;
@group(0) @binding(1) var<storage, read> nodes: array<Node>;
@group(0) @binding(2) var<storage, read> triangles: array<Triangle>;
@group(0) @binding(3) var<storage, read> normals: array<Normals>;
@group(0) @binding(4) var<storage, read> materials: array<Material>;
@group(0) @binding(5) var<uniform> day: Daylight;
@group(0) @binding(6) var<uniform> progress: Progress;

// The previous picture, and the one being made.
@group(0) @binding(7) var<uniform> oldCamera: Camera;
@group(0) @binding(8) var<storage, read> oldGuides: array<Guide>;
@group(0) @binding(9) var<storage, read> oldPixels: array<Pixel>;
@group(0) @binding(10) var<storage, read_write> newGuides: array<Guide>;
@group(0) @binding(11) var<storage, read_write> newPixels: array<Pixel>;

// The filter, which reads the estimates of the pass before and writes its own.
@group(0) @binding(12) var<storage, read> guides: array<Guide>;
@group(0) @binding(13) var<storage, read> pixels: array<Pixel>;
@group(0) @binding(14) var<storage, read> estimates: array<Estimate>;
@group(0) @binding(15) var<storage, read_write> newEstimates: array<Estimate>;
@group(0) @binding(16) var<uniform> step: vec4i;

fn isOutside(id: vec3u) -> bool { return i32(id.x) >= camera.Columns || i32(id.y) >= camera.Rows; }
fn indexOf(id: vec3u) -> i32 { return i32(id.y) * camera.Columns + i32(id.x); }

// Starts a picture: finds the surface behind every pixel, and what is known of it already.
@compute @workgroup_size(8, 8)
fn survey(@builtin(global_invocation_id) id: vec3u) {
    if (isOutside(id)) { return; }
    let guide = GuideAt_Camera_Integer_Integer_ArrayNode_ArrayTriangle_ArrayNormals(
        camera, i32(id.x), i32(id.y), &nodes, &triangles, &normals);
    newGuides[indexOf(id)] = guide;
    var pixel = NoPixel();
    if (progress.carried == 1) {
        pixel = Carried_Guide_Camera_Camera_ArrayGuide_ArrayPixel_ArrayMaterial(
            guide, camera, oldCamera, &oldGuides, &oldPixels, &materials);
    }
    newPixels[indexOf(id)] = pixel;
}

// Adds one sample to every pixel.
@compute @workgroup_size(8, 8)
fn addSample(@builtin(global_invocation_id) id: vec3u) {
    if (isOutside(id)) { return; }
    let sight = Sample_Camera_Integer_Integer_Integer_Daylight_ArrayNode_ArrayTriangle_ArrayNormals_ArrayMaterial(
        camera, i32(id.x), i32(id.y), progress.sample, day, &nodes, &triangles, &normals, &materials);
    newPixels[indexOf(id)] = WithSample_Pixel_Sight(newPixels[indexOf(id)], sight);
}

@compute @workgroup_size(8, 8)
fn estimate(@builtin(global_invocation_id) id: vec3u) {
    if (isOutside(id)) { return; }
    newEstimates[indexOf(id)] = FirstEstimate_Camera_Integer_Integer_ArrayGuide_ArrayPixel(
        camera, i32(id.x), i32(id.y), &guides, &pixels);
}

@compute @workgroup_size(8, 8)
fn smoothOut(@builtin(global_invocation_id) id: vec3u) {
    if (isOutside(id)) { return; }
    newEstimates[indexOf(id)] = Smoothed_Camera_Integer_Integer_Integer_ArrayGuide_ArrayEstimate_ArrayMaterial(
        camera, i32(id.x), i32(id.y), step.x, &guides, &estimates, &materials);
}

struct Corner { @builtin(position) position: vec4f }

@vertex
fn wholePicture(@builtin(vertex_index) i: u32) -> Corner {
    return Corner(vec4f(vec2f(f32(i & 1u), f32(i >> 1u)) * 4.0 - 1.0, 0.0, 1.0));
}

@fragment
fn showMean(@builtin(position) position: vec4f) -> @location(0) vec4f {
    return vec4f(ShownColor_Vector3D(Mean_Pixel(pixels[indexOf(vec3u(position.xyz))])), 1.0);
}

@fragment
fn showEstimate(@builtin(position) position: vec4f) -> @location(0) vec4f {
    let i = indexOf(vec3u(position.xyz));
    return vec4f(ShownColor_Vector3D(Restored_Estimate(estimates[i])), 1.0);
}
