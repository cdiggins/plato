// The panel: sliders for the sun and the lens, and the material of the chosen object.
import { Material, Vector3D } from './generated/plato.g';
import { CERAMIC, METAL, MILLIMETRES } from './scene';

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
    /** The power of ten of a size in millimetres. */
    private readonly bumpSize = $<HTMLInputElement>('bumpSize');

    constructor(onSettings: () => void, onMaterial: (m: Material) => void) {
        for (const id of SLIDERS) $(id).addEventListener('input', () => { this.label(); onSettings(); });
        // An object that was nearly smooth would show nothing of the bumps.
        this.kind.addEventListener('input', () => {
            if (Number(this.kind.value) === CERAMIC && this.roughness.valueAsNumber < 0.05) this.roughness.value = '0.12';
        });
        for (const input of [this.kind, this.color, this.roughness, this.bumpSize])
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
        this.bumpSize.value = String(Math.log10(m.BumpSize * MILLIMETRES));
        this.label();
    }

    private material(): Material {
        return new Material(fromHex(this.color.value), this.roughness.valueAsNumber, Number(this.kind.value),
            10 ** this.bumpSize.valueAsNumber / MILLIMETRES);
    }

    private label(): void {
        const kind = Number(this.kind.value);
        $('roughnessRow').hidden = kind !== METAL && kind !== CERAMIC;
        $('bumpSizeRow').hidden = kind !== CERAMIC;
        $('roughnessName').textContent = kind === CERAMIC ? 'Bumps' : 'Roughness';
        for (const input of document.querySelectorAll<HTMLInputElement>('input[type=range]')) {
            const shown = input.parentElement!.querySelector('b');
            const { power, unit } = input.dataset;
            const value = power ? Number((Number(power) ** Number(input.value)).toPrecision(2)) : Number(input.value);
            if (shown) shown.textContent = value.toLocaleString() + (unit ?? '');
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
