// Draws the Plato picture with the GPU, to the page or to be read back.
import { bindGroup, pack, shaderModule, uniformBuffer } from '../webgpu-raytracer/gpu';
import type { Scene } from './generated/plato.g';
import layouts from './generated/plato.layout.json';
import library from './generated/plato.wgsl';
import shell from './shell.wgsl';

const READ_FORMAT = 'rgba8unorm';

export class Marcher {
    private readonly scene: GPUBuffer;
    private readonly side: GPUBuffer;

    static async create(device: GPUDevice, format: GPUTextureFormat): Promise<Marcher> {
        const module = await shaderModule(device, library + shell);
        const pipelineFor = (target: GPUTextureFormat) => device.createRenderPipelineAsync({
            layout: 'auto', vertex: { module, entryPoint: 'corners' }, fragment: { module, entryPoint: 'draw', targets: [{ format: target }] },
        });
        return new Marcher(device, await pipelineFor(format), () => pipelineFor(READ_FORMAT));
    }

    private constructor(private readonly device: GPUDevice, private readonly pipeline: GPURenderPipeline, private readonly pipelineToRead: () => Promise<GPURenderPipeline>) {
        this.scene = uniformBuffer(device, layouts.Scene.size);
        this.side = uniformBuffer(device, 16);
    }

    /** Draws the scene to a texture of its size, with side × side samples for each pixel. Resolves when the GPU is done, with its milliseconds. */
    async draw(scene: Scene, side: number, to: GPUTexture): Promise<number> {
        const encoder = this.device.createCommandEncoder();
        this.record(encoder, this.pipeline, scene, side, to);
        const began = performance.now();
        this.device.queue.submit([encoder.finish()]);
        await this.device.queue.onSubmittedWorkDone();
        return performance.now() - began;
    }

    /** The picture of the scene with one sample for each pixel: red, green, blue and 255, row by row from the top. */
    async read(scene: Scene): Promise<Uint8Array> {
        const { device } = this, [width, height] = [scene.Columns, scene.Rows], stride = Math.ceil(width * 4 / 256) * 256;
        const target = device.createTexture({ size: [width, height], format: READ_FORMAT, usage: GPUTextureUsage.RENDER_ATTACHMENT | GPUTextureUsage.COPY_SRC });
        const copy = device.createBuffer({ size: stride * height, usage: GPUBufferUsage.MAP_READ | GPUBufferUsage.COPY_DST });
        const pipeline = await this.pipelineToRead(), encoder = device.createCommandEncoder();
        this.record(encoder, pipeline, scene, 1, target);
        encoder.copyTextureToBuffer({ texture: target }, { buffer: copy, bytesPerRow: stride }, [width, height]);
        device.queue.submit([encoder.finish()]);
        await copy.mapAsync(GPUMapMode.READ);
        const padded = new Uint8Array(copy.getMappedRange()), picture = new Uint8Array(width * height * 4);
        for (let y = 0; y < height; y++) picture.set(padded.subarray(y * stride, y * stride + width * 4), y * width * 4);
        copy.destroy();
        target.destroy();
        return picture;
    }

    private record(encoder: GPUCommandEncoder, pipeline: GPURenderPipeline, scene: Scene, side: number, to: GPUTexture): void {
        this.device.queue.writeBuffer(this.scene, 0, pack(layouts, 'Scene', [scene]));
        this.device.queue.writeBuffer(this.side, 0, new Float32Array([side, 0, 0, 0]));
        const pass = encoder.beginRenderPass({ colorAttachments: [{ view: to.createView(), loadOp: 'clear', storeOp: 'store' }] });
        pass.setPipeline(pipeline);
        pass.setBindGroup(0, bindGroup(this.device, pipeline, 0, { 0: this.scene, 1: this.side }));
        pass.draw(3);
        pass.end();
    }
}
