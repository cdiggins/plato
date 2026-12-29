// The denoiser on the GPU: it holds the picture that a tracer adds samples to, carries samples over from the
// picture before, and averages. It knows nothing of the scene, so any tracer can use it: see picture.wgsl.
import filter from './denoiser.wgsl';
import { bindGroup, numbersIn, pack, shaderModule, storageBuffer, uniformBuffer, type Bindings, type Layouts } from './gpu';
import picture from './picture.wgsl';

/** How far apart the pixels are that each pass of the filter averages. */
export const STEPS = [1, 2, 4, 8, 16];

interface Vector { readonly X: number; readonly Y: number; readonly Z: number }

/** The Camera of plato/tracer.plato, whichever library it was compiled into. */
export interface Camera {
    readonly Eye: Vector; readonly Forward: Vector; readonly Right: Vector; readonly Up: Vector;
    readonly Lens: number; readonly Focus: number; readonly Columns: number; readonly Rows: number;
}

interface Picture extends Pick<Camera, 'Columns' | 'Rows'> { readonly camera: GPUBuffer; readonly guides: GPUBuffer; readonly pixels: GPUBuffer }

interface Pipelines {
    readonly estimate: GPUComputePipeline; readonly smoothOut: GPUComputePipeline;
    readonly showMean: GPURenderPipeline; readonly showEstimate: GPURenderPipeline;
}

export class Denoiser {
    private readonly carried: GPUBuffer;
    private readonly steps: readonly GPUBuffer[];
    /** Takes the place of the previous guides and pixels while there are none. It is bound but not read. */
    private readonly nothing: GPUBuffer;
    private picture?: Picture;
    private previous?: Picture;
    /**
     * The filter reads one of these and writes the other. There are none until `denoise` first runs at this size.
     * A new picture of the same size keeps them, and until it is denoised they hold the one before.
     */
    private estimates: readonly GPUBuffer[] = [];

    /**
     * library and layouts are what the Plato compiler wrote: plato.wgsl and plato.layout.json. They must hold
     * plato/denoiser.plato, and the Camera, Sight and ShownColor of plato/tracer.plato. Pictures are shown on
     * textures of this format.
     */
    static async create(device: GPUDevice, library: string, layouts: Layouts, format: GPUTextureFormat): Promise<Denoiser> {
        const module = await shaderModule(device, library + picture + filter);
        const compute = (entryPoint: string) => device.createComputePipelineAsync({ layout: 'auto', compute: { module, entryPoint } });
        const show = (entryPoint: string) => device.createRenderPipelineAsync({
            layout: 'auto', vertex: { module, entryPoint: 'wholePicture' }, fragment: { module, entryPoint, targets: [{ format }] },
        });
        const [estimate, smoothOut, showMean, showEstimate] =
            await Promise.all([compute('estimate'), compute('smoothOut'), show('showMean'), show('showEstimate')]);
        return new Denoiser(device, layouts, { estimate, smoothOut, showMean, showEstimate });
    }

    private constructor(private readonly device: GPUDevice, private readonly layouts: Layouts, private readonly pipelines: Pipelines) {
        this.carried = uniformBuffer(device, 16);
        this.nothing = storageBuffer(device, Math.max(layouts.Guide.size, layouts.Pixel.size));
        this.steps = STEPS.map(step => {
            const buffer = uniformBuffer(device, 16);
            device.queue.writeBuffer(buffer, 0, new Int32Array([step]));
            return buffer;
        });
    }

    /**
     * Makes room for a new picture from this camera. A pass that calls startPixel
     * must follow. With `keep`, that pass keeps the samples of the previous picture that show the same surfaces,
     * which is right only when nothing but the camera changed and the previous picture has samples.
     * Returns whether there is a previous picture to keep them from.
     */
    begin(camera: Camera, keep: boolean): boolean {
        const { Columns, Rows } = camera;
        [this.previous, this.picture] = [this.picture, this.previous];
        if (this.picture?.Columns !== Columns || this.picture.Rows !== Rows) {
            if (this.picture) for (const b of [this.picture.camera, this.picture.guides, this.picture.pixels]) b.destroy();
            this.picture = {
                Columns, Rows, camera: uniformBuffer(this.device, this.layouts.Camera.size),
                guides: this.array('Guide', camera), pixels: this.array('Pixel', camera),
            };
        }
        if (this.estimates.length && this.estimates[0].size !== this.layouts.Estimate.size * Columns * Rows) {
            for (const b of this.estimates) b.destroy();
            this.estimates = [];
        }
        const carried = keep && this.previous !== undefined;
        this.device.queue.writeBuffer(this.picture.camera, 0, pack(this.layouts, 'Camera', [camera]));
        this.device.queue.writeBuffer(this.carried, 0, new Int32Array([carried ? 1 : 0]));
        return carried;
    }

    /** Group 1 of a pipeline that calls startPixel and isOutside. */
    toStart(pipeline: GPUComputePipeline): GPUBindGroup {
        const { camera, guides, pixels } = this.begun;
        const old = this.previous ?? { camera, guides: this.nothing, pixels: this.nothing };
        return bindGroup(this.device, pipeline, 1,
            { 0: camera, 1: guides, 2: pixels, 3: old.camera, 4: old.guides, 5: old.pixels, 6: this.carried });
    }

    /** Group 1 of a pipeline that calls addSight, and uses nothing else of picture.wgsl but the camera. */
    toAdd(pipeline: GPUComputePipeline): GPUBindGroup {
        return bindGroup(this.device, pipeline, 1, { 0: this.begun.camera, 2: this.begun.pixels });
    }

    /** Group 1 of a pipeline that uses nothing of picture.wgsl but the camera. */
    toSee(pipeline: GPUComputePipeline | GPURenderPipeline): GPUBindGroup {
        return bindGroup(this.device, pipeline, 1, { 0: this.begun.camera });
    }

    /** Runs the pipeline that is set over the whole picture, in groups of 8 × 8 pixels. */
    dispatch(pass: GPUComputePassEncoder): void {
        pass.dispatchWorkgroups(Math.ceil(this.begun.Columns / 8), Math.ceil(this.begun.Rows / 8));
    }

    /** Works out the picture that `show` draws with `denoised`. */
    denoise(pass: GPUComputePassEncoder): void {
        const { guides, pixels } = this.begun;
        if (!this.estimates.length) this.estimates = [this.array('Estimate', this.begun), this.array('Estimate', this.begun)];
        const run = (pipeline: GPUComputePipeline, buffers: Bindings) => {
            this.bind(pass, pipeline, buffers);
            this.dispatch(pass);
        };
        run(this.pipelines.estimate, { 0: guides, 1: pixels, 3: this.estimates[0] });
        this.steps.forEach((step, i) => run(this.pipelines.smoothOut,
            { 0: guides, 2: this.estimates[i % 2], 3: this.estimates[(i + 1) % 2], 4: step }));
    }

    /** Draws the average of the samples so far, or what `denoise` made of it. The view must have the camera's size. */
    show(view: GPUTextureView, denoised: boolean): void {
        const encoder = this.device.createCommandEncoder();
        const pass = encoder.beginRenderPass({ colorAttachments: [{ view, loadOp: 'clear', storeOp: 'store' }] });
        if (denoised) this.bind(pass, this.pipelines.showEstimate, { 2: this.estimate });
        else this.bind(pass, this.pipelines.showMean, { 1: this.begun.pixels });
        pass.draw(3);
        pass.end();
        this.device.queue.submit([encoder.finish()]);
    }

    /** The Pixel and the Estimate of every pixel, row by row, as numbers. The estimates are those of the last `denoise`, and none if it never ran at this size. */
    async read(): Promise<{ pixels: Float32Array, estimates: Float32Array }> {
        return {
            pixels: await numbersIn(this.device, this.begun.pixels),
            estimates: this.estimates.length ? await numbersIn(this.device, this.estimate) : new Float32Array(),
        };
    }

    private get estimate(): GPUBuffer {
        if (!this.estimates.length) throw new Error('Call denoise first.');
        return this.estimates[STEPS.length % 2];
    }

    /** A buffer with one struct of this type for every pixel. */
    private array(type: string, { Columns, Rows }: Pick<Camera, 'Columns' | 'Rows'>): GPUBuffer {
        return storageBuffer(this.device, this.layouts[type].size * Columns * Rows);
    }

    private get begun(): Picture {
        if (!this.picture) throw new Error('Call begin first.');
        return this.picture;
    }

    /** Sets one of the denoiser's own pipelines, with these buffers in group 0. */
    private bind(pass: GPUComputePassEncoder | GPURenderPassEncoder, pipeline: GPUComputePipeline | GPURenderPipeline, buffers: Bindings): void {
        pass.setPipeline(pipeline as GPUComputePipeline & GPURenderPipeline);
        pass.setBindGroup(0, bindGroup(this.device, pipeline, 0, buffers));
        pass.setBindGroup(1, this.toSee(pipeline));
    }
}
