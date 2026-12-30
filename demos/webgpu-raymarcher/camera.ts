// A camera that turns around a point, and the pointer, wheel and keys that move it.
import { Vector3D } from './generated/plato.g';

export interface View { readonly eye: Vector3D; readonly ahead: Vector3D; readonly across: Vector3D; readonly upward: Vector3D; }

/** Half the height of the picture, one unit ahead of the eye. */
const SLOPE = 0.36;
const within = (x: number, low: number, high: number) => Math.min(high, Math.max(low, x));

export class Camera {
    private turn = 1.15;
    private tilt = 0.32;
    private distance = 6.6;
    private readonly target = new Vector3D(-0.15, 0.8, 0);
    /** Where each finger or button that is down was last. */
    private readonly down = new Map<number, { x: number, y: number }>();

    constructor(canvas: HTMLCanvasElement, private readonly moved: () => void) {
        canvas.addEventListener('pointerdown', e => {
            if (e.button !== 0) return;
            canvas.setPointerCapture(e.pointerId);
            this.down.set(e.pointerId, { x: e.clientX, y: e.clientY });
        });
        canvas.addEventListener('pointermove', e => {
            const from = this.down.get(e.pointerId), to = { x: e.clientX, y: e.clientY };
            if (!from) return;
            const other = [...this.down].find(([id]) => id !== e.pointerId)?.[1];
            this.down.set(e.pointerId, to);
            if (other) this.zoom(Math.hypot(from.x - other.x, from.y - other.y) / Math.max(1, Math.hypot(to.x - other.x, to.y - other.y)));
            else this.rotate((to.x - from.x) * 0.006, (to.y - from.y) * 0.006);
        });
        for (const end of ['pointerup', 'pointercancel'] as const) canvas.addEventListener(end, e => this.down.delete(e.pointerId));
        canvas.addEventListener('wheel', e => { e.preventDefault(); this.zoom(Math.exp(within(e.deltaY, -200, 200) * 0.001)); }, { passive: false });
        canvas.addEventListener('keydown', e => {
            const act = ({
                ArrowLeft: () => this.rotate(0.08, 0), ArrowRight: () => this.rotate(-0.08, 0), ArrowUp: () => this.rotate(0, 0.05),
                ArrowDown: () => this.rotate(0, -0.05), '+': () => this.zoom(0.92), '=': () => this.zoom(0.92), '-': () => this.zoom(1.08),
            } as Record<string, () => void>)[e.key];
            if (!act) return;
            e.preventDefault();
            act();
        });
    }

    /** The eye, and the vectors from the point one unit ahead of it to the edges of a picture of this width over height. */
    view(aspect: number): View {
        const back = new Vector3D(Math.cos(this.tilt) * Math.cos(this.turn), Math.sin(this.tilt), Math.cos(this.tilt) * Math.sin(this.turn));
        const right = new Vector3D(Math.sin(this.turn), 0, -Math.cos(this.turn));
        // A narrow picture sees as much across as one of 3 by 2, and more above and below.
        const slope = SLOPE * Math.max(1, 1.5 / aspect);
        return { eye: this.target.Add(back.Multiply(this.distance)), ahead: back.Negative(), across: right.Multiply(slope * aspect), upward: back.Cross(right).Multiply(slope) };
    }

    private rotate(turn: number, tilt: number): void {
        this.turn += turn;
        // Never below the floor.
        this.tilt = within(this.tilt + tilt, 0.02, 1.5);
        this.moved();
    }

    private zoom(factor: number): void {
        // Nearer than this, the eye could enter the tower or the rings.
        this.distance = within(this.distance * factor, 3.3, 16);
        this.moved();
    }
}
