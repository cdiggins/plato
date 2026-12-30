// Chooses the shapes and materials, and runs the generated Plato code that turns them into arrays.
import { Arr, Box, Face, List, Material, Node, Normals, Shape, Triangle, Vector3D } from './generated/plato.g';

const BALL_COUNT = 10;

export interface Scene {
    readonly nodes: readonly Node[];
    readonly triangles: readonly Triangle[];
    readonly normals: readonly Normals[];
    /** One for each object: the floor, the knot, and then the balls. */
    readonly materials: Material[];
}

/** The kinds of Material in plato/scene.plato. */
export const MATTE = 0, METAL = 1, GLASS = 2, TILES = 3, HOLLOW_GLASS = 4, CERAMIC = 5;
const SPHERE = 0, KNOT = 1;

/** Millimetres in a unit of the scene, which makes the small balls 84 mm across. */
export const MILLIMETRES = 100;
const BUMP_SIZE = 0.025 / MILLIMETRES;

const FLOOR = new Material(new Vector3D(0.62, 0.65, 0.70), 0.05, TILES, BUMP_SIZE);
const GOLD = new Material(new Vector3D(1.00, 0.71, 0.30), 0.12, METAL, BUMP_SIZE);
const BALLS = [
    new Material(new Vector3D(0.97, 0.99, 0.98), 0, GLASS, BUMP_SIZE),
    new Material(new Vector3D(0.80, 0.13, 0.10), 0, MATTE, BUMP_SIZE),
    new Material(new Vector3D(0.10, 0.34, 0.62), 0, MATTE, BUMP_SIZE),
    new Material(new Vector3D(0.92, 0.93, 0.95), 0.02, METAL, BUMP_SIZE),
];

/** detail scales the number of triangles: 1 gives about 180,000. */
export function buildScene(detail = 1): Scene {
    const n = (count: number) => Math.max(6, Math.round(count * Math.sqrt(detail)));
    let faces = (0).AddFloor(40, 0, new List<Face>());
    faces = new Shape(KNOT, new Vector3D(0, 1.75, 0), 0.8, 1).AddFaces(n(960), n(56), faces);
    const materials = [FLOOR, GOLD];
    for (let i = 0; i < BALL_COUNT; i++) {
        const turn = (i / BALL_COUNT) * 2 * Math.PI;
        const radius = i % 2 ? 0.42 : 0.55;
        const center = new Vector3D(3.7 * Math.cos(turn), radius, 3.7 * Math.sin(turn));
        faces = new Shape(SPHERE, center, radius, materials.length).AddFaces(n(84), n(44), faces);
        materials.push(BALLS[i % BALLS.length]);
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
        materials,
    };
}

/** The arrays as the generated functions take them: nodes, triangles, normals, materials. */
export function platoArrays(scene: Scene) {
    return [platoArray(scene.nodes), platoArray(scene.triangles), platoArray(scene.normals), platoArray(scene.materials)] as const;
}

/** An array as the generated functions take it. */
export function platoArray<T>(xs: readonly T[]): Arr<T> {
    return new Arr<T>(xs.length, i => xs[i]);
}

function toArray<T>(xs: { Count(): number; At(i: number): T }): T[] {
    return Array.from({ length: xs.Count() }, (_, i) => xs.At(i));
}
