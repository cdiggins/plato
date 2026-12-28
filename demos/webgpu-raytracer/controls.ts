// The panel: sliders for the sun and the lens, and the material of the chosen object.
import { Material, Vector3D } from './generated/plato.g';
import { METAL } from './scene';

/** What the sliders say. Angles are in degrees. */
export interface Settings {
    sunTurn: number;
    sunHeight: number;
    sunSize: number;
    blur: number;
    wide: number;
}

const $ = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;
const SLIDERS = ['sunTurn', 'sunHeight', 'sunSize', 'blur', 'wide'] as const;

export class Controls {
    private readonly kind = $<HTMLSelectElement>('kind');
    private readonly color = $<HTMLInputElement>('color');
    private readonly roughness = $<HTMLInputElement>('roughness');

    constructor(onSettings: () => void, onMaterial: (m: Material) => void) {
        for (const id of SLIDERS) $(id).addEventListener('input', () => { this.label(); onSettings(); });
        for (const input of [this.kind, this.color, this.roughness])
            input.addEventListener('input', () => { this.label(); onMaterial(this.material()); });
        this.label();
    }

    settings(): Settings {
        return Object.fromEntries(SLIDERS.map(id => [id, $<HTMLInputElement>(id).valueAsNumber])) as unknown as Settings;
    }

    /** Puts every slider back to the value it has in the page. */
    reset(): void {
        for (const id of SLIDERS) $<HTMLInputElement>(id).value = $<HTMLInputElement>(id).defaultValue;
        this.label();
    }

    /** Shows the material of an object. */
    choose(name: string, m: Material): void {
        $('object').textContent = name;
        this.kind.value = String(m.Kind);
        this.color.value = toHex(m.Color);
        this.roughness.value = String(m.Roughness);
        this.label();
    }

    private material(): Material {
        return new Material(fromHex(this.color.value), this.roughness.valueAsNumber, Number(this.kind.value));
    }

    private label(): void {
        $('roughnessRow').hidden = Number(this.kind.value) !== METAL;
        for (const input of document.querySelectorAll<HTMLInputElement>('input[type=range]')) {
            const shown = input.parentElement!.querySelector('b');
            if (shown) shown.textContent = Number(input.value).toLocaleString() + (input.dataset.unit ?? '');
        }
    }
}

// The page's colours are sRGB, and the ray tracer's are shares of light.
function toHex(c: Vector3D): string {
    const part = (x: number) => Math.round(255 * Math.min(1, x) ** (1 / 2.2)).toString(16).padStart(2, '0');
    return '#' + part(c.X) + part(c.Y) + part(c.Z);
}

function fromHex(hex: string): Vector3D {
    const part = (at: number) => (parseInt(hex.slice(at, at + 2), 16) / 255) ** 2.2;
    return new Vector3D(part(1), part(3), part(5));
}
