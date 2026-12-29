// The page: a camera to steer, a panel to change things, and a picture that refines while nothing changes.
import { Vector3D, type Material } from './generated/plato.g';
import { compare, quality } from './check';
import { Controls } from './controls';
import { buildScene, platoArrays } from './scene';
import { Tracer } from './tracer';

const canvas = document.querySelector('canvas')!;
const status = document.querySelector('output')!;

const MAX_SAMPLES = 4000;
/** Milliseconds of GPU work to put in one frame. */
const FRAME_BUDGET = 13;
/** How long after the last change the picture goes back to full size. */
const SETTLE = 180;
const RADIANS = Math.PI / 180;

const START = { turn: 0.85, tilt: 0.36, distance: 8.6, target: new Vector3D(0, 1.25, 0) };
const view = { ...START, sharp: START.target };

function eye(): Vector3D {
    const level = Math.cos(view.tilt) * view.distance;
    return new Vector3D(level * Math.cos(view.turn), Math.sin(view.tilt) * view.distance, level * Math.sin(view.turn)).Add(view.target);
}

async function start() {
    // On a phone the panel would cover the picture.
    if (innerWidth < 600) document.querySelector('details')!.open = false;
    const began = performance.now();
    const scene = buildScene();
    const built = performance.now() - began;
    const arrays = platoArrays(scene);
    const tracer = await Tracer.create(scene);
    const context = canvas.getContext('webgpu')!;
    context.configure({ device: tracer.device, format: tracer.format });

    let changed = true;
    let onlySteered = false;      // since the last picture began
    let changedAt = -Infinity;
    let chosen = 1;
    let paused = false;
    const change = () => { changed = true; onlySteered = false; changedAt = performance.now(); };
    // Whether a frame that carries on with an older picture shows something that has changed since.
    const outdated = (fresh: boolean) => changed && !onlySteered && !fresh;
    const steered = () => {
        if (!changed) onlySteered = true;
        changed = true;
        changedAt = performance.now();
    };

    const denoiser = document.querySelector<HTMLInputElement>('#denoise')!;
    let stale = false;            // the canvas shows something other than what is asked for
    denoiser.addEventListener('change', () => {
        if (denoiser.checked) stale = true;
        else { changed = true; onlySteered = false; }       // drops the samples kept from earlier pictures
    });

    const setMaterial = (object: number, material: Material) => {
        scene.materials[object] = material;
        tracer.setMaterial(object, material);
        change();
    };
    const controls = new Controls(change, material => setMaterial(chosen, material));
    const cameraFor = (columns: number, rows: number) => {
        const { wide, blur } = controls.settings();
        return eye().LookingAt(view.target, view.sharp, columns, rows, Math.tan(wide * RADIANS / 2), blur / 100);
    };
    const daylight = () => {
        const { sunTurn, sunHeight, sunSize } = controls.settings();
        return (sunTurn * RADIANS).DaylightFrom(sunHeight * RADIANS, sunSize * RADIANS);
    };
    const choose = (object: number) => {
        chosen = object;
        controls.choose(object === 0 ? 'Floor' : object === 1 ? 'Knot' : `Ball ${object - 1}`, scene.materials[object]);
    };
    choose(chosen);
    const firstMaterials = [...scene.materials];

    // Focuses on what is under the pointer, and chooses it.
    const pick = (x: number, y: number) => {
        const ray = cameraFor(canvas.clientWidth, canvas.clientHeight).RayThrough(x, y);
        const hit = ray.Trace(1e30, false, arrays[0], arrays[1]);
        if (hit.Triangle < 0) return;
        view.sharp = ray.Origin.Add(ray.Direction.Multiply(hit.Distance));
        choose(scene.triangles[hit.Triangle].Material);
        change();
    };

    steer(steered, pick);
    new ResizeObserver(change).observe(canvas);
    document.getElementById('reset')!.addEventListener('click', () => {
        Object.assign(view, START, { sharp: START.target });
        controls.reset();
        firstMaterials.forEach((material, object) => setMaterial(object, material));
        choose(1);
    });

    let save = false;
    document.getElementById('save')!.addEventListener('click', () => { save = true; });

    // For checks and timings from the console.
    const alone = async <T>(work: () => Promise<T>): Promise<T> => {
        paused = true;
        await idle;
        try { return await work(); } finally { paused = false; change(); }
    };
    Object.assign(window, {
        rayTracer: {
            tracer, scene, built, view,
            compare: (columns = 160, rows = 90, samples = 2) =>
                alone(() => compare(tracer, scene, cameraFor(columns, rows), daylight(), samples)),
            quality: (columns = 640, rows = 360, finished = 1500, frames = 24) => alone(() => {
                const turn = view.turn;
                const cameras = Array.from({ length: frames }, (_, i) => {
                    view.turn = turn + (i + 1 - frames) * 0.02;
                    return cameraFor(columns, rows);
                });
                return quality(tracer, cameras, daylight(), [1, 4, 16, 64, 256], finished);
            }),
            /** The median milliseconds of a sample, of the denoiser, and of starting a picture from the last one. */
            time: (columns = 1280, rows = 720, samples = 30) => alone(async () => {
                const median = async (work: () => Promise<number>) => {
                    const times: number[] = [];
                    for (let i = 0; i < samples; i++) times.push(await work());
                    return times.sort((a, b) => a - b)[samples >> 1];
                };
                await tracer.look(cameraFor(columns, rows), daylight());
                const sample = await median(() => tracer.addSample());
                const denoise = await median(() => tracer.denoise());
                const survey = await median(async () => {
                    const ms = await tracer.look(cameraFor(columns, rows), daylight(), true);
                    await tracer.addSample();
                    return ms;
                });
                return { sample, denoise, survey };
            }),
        },
    });

    let idle: Promise<void> = Promise.resolve();
    let perSample = 0;      // milliseconds for each pixel
    let perDenoise = 0;
    let small = false;
    let [columns, rows] = [0, 0];
    const frame = async () => {
        if (paused) return;
        const moving = performance.now() - changedAt < SETTLE;
        const denoised = denoiser.checked;
        const asked = stale;
        stale = false;
        let spent = 0;
        let fresh = false;          // a new picture is always finished, or a dragged slider would freeze the page
        if (changed || (small && !moving)) {
            const keep = denoised && (!changed || onlySteered);
            fresh = !keep;
            changed = onlySteered = false;
            const full = canvas.clientWidth * canvas.clientHeight;
            const affordable = Math.sqrt(FRAME_BUDGET / ((perSample + (denoised ? perDenoise : 0)) * full || 1));
            // In eighths, so that the size, and with it the buffers, seldom changes.
            const share = moving ? Math.min(1, Math.max(3, Math.floor(affordable * 8)) / 8) : 1;
            small = share < 1;
            const size = [canvas.clientWidth, canvas.clientHeight].map(n => Math.max(1, Math.round(n * share)));
            [columns, rows] = size;
            spent = await tracer.look(cameraFor(columns, rows), daylight(), keep);
        }
        const pixels = columns * rows;
        let added = false;
        while (tracer.samples < MAX_SAMPLES && !paused && !outdated(fresh)) {
            const ms = await tracer.addSample();
            added = true;
            perSample = ms / pixels;
            spent += ms;
            if (spent + ms + (denoised ? perDenoise * pixels : 0) > FRAME_BUDGET) break;
        }
        if (paused || !(added || save || asked)) return;
        if (denoised) perDenoise = await tracer.denoise() / pixels;
        if (outdated(fresh)) return;
        // Setting a size clears the canvas, so it waits until there is something to draw.
        if (canvas.width !== columns) canvas.width = columns;
        if (canvas.height !== rows) canvas.height = rows;
        tracer.denoiser.show(context.getCurrentTexture().createView(), denoised);
        if (save) {
            save = false;
            canvas.toBlob(download, 'image/png');       // before the next frame clears the canvas
        }
        status.textContent = `${columns} × ${rows}, sample ${tracer.samples}, ${(perSample * pixels).toFixed(1)} ms each`
            + (denoised ? `, denoised in ${(perDenoise * pixels).toFixed(1)} ms` : '');
    };
    const loop = async () => {
        idle = frame();
        await idle;
        requestAnimationFrame(loop);
    };
    loop();
}

function download(picture: Blob | null): void {
    if (!picture) return;
    const link = document.createElement('a');
    link.href = URL.createObjectURL(picture);
    link.download = 'plato-ray-tracer.png';
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 1000);
}

/** Drag to turn, drag with the right button or Shift to move, scroll or pinch to zoom, click to pick. */
function steer(change: () => void, pick: (x: number, y: number) => void): void {
    const pointers = new Map<number, { x: number, y: number }>();
    let travelled = 0;

    const turn = (x: number, y: number) => {
        view.turn += x;
        view.tilt = Math.min(1.5, Math.max(0.03, view.tilt + y));
        change();
    };
    const zoom = (factor: number) => {
        view.distance = Math.min(25, Math.max(2, view.distance * factor));
        change();
    };
    const move = (x: number, y: number) => {
        const { Right, Up } = eye().LookingAt(view.target, view.target, 1, 1, 1, 0);
        const scale = view.distance / canvas.clientHeight * 0.75;
        const to = view.target.Add(Right.Multiply(-x * scale)).Add(Up.Multiply(y * scale));
        const within = (v: number, low: number, high: number) => Math.min(high, Math.max(low, v));
        view.target = new Vector3D(within(to.X, -8, 8), within(to.Y, 0.1, 5), within(to.Z, -8, 8));
        change();
    };

    canvas.addEventListener('contextmenu', e => e.preventDefault());
    canvas.addEventListener('pointerdown', e => {
        canvas.setPointerCapture(e.pointerId);
        if (!pointers.size) travelled = 0;
        pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
    });
    canvas.addEventListener('pointermove', e => {
        const before = pointers.get(e.pointerId);
        if (!before) return;
        const now = { x: e.clientX, y: e.clientY };
        const [dx, dy] = [now.x - before.x, now.y - before.y];
        travelled += Math.abs(dx) + Math.abs(dy);
        pointers.set(e.pointerId, now);
        if (travelled < 4) return;
        const other = [...pointers].find(([id]) => id !== e.pointerId)?.[1];
        if (other)
            zoom(Math.hypot(before.x - other.x, before.y - other.y) / Math.max(1, Math.hypot(now.x - other.x, now.y - other.y)));
        else if (e.buttons & 2 || e.shiftKey) move(dx, dy);
        else turn(dx * 0.006, dy * 0.006);
    });
    canvas.addEventListener('pointerup', e => {
        if (pointers.delete(e.pointerId) && !pointers.size && travelled < 4 && e.button === 0) {
            const box = canvas.getBoundingClientRect();
            pick(e.clientX - box.left, e.clientY - box.top);
        }
    });
    canvas.addEventListener('pointercancel', e => pointers.delete(e.pointerId));
    canvas.addEventListener('wheel', e => { e.preventDefault(); zoom(Math.exp(e.deltaY * 0.001)); }, { passive: false });
    canvas.addEventListener('keydown', e => {
        const step = 0.08;
        const act: Record<string, () => void> = {
            ArrowLeft: () => turn(step, 0), ArrowRight: () => turn(-step, 0),
            ArrowUp: () => turn(0, step), ArrowDown: () => turn(0, -step),
            '+': () => zoom(0.92), '=': () => zoom(0.92), '-': () => zoom(1.08),
        };
        if (!act[e.key]) return;
        e.preventDefault();
        act[e.key]();
    });
}

start().catch(e => { status.textContent = String(e.message ?? e); throw e; });
