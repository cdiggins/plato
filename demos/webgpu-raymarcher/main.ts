// The page: moves the scene and the camera, and draws as many pixels as the GPU has time for.
import { Camera } from './camera';
import { Scene, Vector3D } from './generated/plato.g';
import { Marcher } from './marcher';

const canvas = document.querySelector('canvas')!, status = document.querySelector('output')!;
// On a phone the open panel would cover the picture.
if (innerWidth < 600) document.querySelector('details')!.open = false;
const input = (id: string) => document.getElementById(id) as HTMLInputElement;
const number = (id: string) => input(id).valueAsNumber;

/** The milliseconds a frame may take while something moves, and when everything is still. */
const MOVING = 14, STILL = 300;

let changed = true, clock = 2.4;
const camera = new Camera(canvas, () => { changed = true; });
for (const element of document.querySelectorAll('input')) element.addEventListener('input', () => { changed = true; });
new ResizeObserver(() => { changed = true; }).observe(canvas);

/** Plato's functions of a number are methods of Number, which the types do not say. */
const dropPlace = (i: number): Vector3D => (clock as any).DropPlace(i);

/** The scene as the page has it, for a picture of this size. */
function sceneFor(columns: number, rows: number): Scene {
    const { eye, ahead, across, upward } = camera.view(columns / rows), turn = number('sunTurn') * Math.PI / 180, height = number('sunHeight') * Math.PI / 180;
    const sun = new Vector3D(Math.cos(height) * Math.cos(turn), Math.sin(height), Math.cos(height) * Math.sin(turn));
    return new Scene(eye, columns, ahead, number('melt'), across, number('twist'), upward, number('polish'), sun, rows,
        dropPlace(0), dropPlace(1), dropPlace(2));
}

async function start(): Promise<void> {
    const adapter = await navigator.gpu?.requestAdapter({ powerPreference: 'high-performance' });
    if (!adapter) throw new Error('This page needs WebGPU, which this browser does not offer.');
    const device = await adapter.requestDevice(), format = navigator.gpu.getPreferredCanvasFormat();
    let lost = false;
    device.lost.then(({ message }) => { lost = true; status.textContent = `The GPU stopped. Reload the page. ${message}`; });
    const marcher = await Marcher.create(device, format), context = canvas.getContext('webgpu')!;
    context.configure({ device, format });

    // Milliseconds for one sample of one pixel, from the frames so far. The first guess is a slow GPU's.
    let perSample = 1e-4, before = performance.now(), sharp = false;
    const frame = async () => {
        const now = performance.now(), moving = input('moving').checked;
        if (moving) clock += Math.min(0.1, (now - before) / 1000);
        before = now;
        const quick = moving || changed;
        if ((quick || !sharp) && canvas.clientWidth && canvas.clientHeight) {
            changed = false;
            const full = canvas.clientWidth * canvas.clientHeight * devicePixelRatio ** 2, limit = quick ? MOVING : STILL;
            const share = Math.min(1, Math.max(0.2, Math.sqrt(limit / (perSample * full)))), side = !quick && perSample * full * 4 <= limit ? 2 : 1;
            const size = (css: number) => Math.max(1, Math.round(css * devicePixelRatio * share));
            const [width, height] = [size(canvas.clientWidth), size(canvas.clientHeight)];
            if (canvas.width !== width || canvas.height !== height) [canvas.width, canvas.height] = [width, height];
            const time = await marcher.draw(sceneFor(width, height), side, context.getCurrentTexture());
            if (lost) return;
            // Smoothed while things move, so that the size of the picture does not jump about.
            perSample += (time / (width * height * side * side) - perSample) * (quick ? 0.2 : 1);
            // A still picture is drawn again if there turned out to be time for more pixels, or for more samples of each.
            const best = share === 1 ? side > 1 || perSample * full * 4 > STILL : perSample * full > STILL;
            sharp = !quick && best;
            status.textContent = `${width} × ${height}${side > 1 ? `, ${side * side} samples a pixel` : ''}, ${time.toFixed(0)} ms`;
        }
    };
    const loop = () => frame().then(() => { if (!lost) requestAnimationFrame(loop); }, report);
    requestAnimationFrame(loop);

    /** Draws a small picture with the generated WGSL and the generated TypeScript, and counts the pixels that differ by more than 2 of 255. */
    const compare = async (columns = 160, rows = 90) => {
        const scene = sceneFor(columns, rows), gpu = await marcher.read(scene), began = performance.now();
        let different = 0, most = 0;
        for (let row = 0; row < rows; row++)
            for (let column = 0; column < columns; column++) {
                const { X, Y, Z } = scene.PixelColor(column, row, 1), at = (row * columns + column) * 4;
                const apart = Math.max(...[X, Y, Z].map((x, k) => Math.abs(Math.round(x * 255) - gpu[at + k])));
                if (apart > 2) different++;
                most = Math.max(most, apart);
            }
        return { pixels: columns * rows, different, most, cpuMilliseconds: Math.round(performance.now() - began) };
    };
    Object.assign(window, { rayMarcher: { compare } });
}

function report(error: unknown): void {
    status.textContent = error instanceof Error ? error.message : String(error);
    console.error(error);
}
start().catch(report);
