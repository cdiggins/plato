// Packs generated Plato values into bytes, at the offsets the WGSL writer reported.
import layouts from './generated/plato.layout.json';

type StructName = keyof typeof layouts;

export function pack(type: StructName, items: readonly object[]): ArrayBuffer {
    const size = layouts[type].size;
    const bytes = new DataView(new ArrayBuffer(size * items.length));
    items.forEach((item, i) => write(bytes, i * size, type, item));
    return bytes.buffer as ArrayBuffer;
}

function write(bytes: DataView, at: number, type: string, value: any): void {
    switch (type) {
        case 'f32': bytes.setFloat32(at, value, true); return;
        case 'i32': bytes.setInt32(at, value, true); return;
        case 'vec3f':
            bytes.setFloat32(at, value.X, true);
            bytes.setFloat32(at + 4, value.Y, true);
            bytes.setFloat32(at + 8, value.Z, true);
            return;
        default:
            if (!(type in layouts)) throw new Error(`No layout for ${type}`);
            for (const f of layouts[type as StructName].fields) write(bytes, at + f.offset, f.type, value[f.name]);
    }
}
