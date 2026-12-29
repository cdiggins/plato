// Runs the generated ray tracer on the GPU, and the denoiser on what it makes.
import type { Camera, Daylight, Material } from './generated/plato.g';
import library from './generated/plato.wgsl';
import picture from './picture.wgsl';
import shell from './shell.wgsl';
import layouts from './generated/plato.layout.json';
import { Denoiser } from './denoiser';
import { bindGroup, pack, shaderModule, storageBuffer, uniformBuffer, type Bindings } from './gpu';
import type { Scene } from './scene';

const packed = (type: keyof typeof layouts, items: readonly object[]) => pack(layouts, type, items);

interface Pipelines { readonly survey: GPUComputePipeline; readonly addSample: GPUComputePipeline }

export class Tracer {
    /** Samples per pixel added since the camera last moved. */
    samples = 0;

    private readonly scene: Bindings;
    private readonly number: GPUBuffer;
    private readonly daylight: GPUBuffer;
    private readonly times?: { set: GPUQuerySet; resolved: GPUBuffer; read: GPUBuffer };
    private seed = 0;

    static async create(scene: Scene): Promise<Tracer> {
        const adapter = await navigator.gpu?.requestAdapter({ powerPreference: 'high-performance' });
        if (!adapter) throw new Error('This browser has no WebGPU adapter.');
        const timed = adapter.features.has('timestamp-query');
        const { maxBufferSize, maxStorageBufferBindingSize } = adapter.limits;      // for large pictures
        const device = await adapter.requestDevice({
            requiredFeatures: timed ? ['timestamp-query'] : [], requiredLimits: { maxBufferSize, maxStorageBufferBindingSize },
        });
        const format = navigator.gpu.getPreferredCanvasFormat();
        const module = await shaderModule(device, library + picture + shell);
        const compute = (entryPoint: string) => device.createComputePipelineAsync({ layout: 'auto', compute: { module, entryPoint } });
        const [survey, addSample, denoiser] = await Promise.all([
            compute('survey'), compute('addSample'), Denoiser.create(device, library, layouts, format)]);
        return new Tracer(device, format, denoiser, { survey, addSample }, timed, scene);
    }

    private constructor(readonly device: GPUDevice, readonly format: GPUTextureFormat, readonly denoiser: Denoiser,
        private readonly pipelines: Pipelines, timed: boolean, scene: Scene) {
        this.scene = {
            0: this.storage(packed('Node', scene.nodes)),
            1: this.storage(packed('Triangle', scene.triangles)),
            2: this.storage(packed('Normals', scene.normals)),
            3: this.storage(packed('Material', scene.materials)),
        };
        this.number = uniformBuffer(device, 16);
        this.daylight = uniformBuffer(device, layouts.Daylight.size);
        if (timed)
            this.times = {
                set: device.createQuerySet({ type: 'timestamp', count: 2 }),
                resolved: device.createBuffer({ size: 16, usage: GPUBufferUsage.QUERY_RESOLVE | GPUBufferUsage.COPY_SRC }),
                read: device.createBuffer({ size: 16, usage: GPUBufferUsage.MAP_READ | GPUBufferUsage.COPY_DST }),
            };
    }

    /** Replaces one material, from the next picture on. */
    setMaterial(index: number, material: Material): void {
        this.device.queue.writeBuffer(this.scene[3], index * layouts.Material.size, packed('Material', [material]));
    }

    /**
     * Starts a new picture from this camera, in this light. With `keep`, it starts from the samples of the
     * previous picture that show the same surfaces, which is right only when nothing but the camera changed.
     */
    look(camera: Camera, day: Daylight, keep = false): Promise<number> {
        const carried = this.denoiser.begin(camera, keep && this.samples > 0);
        this.device.queue.writeBuffer(this.daylight, 0, packed('Daylight', [day]));
        this.samples = 0;
        if (!carried) this.seed = 0;
        const { survey } = this.pipelines;
        return this.compute(pass => this.dispatch(pass, survey, this.scene, this.denoiser.toStart(survey)));
    }

    /** Goes on with the random numbers of a later sample, for a picture that shares none with an earlier one. */
    skipTo(sample: number): void { this.seed = sample; }

    /** Adds one sample per pixel. Returns the milliseconds it took. */
    addSample(): Promise<number> {
        this.device.queue.writeBuffer(this.number, 0, new Int32Array([this.seed++]));
        this.samples++;
        const { addSample } = this.pipelines;
        return this.compute(pass => this.dispatch(pass, addSample,
            { ...this.scene, 4: this.daylight, 5: this.number }, this.denoiser.toAdd(addSample)));
    }

    /** Runs the denoiser. Returns the milliseconds it took. */
    denoise(): Promise<number> { return this.compute(pass => this.denoiser.denoise(pass)); }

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
    private dispatch(pass: GPUComputePassEncoder, pipeline: GPUComputePipeline, buffers: Bindings, picture: GPUBindGroup): void {
        pass.setPipeline(pipeline);
        pass.setBindGroup(0, bindGroup(this.device, pipeline, 0, buffers));
        pass.setBindGroup(1, picture);
        this.denoiser.dispatch(pass);
    }

    private storage(bytes: ArrayBuffer): GPUBuffer {
        const buffer = storageBuffer(this.device, bytes.byteLength);
        this.device.queue.writeBuffer(buffer, 0, bytes);
        return buffer;
    }
}
