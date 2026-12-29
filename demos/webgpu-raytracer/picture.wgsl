// The picture that a tracer makes and the denoiser reads, for the tracer's own passes: put this between the
// library and the tracer's shader, and bind group 1 with Denoiser.toStart, toAdd or toSee. A pass that starts
// a picture calls startPixel for every pixel, and one that adds a sample calls addSight. They take four and one of
// the storage buffers that a stage may use, which are eight unless the device was asked for more.
// The library must hold plato/denoiser.plato and the Camera and Sight of plato/tracer.plato.

@group(1) @binding(0) var<uniform> camera: Camera;
@group(1) @binding(1) var<storage, read_write> newGuides: array<Guide>;
@group(1) @binding(2) var<storage, read_write> newPixels: array<Pixel>;

// The previous picture. carried is 1 where its samples may be kept.
@group(1) @binding(3) var<uniform> oldCamera: Camera;
@group(1) @binding(4) var<storage, read> oldGuides: array<Guide>;
@group(1) @binding(5) var<storage, read> oldPixels: array<Pixel>;
@group(1) @binding(6) var<uniform> carried: vec4i;

fn isOutside(id: vec3u) -> bool { return i32(id.x) >= camera.Columns || i32(id.y) >= camera.Rows; }
fn indexOf(id: vec3u) -> i32 { return i32(id.y) * camera.Columns + i32(id.x); }

// Starts a pixel with the surface behind it, and what is known of that surface already.
fn startPixel(id: vec3u, guide: Guide, reach: f32) {
    newGuides[indexOf(id)] = guide;
    var pixel = NoPixel();
    if (carried.x == 1) {
        pixel = Carried_Guide_Number_Camera_Camera_ArrayGuide_ArrayPixel(guide, reach, camera, oldCamera, &oldGuides, &oldPixels);
    }
    newPixels[indexOf(id)] = pixel;
}

fn addSight(id: vec3u, sight: Sight) {
    newPixels[indexOf(id)] = WithSample_Pixel_Sight(newPixels[indexOf(id)], sight);
}
