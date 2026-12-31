# Interval culling for a ray marcher over many solids

> Note of 2026-12-31: the experiment has since moved from its own interval type, measured here, to the standard library's `NumberEnclosure`, which rounds each bound outward. The timings below are of the earlier type; see the experiment's README.

**Verdict.** Against a marcher that asks every solid at every step, culling with an interval version of the distance function is far more than ten times faster once the scene has about a hundred solids: 28 to 30 times at 100, about 185 times at 1,000 and 600 to 740 times at 10,000, on the graphics card, with the cost of culling included. It does not reach ten times for a scene the size of the ray marcher demo's: at 10 solids the gain is 4 times. Most of the gain comes from culling at all, not from the interval function. A hand-written ball around each solid gives lists a third longer for compact solids, and falls 4 times behind for long thin ones.

**Recommendation.** Keep it as a library technique for now, and do not build a compiler feature for this alone. The interval version is a mechanical copy of the point version and was the smaller part of the work. If the general lifting pass proposed in compiler-691 (run a function over another kind of number: duals, intervals, batches) is built for derivatives, intervals should be one of its carriers, and this experiment is its test case.

The [experiment](../../experiments/interval-culling/README.md) has the method, the commands and the checks. The [results](data/interval-culling-2026-12-30.jsonl) are one JSON object per run, and the experiment's `tables.py` prints them as tables.

![A thousand solids with shadows, and below it how many solids each 8-pixel tile kept](data/interval-culling-2026-12-30.jpg)

## What was built

For a distance function `f(p)`, the interval sibling takes a box of points and returns an interval that holds `f(p)` for every `p` in the box. The siblings of the demo's `ToBall`, `ToBox` and `ToRing`, and the interval arithmetic under them, are 110 lines of Plato, written by hand. They compile to CUDA with the existing writer. The scene is a list of solids as data, joined by taking the nearest. The loops over that list, the lists for each region, the pictures and the timing are a CUDA C++ program written by hand, because the default CUDA target gives Plato arrays a fixed capacity.

The demo's own scene is a fixed function, not data, so "drop a solid" there would mean a different function for each tile. This experiment did not attempt that: see "When the tenfold claim holds, and when it fails".

Two kinds of region were tried.

- **Tiles of the picture**, in levels of 128, 32 and 8 pixels. A solid leaves a tile's list when its interval, over boxes that hold every ray of the tile, stays above the touching distance. The lists depend on the camera and serve only rays from the eye.
- **Cells of a grid in space**, 64 along the scene's longest side. A solid leaves a cell's list when its interval lies wholly above another surface's. The lists then give exactly the whole scene's distance at every point of the grid, so they serve shadow rays too, and they last until the scene changes.

### What was taken from Keeter's paper

"Massively Parallel Rendering of Complex Closed-Form Implicit Surfaces" (SIGGRAPH 2020) evaluates the surface at every pixel or voxel. It does not trace rays. From it this experiment takes:

- A shallow hierarchy in which each level evaluates only what its parent kept. The paper divides by 64 at each level: tiles of 64 and 8 pixels in 2D, and 64, 16 and 4 voxels in 3D. The tiles here divide by 16 (128, 32 and 8 pixels), and the measurements below confirm that levels matter.
- Where the gain comes from: `min` and `max`. When the intervals of the two arguments do not overlap, one argument is dropped for that region. The paper reports its expression shrinking 17 times for tiles and 216 times for subtiles on its largest model. It also reports that smooth blends "cannot be culled like min and max", and its blended model is its slowest.
- Rounding: the paper found the same output with ordinary rounding as with rounding outward. This experiment rounds to nearest and adds a small slack.
- A caution about scenes as data: the paper's interpreter is 19 times slower than the same expression compiled, before culling earns it back.

The paper gives no factor against a sphere tracer, so the tenfold figure is not a claim of the paper.

## Measurements

One Windows PC with an RTX 4070 Laptop GPU, CUDA 13.3, picture of 1920 by 1080, one ray for each pixel. Other sessions were using the machine, so the program ran at high priority and each time is the least of its repeats. The median of a culled frame was up to 13% above the least.

| Runs | Repeats |
|---|---|
| Tiles, levels, ball comparison | 9 |
| Grid, and the scenes of 100,000 and more | 5 |
| Whole scene with shadows at 10,000 solids, about 9 s a frame | 1 |
| One processor thread | 3, and 1 for the whole scene at 1,000 solids |

"Whole scene" asks every solid at every step, with no bounds of any kind. That is the weakest baseline there is; the grid section adds one with a box around the scene.

Solids are balls, rounded boxes and rings in turn, in a slab above a floor. Their size shrinks as their number grows, so they fill the same share of the slab. "Spread" places them evenly, and "clustered" gathers them into dense clouds.

### Tiles of the picture, rays from the eye

| Solids | Layout | Whole scene, ms | Cull, ms | March, ms | Culled, ms | Times faster | Solids for a tile | Empty tiles |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| 10 | spread | 2.46 | 0.32 | 0.29 | 0.61 | 4.0 | 0.23 | 81% |
| 10 | clustered | 2.51 | 0.32 | 0.30 | 0.62 | 4.0 | 0.26 | 80% |
| 100 | spread | 24.8 | 0.45 | 0.43 | 0.88 | 28 | 0.56 | 66% |
| 100 | clustered | 21.9 | 0.39 | 0.35 | 0.74 | 30 | 0.63 | 76% |
| 1,000 | spread | 271 | 0.76 | 0.68 | 1.44 | 189 | 1.68 | 55% |
| 1,000 | clustered | 280 | 0.83 | 0.71 | 1.55 | 181 | 1.79 | 58% |
| 10,000 | spread | 3,859 | 2.88 | 2.30 | 5.19 | 744 | 6.43 | 49% |
| 10,000 | clustered | 4,152 | 3.82 | 3.10 | 6.94 | 598 | 6.51 | 52% |
| 100,000 | spread | not run | 23.1 | 12.6 | 35.8 | | 32.3 | 47% |
| 100,000 | clustered | not run | 23.2 | 13.6 | 36.8 | | 32.6 | 48% |
| 1,000,000 | spread | not run | 267 | 76.1 | 348 | | 208 | 47% |
| 1,000,000 | clustered | not run | 275 | 113 | 389 | | 208 | 45% |

"Culled" is cull plus march: the lists are made again for every frame. "Solids for a tile" is the mean over 8-pixel tiles.

**Where the gain stops growing.** Up to 10,000 solids the whole scene's time grows with the number of solids and the culled time grows much more slowly, so the factor keeps rising. The whole scene was not marched past 10,000. Its time rose 14 to 15 times from 1,000 to 10,000 solids; if it rises tenfold for each tenfold of solids after that, the factor would be about 1,100 at 100,000 and no higher at a million. That is an extrapolation. What is measured is the cause: from 100,000 to a million solids the cull grows 12 times and becomes 70% to 77% of the frame. Every level's cost grows with the number of solids; the first, which asks every solid for every 128-pixel tile, is the largest at 124 of 267 ms.

In frames per second: the whole scene falls below 60 frames a second near 70 solids. The culled marcher holds it to somewhere between 10,000 and 100,000.

**Layout made little difference.** Culled, clustered scenes ran between 16% faster and 34% slower than spread ones. From 1,000 solids up, both leave about half the tiles empty at this camera.

**Levels matter.** With 10,000 solids, one level of 8-pixel tiles takes 88 ms to cull. Levels of 32 and 8 take 6.4 ms, and 128, 32 and 8 take 2.9 ms. Stopping at 32-pixel tiles makes the cull cheaper (2.0 ms) and the march five times slower (12.0 ms).

**One thread of the processor**, 480 by 270, tiles only, no shadows: 3.3 times at 10 solids, 15 to 16 at 100 and 48 to 50 at 1,000 (14 s against 0.29 s). At 1,000 solids the cull is half the culled frame. Timings with many threads followed the machine's other work and are not reported.

### The interval function against a ball around each solid

A renderer without interval siblings would cull with a bound written by hand. This run asks the tiles' question of the ball around each solid. Each pair ran twice, turn about; both runs are shown, because the same configuration differed by up to 20% between runs.

| Solids | Shape | Question asked of | Culled, ms | Solids for a tile |
|---|---|---|---:|---:|
| 1,000 | mixed | the solid | 1.47 and 1.77 | 1.68 |
| 1,000 | mixed | the ball | 2.06 and 2.04 | 2.35 |
| 10,000 | mixed | the solid | 6.67 and 6.09 | 6.43 |
| 10,000 | mixed | the ball | 7.32 and 6.82 | 8.56 |
| 1,000 | long thin boxes | the solid | 2.01 and 1.90 | 1.79 |
| 1,000 | long thin boxes | the ball | 9.97 and 8.74 | 12.0 |
| 10,000 | long thin boxes | the solid | 7.70 and 7.21 | 7.50 |
| 10,000 | long thin boxes | the ball | 27.4 and 28.3 | 33.9 |

For compact solids the ball's lists are a third longer and the frame is 10% to 40% slower, which at 10,000 solids is not far outside the variation between runs. For boxes twenty times as long as thick, the interval function keeps lists 4.5 to 6.7 times shorter and the frame is about 4 times faster. The whole scene was not marched for the long boxes.

### Cells of a grid in space, with shadow rays

The shadow ray is the demo's `Sunlit`: up to 70 more steps toward the sun from each surface. In these runs it about doubles the distance calls. "In its box" is the whole list with one box around the scene, written by hand, which lets rays skip the empty space outside it. It is the least that a marcher written with any care would have.

| Solids | Layout | Shadows | Whole scene, ms | In its box, ms | Build grid, ms | March, ms | Times faster than whole scene: march | Grid built each frame | Times faster than the box, grid built each frame |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|
| 10 | spread | no | 2.05 | 1.28 | 0.30 | 0.54 | 3.8 | 2.4 | 1.5 |
| 100 | spread | no | 25.9 | 12.4 | 0.51 | 0.90 | 29 | 18 | 8.8 |
| 1,000 | spread | no | 276 | 165 | 2.12 | 1.08 | 255 | 86 | 52 |
| 10,000 | spread | no | 4,106 | 2,725 | 17.6 | 2.64 | 1,556 | 203 | 135 |
| 10 | spread | yes | 3.89 | 2.12 | 0.43 | 0.86 | 4.5 | 3.0 | 1.6 |
| 10 | clustered | yes | 5.07 | 2.09 | 0.58 | 0.97 | 5.2 | 3.3 | 1.4 |
| 100 | spread | yes | 48.3 | 19.6 | 0.57 | 1.40 | 35 | 25 | 9.9 |
| 100 | clustered | yes | 47.3 | 24.2 | 0.54 | 1.46 | 32 | 24 | 12 |
| 1,000 | spread | yes | 585 | 294 | 2.19 | 1.70 | 344 | 150 | 76 |
| 1,000 | clustered | yes | 600 | 382 | 2.40 | 2.61 | 230 | 120 | 76 |
| 10,000 | spread | yes | 8,523 | 5,063 | 18.6 | 4.48 | 1,901 | 370 | 220 |
| 10,000 | clustered | yes | 8,971 | 6,225 | 23.3 | 8.24 | 1,089 | 284 | 197 |

This is a selection of the 16 runs; the results file has the rest.

Against the box, with the grid built every frame, the factor at 100 solids is 9 to 12: the tenfold line is crossed at about a hundred solids by this measure too, but only just.

**Tiles or grid.** For rays from the eye with lists made each frame, tiles are faster: 5.2 ms against 20 ms at 10,000 spread solids, because the grid has no levels and every cell asks every solid. The grid wins when the scene holds still, so that it is built once, or when rays other than the eye's are marched, which tiles cannot serve at all. The demo's marcher also follows shadow rays, mirror rays and samples for dark corners; what share of its steps they take was not measured.

A grid twice as fine marched 1.6 times faster at 10,000 solids with shadows and took 8 times longer to build (142 ms).

## Correctness

A faster wrong picture is not a result. Four checks were made.

- **The interval functions enclose the point functions.** The program's `--test` took 200,000 random solids and boxes and 3.2 million points in them: no distance fell outside its interval. The same number of points on the rays of random tiles all fell inside the box that `PointsAlong` gives.
- **Tiles: no solid culled by mistake.** In all 8 runs, the solid that each ray hits when it asks the whole scene is in the list of that pixel's tile.
- **Grid: identical, to the last bit, to the whole list in the same box.** In all 16 runs, every pixel's color and every ray's length equal those of the "in its box" march. Inside the box the cell lists give the same distance as the whole list at every point, so nothing can differ.
- **Against the plain whole scene, the pictures differ at up to 2.3% of pixels**, for tiles and grid alike. Pixels count as differing when a channel is off by more than 2 of 255.

The last needs explaining, because it is not the cull. A shorter list, or a box around the scene, lets a ray take different steps, and sphere tracing calls a ray "touching" within a tolerance, so a ray that passes close to an edge can land on either side of it. To see how much that alone does, the whole scene was marched again with every step nine tenths as long and no culling.

| Solids | Layout | Tiles differ from whole scene | Grid differs | Grid with shadows differs | Whole scene with shorter steps differs |
|---|---|---:|---:|---:|---:|
| 10 | spread | 29 | 41 | 384 | 11 |
| 10 | clustered | 30 | 40 | 1,259 | 40 |
| 100 | spread | 752 | 828 | 2,030 | 749 |
| 100 | clustered | 388 | 690 | 1,860 | 840 |
| 1,000 | spread | 9,901 | 8,889 | 10,673 | 11,359 |
| 1,000 | clustered | 8,688 | 8,552 | 11,062 | 9,643 |
| 10,000 | spread | 47,441 | 39,267 | 36,170 | not run |
| 10,000 | clustered | 40,740 | 29,643 | 26,161 | not run |

From 100 solids up, culling changes about as many pixels as shorter steps do. In the one difference picture that was looked at (1,000 spread solids, tiles) they lie along the outlines of solids. Three things remain open:

- At 10 spread solids the tiles change 29 pixels and shorter steps 11. The counts are too small to say more.
- In each tiles run, 56 to 88 rays hit in one picture and miss in the other. The audit shows that no solid they should hit was culled. The likely cause is rays that run out of their 180 steps along a surface in one picture and not in the other; this was not confirmed.
- With shadows the grid differs more at small scenes. Outside the scene's box its shadow ray steps by the distance to the box and takes no shade there, where the plain marcher takes a little from solids just inside. The bit-for-bit check cannot see this, because its reference does the same.

The checks earned their keep. The first run of the tiles gave empty lists and hundreds of thousands of wrong pixels (see compiler-693 below). Two shortcuts in the shadow ray passed the bit-for-bit check and were caught by the comparison with the plain whole scene. A fresh review then found that the unculled runs at 10,000 solids were launched in pieces too small to keep the card busy, which had inflated those factors by up to 1.4 times; the numbers here are from after that fix.

## When the tenfold claim holds, and when it fails

It holds when all of these are true:

- The scene is a list of solids as data, a hundred or more of them.
- They are joined by taking the nearest.
- The comparison is against asking every solid, with at most a box around the scene.

On the card, spread or clustered, with or without shadow rays, the factor is then 9 or more and grows with the size of the scene. On one processor thread, measured for tiles only, it is 15 or more.

It fails, or was not shown, in these cases:

- **Small scenes.** At 10 solids the factor is 4 for tiles and 2.1 to 3.3 for a grid built each frame, and much of that comes from the 80% of tiles that see nothing. The demo's scene has seven solids and a floor. Its frame was not measured, but nothing here suggests ten times for it.
- **Scenes as fixed functions.** The demo's `SurfaceAt` is one expression. Dropping a solid for a tile needs either a different compiled function for each tile, which a shader cannot get at run time, or the scene turned into data, which costs an interpreter. A middle way, a compiled function that takes a mask of which parts to skip, was not tried.
- **Against a marcher that already culls.** Against hand-written balls the interval function is 10% to 40% faster for compact solids. Its real advantages are that nobody has to write the bound, and that the bound fits shapes a ball fits badly. No bounding volume hierarchy was measured.
- **Melted solids.** The demo's `Melted` mixes two distances where they are within a reach of each other. The interval of its `Clamp` is exact when the two intervals are farther apart than the reach, so it should be cullable, unlike the `exp` blends in Keeter's paper. This was not tested.
- **Twisted solids.** `ToTower` needs intervals of `Sin` and `Cos`, which were not written, and its bounds would be loose because the turn angle and the point depend on the same coordinate.

## What was hard

1. **The C++ and CUDA writer ignored the declared `Multiply`.** For a record of two numbers it wrote `a * b` as the product of the low ends and the product of the high ends, and never called the `Multiply` that the program declares. No diagnostic; wrong numbers. The WGSL and TypeScript writers are right. Filed as compiler-693, and worked around by naming the function `Times`.
2. **Squares.** `x * x` over an interval that straddles zero gives a negative low end unless the arithmetic knows both factors are the same number. The demo's `Length` is `v.Dot(v).Sqrt`, so a blind copy is correct and looser. The hand version uses a `Square`. How much looser the blind copy is was not measured.
3. **The two terms of `ToBox`** (distance outside, depth inside) are never both non-zero at one point, and interval arithmetic adds their worst cases anyway. The result is safe and a little loose.
4. **Arrays.** The lists and the loops over them could not be Plato on the default CUDA target. The host-CPU profile with passes (`--cpp --profile=cpu64i32 --cpp-passes`) has dynamic arrays and was not tried.
5. **`Sin`, `Cos` and `ToInteger` have no CUDA mapping** in the default target, so the demo's own `SurfaceAt` is skipped there. Filed as compiler-694.
6. **Sphere tracing depends on where the steps land.** Any change to the steps changes outline pixels, so a pixel comparison alone cannot prove a cull right. The audit of the lists, the test of the siblings and the bit-for-bit grid check do.

What was easy: the interval siblings themselves. Each body is the point version's body with `Box` for `Vector3D` and `Interval` for `Number`, and they compiled on the first attempt.

## How the compiler would derive the sibling

Compiler-691, filed on the day of this report, already proposes the mechanism, and uncommitted work on it (`src/Plato.Compiler/Checking/Lifting/`) was in the checkout when this was written: after generics are resolved, replace `Number` by a carrier type through a function and everything it calls, and resolve overloads again so the carrier's own `Abs`, `Sqrt` or `Min` is used where the library has one. This experiment supports that design and adds the following for the interval carrier.

| Plato construct | What lifting to intervals needs |
|---|---|
| Arithmetic, `Abs`, `Sqrt`, `Min`, `Max`, `Clamp` | A library overload for the interval type. `Min` is written with a conditional in `core.plato`, so without an overload it falls under the row for conditionals and loses tightness. |
| `x * x`, `v.Dot(v)` | Recognize the square, or accept looser bounds. |
| A conditional on a comparison of numbers | The comparison of two intervals can be undecided. Then both arms are evaluated and the result is the interval that spans both. Culling needs more than that: which arm was taken for the whole region is the fact that drops a solid, so the lifted function should be able to report it. |
| A conditional or `match` on an integer, a Boolean or a sum's case | Nothing: these are not lifted. Dispatch on a solid's kind passed through unchanged here. |
| Loops and recursion with integer counters | Lift the body. A fold of `Min` over a list of solids lifts. |
| Loops that end on a comparison of numbers, such as the marcher's `Reach` | Not liftable in general. The marcher is not what gets lifted; the distance function is. |
| Division | A policy for a divisor that straddles zero. |
| `Sin`, `Cos`, `Exp`, `Pow`, `Floor` | Library overloads. Bounds are safe and often loose. |
| Stored function values, as in the standard library's `FunctionSdf3D` | Open in compiler-691, and open here. |

The derivation is the smaller part. The interval arithmetic and the three siblings are 110 lines of Plato, of which a lifting pass would have written about 20: the siblings and the rays of a tile. The tiles, levels, lists and grid are about 230 lines of the CUDA program, and a derived sibling would not have removed any of them. The standard library already has bounds supplied by hand for this purpose (`BoundedSdf3D`, `MayIntersect`, `IsCulledBy` in `implicit-sdf.library.plato`).

## Recommendation

1. **Fix compiler-693.** It gives wrong numbers for any record of numbers with its own arithmetic.
2. **Add interval arithmetic to the standard library** (plato-254), starting from this experiment's and changing two things that ticket asks for: ends rounded outward, and a name that does not collide with the library's existing interval types, which are ranges. The experiment's `--test` is the shape of the law to write: sampled points must fall inside the interval.
3. **Build the culling as a library**: lists for the cells of a grid, made with whatever bound a solid offers, its interval function or a hand-written one. The grid serves every ray and is exact, so it is the better first design for a marcher with shadows. Give it levels before using it on scenes that move.
4. **Do not build automatic derivation for this alone.** Take it when compiler-691 is built, as one more carrier.
5. **Leave the demo's marcher as it is.** Seven solids in a fixed function is the case this does not help.

## Not measured

- The demo's own scene and frame, and anything through WebGPU. All timings are CUDA or one processor thread.
- Processor timings with many threads, and the grid on the processor.
- Mirrors and the demo's `Openness`. The grid's exactness argument covers them, and the timing does not.
- Melted and twisted solids, and scenes as trees of operations.
- A blind copy of the point functions with no `Square`, and intervals rounded outward.
- The whole scene past 10,000 solids, for long thin boxes at any size, and with shorter steps at 10,000.
- Why 56 to 88 rays in each tiles run hit in one picture and miss in the other.
- A grid with levels, and any scene that moves.
- A bounding volume hierarchy or other standard structure as the baseline. The ball comparison is the only baseline that culls.
