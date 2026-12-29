// The tracer's bindings and entry points, after the library and picture.wgsl.

@group(0) @binding(0) var<storage, read> nodes: array<Node>;
@group(0) @binding(1) var<storage, read> triangles: array<Triangle>;
@group(0) @binding(2) var<storage, read> normals: array<Normals>;
@group(0) @binding(3) var<storage, read> materials: array<Material>;
@group(0) @binding(4) var<uniform> day: Daylight;
@group(0) @binding(5) var<uniform> number: vec4i;       // of the sample

// Starts a picture.
@compute @workgroup_size(8, 8)
fn survey(@builtin(global_invocation_id) id: vec3u) {
    if (isOutside(id)) { return; }
    let guide = GuideAt_Camera_Integer_Integer_ArrayNode_ArrayTriangle_ArrayNormals_ArrayMaterial(
        camera, i32(id.x), i32(id.y), &nodes, &triangles, &normals, &materials);
    startPixel(id, guide, ReachOf_Guide_ArrayMaterial(guide, &materials));
}

// Adds one sample to every pixel.
@compute @workgroup_size(8, 8)
fn addSample(@builtin(global_invocation_id) id: vec3u) {
    if (isOutside(id)) { return; }
    addSight(id, Sample_Camera_Integer_Integer_Integer_Daylight_ArrayNode_ArrayTriangle_ArrayNormals_ArrayMaterial(
        camera, i32(id.x), i32(id.y), number.x, day, &nodes, &triangles, &normals, &materials));
}
