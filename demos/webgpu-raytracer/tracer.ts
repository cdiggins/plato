// Runs the generated ray tracer and denoiser on the GPU.
import type { Camera, Daylight, Material } from './generated/plato.g';
import library from './generated/plato.wgsl';
import shell from './shell.wgsl';
import layouts from './generated/plato.layout.json';
import { pack } from './buffers';
import type { Scene } from './scene';

/** How far apart the pixels are that each pass of the filter averages. */
export const STEPS = [1, 2, 4, 8, 16];

const PASSES = ['survey', 'addSample', 'estimate', 'smoothOut'] as const;
type Pass = typeof PASSES[number];

interface Picture { columns: number; rows: number; camera: GPUBuffer; guides: GPUBuffer; pixels: GPUBuffer }

/** The buffer at each binding of shell.wgsl that a pass uses. */
type Bindings = { [binding: number]: GPUBuffer };

export class Tracer {
    /** Samples per pixel added since the camera last moved. */
    samples = 0;

    private readonly scene: Bindings;
    private readonly progress: GPUBuffer;
    private readonly daylight: GPUBuffer;
    private readonly steps: readonly GPUBuffer[];
    private readonly times?: { set: GPUQuerySet; resolved: GPUBuffer; read: GPUBuffer };
    private picture?: Picture;
    private previous?: Picture;
    private estimates: GPUBuffer[] = [];
    private seed = 0;

    static async create(scene: Scene): Promise<Tracer> {
        const adapter = await navigator.gpu?.requestAdapter({ powerPreference: 'high-performance' });
        if (!adapter) throw new Error('This browser has no WebGPU adapter.');
        const timed = adapter.features.has('timestamp-query');
        const { maxBufferSize, maxStorageBufferBindingSize } = adapter.limits;      // for large pictures
        const device = await adapter.requestDevice({
            requiredFeatures: timed ? ['timestamp-query'] : [], requiredLimits: { maxBufferSize, maxStorageBufferBindingSize },
        });
        const module = device.createShaderModule({ code: library + shell });
        const errors = (await module.getCompilationInfo()).messages.filter(m => m.type === 'error');
        if (errors.length) throw new Error(errors.map(m => `${m.lineNum}: ${m.message}`).join('\n'));
        const format = navigator.gpu.getPreferredCanvasFormat();
        const show = (entryPoint: string) => device.createRenderPipelineAsync({
            layout: 'auto', vertex: { module, entryPoint: 'wholePicture' }, fragment: { module, entryPoint, targets: [{ format }] },
        });
        const [mean, estimate, ...passes] = await Promise.all([show('showMean'), show('showEstimate'),
            ...PASSES.map(entryPoint => device.createComputePipelineAsync({ layout: 'auto', compute: { module, entryPoint } }))]);
        const pipelines = Object.fromEntries(PASSES.map((name, i) => [name, passes[i]])) as Record<Pass, GPUComputePipeline>;
        return new Tracer(device, format, pipelines, { mean, estimate }, timed, scene);
    }

    private constructor(readonly device: GPUDevice, readonly format: GPUTextureFormat,
        private readonly pipelines: Record<Pass, GPUComputePipeline>,
        private readonly shows: { mean: GPURenderPipeline, estimate: GPURenderPipeline }, timed: boolean, scene: Scene) {
        this.scene = {
            1: this.storage(pack('Node', scene.nodes)),
            2: this.storage(pack('Triangle', scene.triangles)),
            3: this.storage(pack('Normals', scene.normals)),
            4: this.storage(pack('Material', scene.materials)),
        };
        this.progress = this.uniform(16);
        this.daylight = this.uniform(layouts.Daylight.size);
        this.steps = STEPS.map(step => {
            const buffer = this.uniform(16);
            device.queue.writeBuffer(buffer, 0, new Int32Array([step]));
            return buffer;
        });
        if (timed)
            this.times = {
                set: device.createQuerySet({ type: 'timestamp', count: 2 }),
                resolved: device.createBuffer({ size: 16, usage: GPUBufferUsage.QUERY_RESOLVE | GPUBufferUsage.COPY_SRC }),
                read: device.createBuffer({ size: 16, usage: GPUBufferUsage.MAP_READ | GPUBufferUsage.COPY_DST }),
            };
    }

    /** Replaces one material, from the next picture on. */
    setMaterial(index: number, material: Material): void {
        this.device.queue.writeBuffer(this.scene[4], index * layouts.Material.size, pack('Material', [material]));
    }

    /**
     * Starts a new picture from this camera, in this light. With `keep`, it starts from the samples of the
     * previous picture that show the same surfaces, which is right only when nothing but the camera changed.
     */
    look(camera: Camera, day: Daylight, keep = false): Promise<number> {
        [this.previous, this.picture] = [this.picture, this.previous];
        const [columns, rows] = [camera.Columns, camera.Rows];
        if (this.picture?.columns !== columns || this.picture.rows !== rows) {
            if (this.picture) for (const b of [this.picture.camera, this.picture.guides, this.picture.pixels]) b.destroy();
            const array = (size: number) => this.array(size * columns * rows);
            this.picture = {
                columns, rows, camera: this.uniform(layouts.Camera.size),
                guides: array(layouts.Guide.size), pixels: array(layouts.Pixel.size),
            };
        }
        if (this.estimates[0]?.size !== layouts.Estimate.size * columns * rows) {
            for (const b of this.estimates) b.destroy();
            this.estimates = [0, 1].map(() => this.array(layouts.Estimate.size * columns * rows));
        }
        const carried = keep && this.previous !== undefined && this.samples > 0;
        const old = this.previous ?? this.picture;
        this.device.queue.writeBuffer(this.picture.camera, 0, pack('Camera', [camera]));
        this.device.queue.writeBuffer(this.daylight, 0, pack('Daylight', [day]));
        this.samples = 0;
        if (!carried) this.seed = 0;
        this.device.queue.writeBuffer(this.progress, 0, new Int32Array([this.seed, carried ? 1 : 0]));
        const { guides, pixels } = this.picture;
        // Without a previous picture its place is taken by buffers that are not read.
        const from = old === this.picture ? { 8: this.scene[1], 9: this.scene[2] } : { 8: old.guides, 9: old.pixels };
        return this.compute(pass => this.dispatch(pass, 'survey', { ...this.scene, 6: this.progress, 7: old.camera, ...from, 10: guides, 11: pixels }));
    }

    /** Goes on with the random numbers of a later sample, for a picture that shares none with an earlier one. */
    skipTo(sample: number): void { this.seed = sample; }

    /** Adds one sample per pixel. Returns the milliseconds it took. */
    addSample(): Promise<number> {
        this.device.queue.writeBuffer(this.progress, 0, new Int32Array([this.seed++]));
        this.samples++;
        return this.compute(pass => this.dispatch(pass, 'addSample',
            { ...this.scene, 5: this.daylight, 6: this.progress, 11: this.picture!.pixels }));
    }

    /** Works out the picture that `show` draws with `denoised`. Returns the milliseconds it took. */
    denoise(): Promise<number> {
        return this.compute(pass => {
            const { guides, pixels } = this.picture!;
            this.dispatch(pass, 'estimate', { 12: guides, 13: pixels, 15: this.estimates[0] });
            this.steps.forEach((step, i) => this.dispatch(pass, 'smoothOut',
                { 4: this.scene[4], 12: guides, 14: this.estimates[i % 2], 15: this.estimates[(i + 1) % 2], 16: step }));
        });
    }

    /** Draws the average of the samples so far, or what the denoiser made of it. The view must have the camera's size. */
    show(view: GPUTextureView, denoised: boolean): void {
        const pipeline = denoised ? this.shows.estimate : this.shows.mean;
        const buffers: Bindings = denoised
            ? { 0: this.picture!.camera, 14: this.estimate } : { 0: this.picture!.camera, 13: this.picture!.pixels };
        const encoder = this.device.createCommandEncoder();
        const pass = encoder.beginRenderPass({ colorAttachments: [{ view, loadOp: 'clear', storeOp: 'store' }] });
        pass.setPipeline(pipeline);
        pass.setBindGroup(0, this.bind(pipeline, buffers));
        pass.draw(3);
        pass.end();
        this.device.queue.submit([encoder.finish()]);
    }

    /** The Pixel and the Estimate of every pixel, row by row, as numbers. */
    async read(): Promise<{ pixels: Float32Array, estimates: Float32Array }> {
        return { pixels: await this.copyOf(this.picture!.pixels), estimates: await this.copyOf(this.estimate) };
    }

    private get estimate(): GPUBuffer { return this.estimates[STEPS.length % 2]; }

    private async copyOf(buffer: GPUBuffer): Promise<Float32Array> {
        const copy = this.device.createBuffer({ size: buffer.size, usage: GPUBufferUsage.MAP_READ | GPUBufferUsage.COPY_DST });
        const encoder = this.device.createCommandEncoder();
        encoder.copyBufferToBuffer(buffer, 0, copy, 0, buffer.size);
        this.device.queue.submit([encoder.finish()]);
        await copy.mapAsync(GPUMapMode.READ);
        const result = new Float32Array(copy.getMappedRange().slice(0));
        copy.destroy();
        return result;
    }

    /** Runs a compute pass, and returns its milliseconds by the GPU's clock, or by ours when it has none. */
    private async compute(encode: (pass: GPUComputePassEncoder) => void): Promise<number> {
        const began = performance.now();
        const encoder = this.device.createCommandEncoder();
        const pass = encoder.beginComputePass(this.times && {
            timestampWrites: { querySet: this.times.set, beginningOfPassWriteIndex: 0, endOfPassWriteIndex: 1 },
        });
        encode(pass);
        pass.end();
        if (this.times) {
            encoder.resolveQuerySet(this.times.set, 0, 2, this.times.resolved, 0);
            encoder.copyBufferToBuffer(this.times.resolved, 0, this.times.read, 0, 16);
        }
        this.device.queue.submit([encoder.finish()]);
        if (!this.times) {
            await this.device.queue.onSubmittedWorkDone();
            return performance.now() - began;
        }
        await this.times.read.mapAsync(GPUMapMode.READ);
        const [start, end] = new BigUint64Array(this.times.read.getMappedRange());
        this.times.read.unmap();
        return Number(end - start) / 1e6;
    }

    /** One run of a pass over the whole picture. */
    private dispatch(pass: GPUComputePassEncoder, name: Pass, buffers: Bindings): void {
        const { columns, rows, camera } = this.picture!;
        pass.setPipeline(this.pipelines[name]);
        pass.setBindGroup(0, this.bind(this.pipelines[name], { 0: camera, ...buffers }));
        pass.dispatchWorkgroups(Math.ceil(columns / 8), Math.ceil(rows / 8));
    }

    private bind(pipeline: GPUComputePipeline | GPURenderPipeline, buffers: Bindings): GPUBindGroup {
        return this.device.createBindGroup({
            layout: pipeline.getBindGroupLayout(0),
            entries: Object.entries(buffers).map(([binding, buffer]) => ({ binding: Number(binding), resource: { buffer } })),
        });
    }

    private uniform(size: number): GPUBuffer {
        return this.device.createBuffer({ size, usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST });
    }

    private array(size: number): GPUBuffer {
        return this.device.createBuffer({ size, usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_SRC | GPUBufferUsage.COPY_DST });
    }

    private storage(bytes: ArrayBuffer): GPUBuffer {
        const buffer = this.array(bytes.byteLength);
        this.device.queue.writeBuffer(buffer, 0, bytes);
        return buffer;
    }
}
