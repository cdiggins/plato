// Renders one small picture with the generated TypeScript and the generated WGSL, and compares them.
import { Arr, Ray, type Camera } from './generated/plato.g';
import type { Scene } from './scene';
import type { Tracer } from './tracer';

export interface Comparison {
    readonly pixels: number;
    /** Pixels whose colour differs by more than 1% of the brighter one, plus 0.001. */
    readonly different: number;
    readonly cpuMean: number;
    readonly gpuMean: number;
    readonly raysPerSample: number;
    readonly cpuMilliseconds: number;
}

/** Compares the first samples of every pixel. Both sides use the same random numbers. */
export async function compare(tracer: Tracer, scene: Scene, camera: Camera, samples: number): Promise<Comparison> {
    tracer.look(camera);
    for (let i = 0; i < samples; i++) await tracer.addSample();
    const gpu = await tracer.read();

    const array = <T>(xs: readonly T[]) => new Arr<T>(xs.length, i => xs[i]);
    const arrays = [array(scene.nodes), array(scene.triangles), array(scene.normals), array(scene.materials)] as const;

    let rays = 0;
    const trace = Ray.prototype.Trace;
    Ray.prototype.Trace = function (this: Ray, ...args) { rays++; return trace.apply(this, args); };
    const start = performance.now();
    let different = 0, cpuSum = 0, gpuSum = 0;
    try {
        for (let row = 0; row < camera.Rows; row++)
            for (let column = 0; column < camera.Columns; column++) {
                const cpu = [0, 0, 0];
                for (let s = 0; s < samples; s++) {
                    const c = camera.Sample(column, row, s, ...arrays);
                    cpu[0] += c.X; cpu[1] += c.Y; cpu[2] += c.Z;
                }
                const at = 4 * (row * camera.Columns + column);
                let same = true;
                for (let k = 0; k < 3; k++) {
                    const [a, b] = [cpu[k] / samples, gpu[at + k] / samples];
                    cpuSum += a;
                    gpuSum += b;
                    same &&= Math.abs(a - b) <= 0.001 + 0.01 * Math.max(a, b);
                }
                if (!same) different++;
            }
    } finally {
        Ray.prototype.Trace = trace;
    }
    const pixels = camera.Columns * camera.Rows;
    return {
        pixels, different, cpuMean: cpuSum / (3 * pixels), gpuMean: gpuSum / (3 * pixels),
        raysPerSample: rays / (pixels * samples), cpuMilliseconds: performance.now() - start,
    };
}
