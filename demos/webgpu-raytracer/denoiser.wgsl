// The denoiser's own passes, which denoiser.ts runs. They follow the library and picture.wgsl.

@group(0) @binding(0) var<storage, read> guides: array<Guide>;
@group(0) @binding(1) var<storage, read> pixels: array<Pixel>;

// The filter reads the estimates of the pass before and writes its own.
@group(0) @binding(2) var<storage, read> estimates: array<Estimate>;
@group(0) @binding(3) var<storage, read_write> newEstimates: array<Estimate>;
@group(0) @binding(4) var<uniform> step: vec4i;

@compute @workgroup_size(8, 8)
fn estimate(@builtin(global_invocation_id) id: vec3u) {
    if (isOutside(id)) { return; }
    newEstimates[indexOf(id)] = FirstEstimate_Camera_Integer_Integer_ArrayGuide_ArrayPixel(
        camera, i32(id.x), i32(id.y), &guides, &pixels);
}

@compute @workgroup_size(8, 8)
fn smoothOut(@builtin(global_invocation_id) id: vec3u) {
    if (isOutside(id)) { return; }
    newEstimates[indexOf(id)] = Smoothed_Camera_Integer_Integer_Integer_ArrayGuide_ArrayEstimate(
        camera, i32(id.x), i32(id.y), step.x, &guides, &estimates);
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
    return vec4f(ShownColor_Vector3D(Restored_Estimate(estimates[indexOf(vec3u(position.xyz))])), 1.0);
}
