// Helpers for WebGPU: compiling shaders, creating, binding and reading buffers, and packing Plato values into bytes.

/** Where the WGSL writer put the fields of each struct: the contents of plato.layout.json. */
export type Layouts = Readonly<Record<string, {
    readonly size: number;
    readonly fields: readonly { readonly name: string; readonly type: string; readonly offset: number }[];
}>>;

/** The buffer at each binding of a group that a pipeline uses. */
export type Bindings = { readonly [binding: number]: GPUBuffer };

/** Plato values one after another, at the offsets the WGSL writer reported. */
export function pack(layouts: Layouts, type: string, items: readonly object[]): ArrayBuffer {
    const { size } = layouts[type];
    const bytes = new DataView(new ArrayBuffer(size * items.length));
    items.forEach((item, i) => write(layouts, bytes, i * size, type, item));
    return bytes.buffer as ArrayBuffer;
}

function write(layouts: Layouts, bytes: DataView, at: number, type: string, value: any): void {
    switch (type) {
        case 'f32': bytes.setFloat32(at, value, true); return;
        case 'i32': bytes.setInt32(at, value, true); return;
        case 'vec3f':
            bytes.setFloat32(at, value.X, true);
            bytes.setFloat32(at + 4, value.Y, true);
            bytes.setFloat32(at + 8, value.Z, true);
            return;
        default:
            if (!(type in layouts)) throw new Error(`No layout for ${type}`);
            for (const f of layouts[type].fields) write(layouts, bytes, at + f.offset, f.type, value[f.name]);
    }
}

/** Compiles a shader, or throws what is wrong with it. */
export async function shaderModule(device: GPUDevice, code: string): Promise<GPUShaderModule> {
    const module = device.createShaderModule({ code });
    const errors = (await module.getCompilationInfo()).messages.filter(m => m.type === 'error');
    if (errors.length) throw new Error(errors.map(m => `${m.lineNum}: ${m.message}`).join('\n'));
    return module;
}

export function uniformBuffer(device: GPUDevice, size: number): GPUBuffer {
    return device.createBuffer({ size, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST });
}

export function storageBuffer(device: GPUDevice, size: number): GPUBuffer {
    return device.createBuffer({ size, usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_SRC | GPUBufferUsage.COPY_DST });
}

/** The buffers for one group of a pipeline whose layout is 'auto', which must use each of them. */
export function bindGroup(device: GPUDevice, pipeline: GPUComputePipeline | GPURenderPipeline, group: number, buffers: Bindings): GPUBindGroup {
    return device.createBindGroup({
        layout: pipeline.getBindGroupLayout(group),
        entries: Object.entries(buffers).map(([binding, buffer]) => ({ binding: Number(binding), resource: { buffer } })),
    });
}

/** What a storage buffer holds, as numbers. */
export async function numbersIn(device: GPUDevice, buffer: GPUBuffer): Promise<Float32Array> {
    const copy = device.createBuffer({ size: buffer.size, usage: GPUBufferUsage.MAP_READ | GPUBufferUsage.COPY_DST });
    const encoder = device.createCommandEncoder();
    encoder.copyBufferToBuffer(buffer, 0, copy, 0, buffer.size);
    device.queue.submit([encoder.finish()]);
    await copy.mapAsync(GPUMapMode.READ);
    const result = new Float32Array(copy.getMappedRange().slice(0));
    copy.destroy();
    return result;
}
