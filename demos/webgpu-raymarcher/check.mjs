// Tests the generated TypeScript in Node: that rays can step by the distances without passing through anything, and that
// the light falls where it should.
//   npm run check
import { mkdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { build } from 'esbuild';

const path = p => fileURLToPath(new URL(p, import.meta.url));
mkdirSync(path('dist'), { recursive: true });
await build({ entryPoints: [path('generated/plato.g.ts')], bundle: true, format: 'esm', outfile: path('dist/plato.mjs'), logLevel: 'error' });
const { Scene, Vector3D } = await import('./dist/plato.mjs');

const vector = (x, y, z) => new Vector3D(x, y, z), sun = vector(0.6, 0.62, 0.5).Normalize();
const sceneWith = (melt, twist, clock = 2.4, eye = vector(3, 2.6, 6)) => {
    const ahead = vector(0, 0.8, 0).Subtract(eye).Normalize(), across = ahead.Cross(vector(0, 1, 0)).Normalize();
    return new Scene(eye, 64, ahead, melt, across.Multiply(0.64), twist, across.Cross(ahead).Multiply(0.36), 0.12, sun, 36,
        clock.DropPlace(0), clock.DropPlace(1), clock.DropPlace(2));
};
let seed = 7;
const random = () => (seed = seed * 48271 % 2147483647) / 2147483647;
const within = size => (random() * 2 - 1) * size;
const report = (name, passed, found) => { console.log(`${passed ? 'ok  ' : 'FAIL'} ${name}: ${found}`); if (!passed) process.exitCode = 1; };

for (const [melt, twist] of [[0.02, 0], [0.4, 0.9], [0.8, 2]]) {
    const scene = sceneWith(melt, twist), distance = p => scene.SurfaceAt(p).Distance, name = `melting ${melt}, twist ${twist}`;
    // The distance may not change faster than the point moves.
    let steepest = 0;
    for (let i = 0; i < 40000; i++) {
        const p = vector(within(3.5), 1.6 + within(1.7), within(3)), reach = 10 ** (-3 + 2.5 * random());
        const q = p.Add(vector(within(reach), within(reach), within(reach)));
        steepest = Math.max(steepest, Math.abs(distance(p) - distance(q)) / p.Subtract(q).Length());
    }
    report(`${name}, the distance is safe to step by`, steepest <= 1.01, steepest.toFixed(4));
    // The floor's slope is always 1 and hides the tower's, so the tower is measured alone, from outside.
    let tower = 0;
    for (let i = 0; i < 40000; i++) {
        const p = vector(within(2), within(1.6), within(2)), q = p.Add(vector(within(0.002), within(0.002), within(0.002)));
        if (p.ToTower(twist) > 0) tower = Math.max(tower, Math.abs(p.ToTower(twist) - q.ToTower(twist)) / p.Subtract(q).Length());
    }
    report(`${name}, the tower's distance is safe`, tower <= 1, tower.toFixed(4));
    // A walk in short, equal steps finds nothing before the ray does.
    let missed = 0;
    for (let i = 0; i < 400; i++) {
        const direction = vector(within(2.5), 1.2 + within(1.2), within(1.5)).Subtract(scene.Eye).Normalize(), t = scene.Reach(scene.Eye, direction);
        for (let u = 0; u < Math.min(t, 14) - 0.03; u += 0.02) if (distance(scene.Eye.Add(direction.Multiply(u))) < 0) { missed++; break; }
    }
    report(`${name}, rays that pass through something`, missed === 0, missed);
}

const scene = sceneWith(0.4, 0.9), up = vector(0, 1, 0);
// The tower stands at (-2.1, -0.5), and its shadow falls away from the sun.
const behind = vector(-2.1, 0.004, -0.5).Subtract(vector(sun.X, 0, sun.Z).Normalize().Multiply(1.2));
const [open, shaded] = [vector(0, 0.004, 4), behind].map(p => scene.Sunlit(p));
report('the sun reaches the open floor, and not the floor behind the tower', open > 0.99 && shaded === 0, `${open.toFixed(2)} and ${shaded.toFixed(2)}`);
report('a corner is less open than the open floor', scene.Openness(vector(0.8, 0, 0), up) < 0.8 && scene.Openness(vector(0, 0, 4), up) > 0.99, scene.Openness(vector(0.8, 0, 0), up).toFixed(2));
// No point is inside both rings, and each goes through the hole of the other.
let both = Infinity;
for (let i = 0; i < 200000; i++) {
    const p = vector(within(1.3), 0.7 + within(0.7), within(0.8));
    both = Math.min(both, Math.max(p.StandingRing(), p.LeaningRing()));
}
report('the rings do not touch', both > 0.01, `${(2 * both).toFixed(3)} apart`);
const normal = scene.NormalAt(vector(0.5, 0, 3));
report('the floor faces up', normal.Subtract(up).Length() < 1e-6, normal.Subtract(up).Length().toExponential(1));
let wrong = 0;
for (let row = 0; row < 36; row++) for (let column = 0; column < 64; column++) {
    const { X, Y, Z } = scene.PixelColor(column, row, 1);
    if (![X, Y, Z].every(x => x >= 0 && x <= 1)) wrong++;
}
report('every pixel is a color', wrong === 0, `${wrong} are not`);
