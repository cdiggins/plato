// The page: orbit the camera, and refine the picture for as long as it stays still.
import { Vector3D } from './generated/plato.g';
import { compare } from './check';
import { buildScene } from './scene';
import { Tracer } from './tracer';

const canvas = document.querySelector('canvas')!;
const status = document.querySelector('output')!;
const MAX_SAMPLES = 2000;

const view = { turn: 0.85, tilt: 0.36, distance: 8.6 };
const target = new Vector3D(0, 1.25, 0);

function cameraFor(columns: number, rows: number) {
    const level = Math.cos(view.tilt) * view.distance;
    const eye = new Vector3D(level * Math.cos(view.turn), Math.sin(view.tilt) * view.distance, level * Math.sin(view.turn)).Add(target);
    return eye.LookingAt(target, columns, rows, 0.36, 0.035);
}

async function start() {
    const began = performance.now();
    const scene = buildScene();
    const built = performance.now() - began;
    const tracer = await Tracer.create(scene);
    const context = canvas.getContext('webgpu')!;
    context.configure({ device: tracer.device, format: tracer.format });

    let moved = true;
    let paused = false;
    const onMove = () => { moved = true; };
    canvas.addEventListener('pointerdown', e => canvas.setPointerCapture(e.pointerId));
    canvas.addEventListener('pointermove', e => {
        if (!e.buttons) return;
        view.turn += e.movementX * 0.006;
        view.tilt = Math.min(1.5, Math.max(0.03, view.tilt + e.movementY * 0.006));
        onMove();
    });
    canvas.addEventListener('wheel', e => {
        e.preventDefault();
        view.distance = Math.min(25, Math.max(3, view.distance * Math.exp(e.deltaY * 0.001)));
        onMove();
    }, { passive: false });
    new ResizeObserver(onMove).observe(canvas);

    // For checks and timings from the console.
    Object.assign(window, {
        rayTracer: {
            tracer, scene, built, view,
            compare: async (columns = 160, rows = 90, samples = 2) => {
                paused = true;
                await idle;
                try { return await compare(tracer, scene, cameraFor(columns, rows), samples); }
                finally { paused = false; moved = true; }
            },
            time: async (columns = 1280, rows = 720, samples = 30) => {
                paused = true;
                await idle;
                tracer.look(cameraFor(columns, rows));
                const times: number[] = [];
                for (let i = 0; i < samples; i++) times.push(await tracer.addSample() ?? NaN);
                paused = false;
                moved = true;
                return times.sort((a, b) => a - b)[samples >> 1];
            },
        },
    });

    let idle: Promise<void> = Promise.resolve();
    const frame = async () => {
        if (paused) return;
        if (moved) {
            moved = false;
            canvas.width = Math.max(1, canvas.clientWidth);
            canvas.height = Math.max(1, canvas.clientHeight);
            tracer.look(cameraFor(canvas.width, canvas.height));
        }
        if (tracer.samples >= MAX_SAMPLES) return;
        const ms = await tracer.addSample();
        if (paused) return;
        tracer.show(context.getCurrentTexture().createView());
        status.textContent = `${scene.triangles.length.toLocaleString()} triangles, ${canvas.width} × ${canvas.height}, `
            + `sample ${tracer.samples}` + (ms == null ? '' : `, ${ms.toFixed(1)} ms each`);
    };
    const loop = async () => {
        idle = frame();
        await idle;
        requestAnimationFrame(loop);
    };
    loop();
}

start().catch(e => { status.textContent = String(e.message ?? e); throw e; });
