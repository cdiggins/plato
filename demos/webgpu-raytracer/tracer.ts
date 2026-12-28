// Runs the generated ray tracer on the GPU, one sample per pixel at a time.
import type { Camera, Daylight, Material } from './generated/plato.g';
import library from './generated/plato.wgsl';
import shell from './shell.wgsl';
import layouts from './generated/plato.layout.json';
import { pack } from './buffers';
import type { Scene } from './scene';

export class Tracer {
    /** Samples per pixel summed so far. */
    samples = 0;

    private readonly progress: GPUBuffer;
    private readonly addPipeline: GPUComputePipeline;
    private readonly showPipeline: GPURenderPipeline;
    private readonly sceneBuffers: readonly GPUBuffer[];
    private readonly times?: { set: GPUQuerySet; resolved: GPUBuffer; read: GPUBuffer };
    private readonly daylight: GPUBuffer;
    private camera!: GPUBuffer;
    private sums!: GPUBuffer;
    private size: readonly [number, number] = [0, 0];

    static async create(scene: Scene): Promise<Tracer> {
        const adapter = await navigator.gpu?.requestAdapter({ powerPreference: 'high-performance' });
        if (!adapter) throw new Error('This browser has no WebGPU adapter.');
        const timed = adapter.features.has('timestamp-query');
        const device = await adapter.requestDevice({ requiredFeatures: timed ? ['timestamp-query'] : [] });
        const module = device.createShaderModule({ code: library + shell });
        const errors = (await module.getCompilationInfo()).messages.filter(m => m.type === 'error');
        if (errors.length) throw new Error(errors.map(m => `${m.lineNum}: ${m.message}`).join('\n'));
        const format = navigator.gpu.getPreferredCanvasFormat();
        const [add, show] = await Promise.all([
            device.createComputePipelineAsync({ layout: 'auto', compute: { module, entryPoint: 'addSample' } }),
            device.createRenderPipelineAsync({
                layout: 'auto', vertex: { module, entryPoint: 'wholePicture' },
                fragment: { module, entryPoint: 'show', targets: [{ format }] },
            }),
        ]);
        return new Tracer(device, format, add, show, timed, scene);
    }

    private constructor(readonly device: GPUDevice, readonly format: GPUTextureFormat,
        add: GPUComputePipeline, show: GPURenderPipeline, timed: boolean, scene: Scene) {
        this.addPipeline = add;
        this.showPipeline = show;
        this.progress = device.createBuffer({ size: 16, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST });
        this.sceneBuffers = [
            this.storage(pack('Node', scene.nodes)),
            this.storage(pack('Triangle', scene.triangles)),
            this.storage(pack('Normals', scene.normals)),
            this.storage(pack('Material', scene.materials)),
        ];
        this.daylight = this.storage(new ArrayBuffer(layouts.Daylight.size));
        if (timed)
            this.times = {
                set: device.createQuerySet({ type: 'timestamp', count: 2 }),
                resolved: device.createBuffer({ size: 16, usage: GPUBufferUsage.QUERY_RESOLVE | GPUBufferUsage.COPY_SRC }),
                read: device.createBuffer({ size: 16, usage: GPUBufferUsage.MAP_READ | GPUBufferUsage.COPY_DST }),
            };
    }

    /** Replaces one material, from the next picture on. */
    setMaterial(index: number, material: Material): void {
        this.device.queue.writeBuffer(this.sceneBuffers[3], index * layouts.Material.size, pack('Material', [material]));
    }

    /** Starts a new picture from this camera, in this light. */
    look(camera: Camera, day: Daylight): void {
        this.device.queue.writeBuffer(this.daylight, 0, pack('Daylight', [day]));
        const bytes = pack('Camera', [camera]);
        if (this.size[0] !== camera.Columns || this.size[1] !== camera.Rows) {
            this.camera?.destroy();
            this.sums?.destroy();
            this.size = [camera.Columns, camera.Rows];
            this.camera = this.storage(bytes);
            this.sums = this.device.createBuffer({
                size: 16 * camera.Columns * camera.Rows, usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_SRC,
            });
        } else this.device.queue.writeBuffer(this.camera, 0, bytes);
        this.samples = 0;
    }

    /** Adds one sample per pixel. Returns the GPU's milliseconds, or null when it has no clock. */
    async addSample(): Promise<number | null> {
        this.device.queue.writeBuffer(this.progress, 0, new Int32Array([this.samples]));
        const encoder = this.device.createCommandEncoder();
        const pass = encoder.beginComputePass(this.times && {
            timestampWrites: { querySet: this.times.set, beginningOfPassWriteIndex: 0, endOfPassWriteIndex: 1 },
        });
        pass.setPipeline(this.addPipeline);
        pass.setBindGroup(0, this.bind(this.addPipeline, [this.camera, ...this.sceneBuffers, this.sums, this.progress, this.daylight], [0, 1, 2, 3, 4, 5, 6, 7]));
        pass.dispatchWorkgroups(Math.ceil(this.size[0] / 8), Math.ceil(this.size[1] / 8));
        pass.end();
        if (this.times) {
            encoder.resolveQuerySet(this.times.set, 0, 2, this.times.resolved, 0);
            encoder.copyBufferToBuffer(this.times.resolved, 0, this.times.read, 0, 16);
        }
        this.device.queue.submit([encoder.finish()]);
        this.samples++;
        if (!this.times) {
            await this.device.queue.onSubmittedWorkDone();
            return null;
        }
        await this.times.read.mapAsync(GPUMapMode.READ);
        const [start, end] = new BigUint64Array(this.times.read.getMappedRange());
        const ms = Number(end - start) / 1e6;
        this.times.read.unmap();
        return ms;
    }

    /** Draws the average of the samples so far. The view must have the camera's size. */
    show(view: GPUTextureView): void {
        const encoder = this.device.createCommandEncoder();
        const pass = encoder.beginRenderPass({ colorAttachments: [{ view, loadOp: 'clear', storeOp: 'store' }] });
        pass.setPipeline(this.showPipeline);
        pass.setBindGroup(0, this.bind(this.showPipeline, [this.camera, this.sums], [0, 5]));
        pass.draw(3);
        pass.end();
        this.device.queue.submit([encoder.finish()]);
    }

    /** The sums of red, green, blue and the sample count of every pixel, row by row. */
    async read(): Promise<Float32Array> {
        const copy = this.device.createBuffer({ size: this.sums.size, usage: GPUBufferUsage.MAP_READ | GPUBufferUsage.COPY_DST });
        const encoder = this.device.createCommandEncoder();
        encoder.copyBufferToBuffer(this.sums, 0, copy, 0, this.sums.size);
        this.device.queue.submit([encoder.finish()]);
        await copy.mapAsync(GPUMapMode.READ);
        const result = new Float32Array(copy.getMappedRange().slice(0));
        copy.destroy();
        return result;
    }

    private bind(pipeline: GPUComputePipeline | GPURenderPipeline, buffers: readonly GPUBuffer[], slots: readonly number[]): GPUBindGroup {
        return this.device.createBindGroup({
            layout: pipeline.getBindGroupLayout(0),
            entries: buffers.map((buffer, i) => ({ binding: slots[i], resource: { buffer } })),
        });
    }

    private storage(bytes: ArrayBuffer): GPUBuffer {
        const buffer = this.device.createBuffer({ size: bytes.byteLength, usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST });
        this.device.queue.writeBuffer(buffer, 0, bytes);
        return buffer;
    }
}
