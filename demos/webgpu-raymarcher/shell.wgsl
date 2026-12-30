// What Plato cannot say: where the GPU finds its inputs, and which functions it starts. The picture is in plato/.

@group(0) @binding(0) var<uniform> scene: Scene;
@group(0) @binding(1) var<uniform> side: vec4f;     // samples across a pixel

// One triangle that covers the canvas.
@vertex
fn corners(@builtin(vertex_index) i: u32) -> @builtin(position) vec4f {
    return vec4f(vec2f(f32(i & 1u), f32(i >> 1u)) * 4.0 - 1.0, 0.0, 1.0);
}

@fragment
fn draw(@builtin(position) position: vec4f) -> @location(0) vec4f {
    let pixel = floor(position.xy);
    return vec4f(PixelColor_Scene_Number_Number_Number(scene, pixel.x, pixel.y, side.x), 1.0);
}
