// Renders one small picture with the generated TypeScript and the generated WGSL and compares them, counts
// the triangles that face inward, and measures how far a quick picture is from a finished one.
import { Arr, Constants, Estimate, Ray, Vector3D, type Camera, type Daylight, type Guide, type Pixel } from './generated/plato.g';
import layouts from './generated/plato.layout.json';
import { platoArrays, type Scene } from './scene';
import { STEPS } from './denoiser';
import type { Tracer } from './tracer';

export interface Comparison {
    readonly pixels: number;
    /** Triangles that face into their object, which should be 0: Radiance would take the outside for the inside. */
    readonly insideOut: number;
    /** Pixels whose colour differs by more than 1% of the brighter one, plus 0.001. */
    readonly different: number;
    /** The same after denoising both. */
    readonly differentDenoised: number;
    readonly cpuMean: number;
    readonly gpuMean: number;
    readonly raysPerSample: number;
    readonly cpuMilliseconds: number;
}

const PIXEL = layouts.Pixel.size / 4, ESTIMATE = layouts.Estimate.size / 4;

const channels = (c: Vector3D) => [c.X, c.Y, c.Z];

/** The colours of a picture as `Denoiser.read` gives it, without denoising and with it. */
function colors({ pixels, estimates }: { pixels: Float32Array, estimates: Float32Array }): { mean: Vector3D[], denoised: Vector3D[] } {
    const count = pixels.length / PIXEL;
    const vector = (from: Float32Array, at: number) => new Vector3D(from[at], from[at + 1], from[at + 2]);
    const every = (make: (i: number) => Vector3D) => Array.from({ length: count }, (_, i) => make(i));
    return {
        mean: every(i => vector(pixels, i * PIXEL).Multiply(1 / Math.max(1, pixels[i * PIXEL + 3]))),
        denoised: every(i => new Estimate(vector(estimates, i * ESTIMATE), 0, vector(estimates, i * ESTIMATE + 4), 0).Restored()),
    };
}

const facesInward = ({ triangles, normals }: Scene, i: number) =>
    triangles[i].AB.Cross(triangles[i].AC).Dot(normals[i].A.Add(normals[i].B).Add(normals[i].C)) <= 0;

/** Compares the first samples of every pixel. Both sides use the same random numbers. */
export async function compare(tracer: Tracer, scene: Scene, camera: Camera, day: Daylight, samples: number): Promise<Comparison> {
    await tracer.look(camera, day);
    for (let i = 0; i < samples; i++) await tracer.addSample();
    await tracer.denoise();
    const gpu = colors(await tracer.denoiser.read());

    const arrays = platoArrays(scene);
    let rays = 0;
    const trace = Ray.prototype.Trace;
    Ray.prototype.Trace = function (this: Ray, ...args) { rays++; return trace.apply(this, args); };
    const start = performance.now();
    const every = <T>(make: (column: number, row: number) => T): Arr<T> => {
        const all: T[] = [];
        for (let row = 0; row < camera.Rows; row++)
            for (let column = 0; column < camera.Columns; column++) all.push(make(column, row));
        return new Arr<T>(all.length, i => all[i]);
    };
    let pixels: Arr<Pixel>;
    try {
        pixels = every((column, row) => {
            let pixel = Constants.NoPixel;
            for (let s = 0; s < samples; s++) pixel = pixel.WithSample(camera.Sample(column, row, s, day, ...arrays));
            return pixel;
        });
    } finally {
        Ray.prototype.Trace = trace;
    }
    const cpuMilliseconds = performance.now() - start;
    const guides: Arr<Guide> = every((column, row) => camera.GuideAt(column, row, ...arrays));
    let estimates: Arr<Estimate> = every((column, row) => camera.FirstEstimate(column, row, guides, pixels));
    for (const step of STEPS) {
        const from = estimates;
        estimates = every((column, row) => camera.Smoothed(column, row, step, guides, from));
    }

    const cpu = { mean: [] as Vector3D[], denoised: [] as Vector3D[] };
    for (let i = 0; i < pixels.Count(); i++) {
        cpu.mean.push(pixels.At(i).Mean());
        cpu.denoised.push(estimates.At(i).Restored());
    }
    const differing = (a: Vector3D[], b: Vector3D[]) => a.filter((c, i) => {
        const other = channels(b[i]);
        return channels(c).some((x, k) => Math.abs(x - other[k]) > 0.001 + 0.01 * Math.max(x, other[k]));
    }).length;
    const mean = (cs: Vector3D[]) => cs.reduce((sum, c) => sum + c.Brightness(), 0) / cs.length;
    const count = camera.Columns * camera.Rows;
    return {
        pixels: count, insideOut: scene.triangles.filter((_, i) => facesInward(scene, i)).length,
        different: differing(cpu.mean, gpu.mean), differentDenoised: differing(cpu.denoised, gpu.denoised),
        cpuMean: mean(cpu.mean), gpuMean: mean(gpu.mean), raysPerSample: rays / (count * samples), cpuMilliseconds,
    };
}

/** How far a picture is from the finished one: the root mean square difference of its shown colours, from 0 to 255. */
export interface Quality { readonly samples: number; readonly noisy: number; readonly denoised: number }

/**
 * Measures pictures of 1, 4, 16 ... samples, and one of a single sample at the end of a turn of the camera.
 * `cameras` are the frames of the turn, and all pictures are from its last.
 */
export async function quality(tracer: Tracer, cameras: readonly Camera[], day: Daylight, counts: readonly number[],
    finished: number): Promise<{ still: Quality[], turning: Quality }> {
    const last = cameras[cameras.length - 1];
    const picture = async () => {
        await tracer.denoise();
        return colors(await tracer.denoiser.read());
    };
    await tracer.look(last, day);
    for (let i = 0; i < finished; i++) await tracer.addSample();
    const shown = (cs: Vector3D[]) => cs.flatMap(c => channels(c.ShownColor())).map(x => 255 * x);
    const truth = shown((await picture()).mean);
    const error = (cs: Vector3D[]) => Math.sqrt(shown(cs).reduce((sum, x, i) => sum + (x - truth[i]) ** 2, 0) / truth.length);
    const measured = async (samples: number): Promise<Quality> => {
        const { mean, denoised } = await picture();
        return { samples, noisy: error(mean), denoised: error(denoised) };
    };
    const still: Quality[] = [];
    // Later random numbers than the finished picture used, so that the two are independent.
    await tracer.look(last, day);
    tracer.skipTo(finished);
    for (const count of counts) {
        while (tracer.samples < count) await tracer.addSample();
        still.push(await measured(count));
    }
    await tracer.look(cameras[0], day);
    tracer.skipTo(2 * finished);
    for (const [i, camera] of cameras.entries()) {
        if (i) await tracer.look(camera, day, true);
        await tracer.addSample();
    }
    return { still, turning: await measured(1) };
}
