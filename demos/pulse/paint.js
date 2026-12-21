// One instanced batch. CPU supplies geometry in design units. WebGPU rasterizes
// rounded rectangles and capsules, and samples browser-rasterized glyph runs.
const shader = `
struct V {
    @builtin(position) pos: vec4f,
    @location(0) local: vec2f,
    @location(1) shape: vec3f,
    @location(2) color: vec4f,
    @location(3) uv: vec2f
}
@vertex fn vs(@builtin(vertex_index) i: u32, @location(0) rect: vec4f,
              @location(1) axis: vec4f, @location(2) color: vec4f,
              @location(3) tile: vec4f) -> V {
    let corners = array<vec2f,6>(vec2f(-1,-1),vec2f(1,-1),vec2f(-1,1),
                                 vec2f(-1,1),vec2f(1,-1),vec2f(1,1));
    let p = corners[i] * (rect.zw + 1.5);
    let world = rect.xy + axis.xy * p.x + vec2f(-axis.y,axis.x) * p.y;
    var v: V;
    v.pos = vec4f(world / vec2f(600,-370) + vec2f(-1,1),0,1);
    v.local = p;
    v.shape = vec3f(rect.zw,axis.z);
    v.color = color;
    v.uv = (tile.xy + p * 2.0) / 2048.0;
    return v;
}
@group(0) @binding(0) var atlas: texture_2d<f32>;
@group(0) @binding(1) var samp: sampler;
@fragment fn fs(v: V) -> @location(0) vec4f {
    let r = max(v.shape.z,0.0);
    let d = abs(v.local) - v.shape.xy + r;
    let dist = length(max(d,vec2f(0))) + min(max(d.x,d.y),0.0) - r;
    let edge = max(fwidth(dist),0.001);
    let mask = clamp(0.5 - dist/edge,0.0,1.0);
    let glyph = textureSampleLevel(atlas,samp,v.uv,0).a;
    return vec4f(v.color.rgb,v.color.a * select(mask,glyph,v.shape.z < 0.0));
}`;

function label(m) {
    return m.Kind === 2 ? String(m.Digit) : m.Caption;
}
function font(m) {
    return (m.Size >= 20 ? 'bold ' : '600 ') + m.Size + 'px "Segoe UI", sans-serif';
}

export async function webgpu(canvas) {
    const adapter = await navigator.gpu?.requestAdapter();
    if (!adapter) throw Error('No WebGPU adapter');
    const device = await adapter.requestDevice();
    const format = navigator.gpu.getPreferredCanvasFormat();
    const module = device.createShaderModule({code: shader});
    const blend = {srcFactor:'src-alpha', dstFactor:'one-minus-src-alpha'};
    const pipeline = await device.createRenderPipelineAsync({
        layout:'auto',
        vertex:{module, entryPoint:'vs', buffers:[{
            arrayStride:64, stepMode:'instance',
            attributes:[0,1,2,3].map(i => ({shaderLocation:i, offset:i*16, format:'float32x4'}))
        }]},
        fragment:{module, entryPoint:'fs', targets:[{format, blend:{color:blend, alpha:{}}}]}
    });
    const ctx = canvas.getContext('webgpu');
    ctx.configure({device,format});
    const sheet = document.createElement('canvas');
    sheet.width = sheet.height = 2048;
    const pen = sheet.getContext('2d');
    pen.scale(2,2);
    pen.textBaseline = 'middle';
    pen.fillStyle = 'white';
    const atlas = device.createTexture({size:[2048,2048],format:'rgba8unorm',
        usage:GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST | GPUTextureUsage.RENDER_ATTACHMENT});
    const group = device.createBindGroup({layout:pipeline.getBindGroupLayout(0), entries:[
        {binding:0,resource:atlas.createView()},
        {binding:1,resource:device.createSampler({minFilter:'linear',magFilter:'linear'})}
    ]});
    const cache = new Map();
    let left = 0, top = 0, row = 0, dirty = false;
    function glyph(m) {
        const key = m.Size + ':' + label(m);
        if (!cache.has(key)) {
            pen.font = font(m);
            const w = Math.ceil(pen.measureText(label(m)).width) + 8, h = m.Size + 16;
            if (left + w > 1024) { left = 0; top += row; row = 0; }
            if (top + h > 1024) throw Error('Text atlas full');
            pen.fillText(label(m),left+4,top+h/2);
            cache.set(key,[w,h,2*left+w,2*top+h]);
            left += w + 5;
            row = Math.max(row,h+5);
            dirty = true;
        }
        return cache.get(key);
    }
    let data, buffer;
    return items => {
        const n = items.Count();
        if (!data || data.length < n*16) {
            buffer?.destroy();
            data = new Float32Array(16*n);
            buffer = device.createBuffer({size:data.byteLength, usage:GPUBufferUsage.VERTEX | GPUBufferUsage.COPY_DST});
        }
        for (let i=0; i<n; i++) {
            const m = items.At(i), {X,Y,W,H} = m.Bounds;
            let x=X+W/2, y=Y+H/2, w=W, h=H, dx=1, dy=0, u=0, v=0;
            let r = Math.min(m.Size,W/2,H/2);
            if (m.Kind === 3) {
                const len = Math.hypot(W-X,H-Y);
                x=(X+W)/2; y=(Y+H)/2;
                dx=(W-X)/(len||1); dy=(H-Y)/(len||1);
                w=len+m.Size; h=m.Size; r=h/2;
            } else if (m.Kind) {
                [w,h,u,v] = glyph(m);
                if (!W) x += w/2-4;
                r = -1;
            }
            data.set([x,y,w/2,h/2,dx,dy,r,0,(m.Ink>>16)/255,((m.Ink>>8)&255)/255,
                (m.Ink&255)/255,m.Alpha,u,v,0,0],i*16);
        }
        if (dirty) {
            device.queue.copyExternalImageToTexture({source:sheet},{texture:atlas},[2048,2048]);
            dirty = false;
        }
        device.queue.writeBuffer(buffer,0,data,0,n*16);
        const enc = device.createCommandEncoder();
        const pass = enc.beginRenderPass({colorAttachments:[{view:ctx.getCurrentTexture().createView(),
            clearValue:[0.055,0.063,0.102,1],loadOp:'clear',storeOp:'store'}]});
        pass.setPipeline(pipeline);
        pass.setBindGroup(0,group);
        pass.setVertexBuffer(0,buffer);
        pass.draw(6,n);
        pass.end();
        device.queue.submit([enc.finish()]);
    };
}

export function fallback(canvas) {
    const ctx = canvas.getContext('2d');
    return items => {
        ctx.setTransform(canvas.width/1200,0,0,canvas.height/740,0,0);
        ctx.clearRect(0,0,1200,740);
        ctx.lineCap = 'round';
        ctx.textBaseline = 'middle';
        for (let i=0; i<items.Count(); i++) {
            const m = items.At(i), {X,Y,W,H} = m.Bounds;
            ctx.globalAlpha = m.Alpha;
            ctx.fillStyle = ctx.strokeStyle = '#' + m.Ink.toString(16).padStart(6,'0');
            ctx.beginPath();
            if (!m.Kind) {
                ctx.roundRect(X,Y,W,H,m.Size);
                ctx.fill();
            } else if (m.Kind === 3) {
                ctx.moveTo(X,Y); ctx.lineTo(W,H); ctx.lineWidth=m.Size; ctx.stroke();
            } else {
                ctx.font = font(m);
                ctx.textAlign = W ? 'center' : 'left';
                ctx.fillText(label(m),X+W/2,Y+H/2);
            }
        }
    };
}
