// Chooses the shapes and materials, and runs the generated Plato code that turns them into arrays.
import { Box, Face, List, Material, Node, Normals, Shape, Triangle, Vector3D } from './generated/plato.g';

export interface Scene {
    readonly nodes: readonly Node[];
    readonly triangles: readonly Triangle[];
    readonly normals: readonly Normals[];
    readonly materials: readonly Material[];
}

const MATTE = 0, METAL = 1, GLASS = 2, TILES = 3;
const SPHERE = 0, KNOT = 1;

const MATERIALS = [
    new Material(new Vector3D(0.62, 0.65, 0.70), 0, TILES),
    new Material(new Vector3D(1.00, 0.71, 0.30), 0.12, METAL),
    new Material(new Vector3D(0.97, 0.99, 0.98), 0, GLASS),
    new Material(new Vector3D(0.80, 0.13, 0.10), 0, MATTE),
    new Material(new Vector3D(0.10, 0.34, 0.62), 0, MATTE),
    new Material(new Vector3D(0.92, 0.93, 0.95), 0.02, METAL),
];

/** detail scales the number of triangles: 1 gives about 180,000. */
export function buildScene(detail = 1): Scene {
    const n = (count: number) => Math.max(6, Math.round(count * Math.sqrt(detail)));
    let faces = (0).AddFloor(40, 0, new List<Face>());
    faces = new Shape(KNOT, new Vector3D(0, 1.75, 0), 0.8, 1).AddFaces(n(960), n(56), faces);
    const ring = 10;
    for (let i = 0; i < ring; i++) {
        const turn = (i / ring) * 2 * Math.PI;
        const radius = i % 2 ? 0.42 : 0.55;
        const center = new Vector3D(3.7 * Math.cos(turn), radius, 3.7 * Math.sin(turn));
        faces = new Shape(SPHERE, center, radius, 2 + (i % 4)).AddFaces(n(84), n(44), faces);
    }

    const all = toArray(faces.Freeze());
    const boxes = new List<Box>();
    for (const f of all) boxes.Add(f.Triangle.BoxOf());
    const tree = all.length.BuildTree(boxes.Freeze());
    const order = toArray(tree.Order);
    return {
        nodes: toArray(tree.Nodes),
        triangles: order.map(i => all[i].Triangle),
        normals: order.map(i => all[i].Normals),
        materials: MATERIALS,
    };
}

function toArray<T>(xs: { Count(): number; At(i: number): T }): T[] {
    return Array.from({ length: xs.Count() }, (_, i) => xs.At(i));
}
