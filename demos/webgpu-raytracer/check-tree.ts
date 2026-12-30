// Checks that a ray finds every triangle through the tree, also where triangles lie on top of each other:
// their boxes share one middle, so no split by place parts them.
import { Ray, Triangle, Vector3D } from './generated/plato.g';
import { platoArray } from './scene';

/** A triangle that faces up the Z axis, with its right angle at (x, 0, 0). */
const flat = (x: number, size = 1) => new Triangle(new Vector3D(x, 0, 0), 0, new Vector3D(size, 0, 0), new Vector3D(0, size, 0));
const stack = (count: number, x = 0) => Array.from({ length: count }, () => flat(x));
const row = (count: number, step: number, size: number) => Array.from({ length: count }, (_, i) => flat(i * step, size));

/** No ray meets this one. */
const EMPTY = flat(0, 0);

/**
 * The number of triangles that a ray aimed at them misses. The tree is built over all of them. Then each in turn
 * is kept while the others are made empty, so that the ray can meet only that one.
 */
function countMissed(triangles: readonly Triangle[]): number {
    const tree = triangles.length.BuildTree(platoArray(triangles.map(t => t.BoxOf())));
    return triangles.filter((t, wanted) => {
        const ordered = triangles.map((_, i) => tree.Order.At(i) === wanted ? t : EMPTY);
        const inside = t.A.Add(t.AB.Multiply(0.2)).Add(t.AC.Multiply(0.2));
        const ray = new Ray(inside.Add(new Vector3D(0, 0, 1)), new Vector3D(0, 0, -1));
        const hit = ray.Trace(9, false, tree.Nodes, platoArray(ordered)).Triangle;
        return hit < 0 || tree.Order.At(hit) !== wanted;
    }).length;
}

const cases: [name: string, triangles: Triangle[]][] = [
    ...Array.from({ length: 40 }, (_, i): [string, Triangle[]] => [`a stack of ${i + 1}`, stack(i + 1)]),
    ['a stack of 20 in a row of 30', [...row(30, 2, 1), ...stack(20, 14)]],
    ['a row of 50 too large for the cost of a split', row(50, 1e15, 2e15)],
];
const failures = cases.map(([name, triangles]) => ({ name, missed: countMissed(triangles) })).filter(f => f.missed > 0);
if (failures.length) throw new Error(failures.map(f => `rays miss ${f.missed} triangles of ${f.name}`).join('\n'));
console.log(`rays find every triangle in ${cases.length} cases`);
