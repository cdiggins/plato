# Interval culling for the ray marcher

Can a second version of a distance function, one that answers for a whole box of points at once, make a ray marcher over many solids much faster? This experiment writes that version by hand in Plato, uses it to shorten the list of solids that each part of a picture has to ask, and times the result against asking every solid.

The measurements and the verdict are in the [report](../../docs/reports/interval-culling-2026-12-30.md). This page records no numbers: run the commands below for current ones.

## The idea

A distance function such as `ToBox(p, half, rounding)` takes a point. Its interval sibling takes a `Vector3DEnclosure`, which is three intervals, and returns a `NumberEnclosure`, an interval that holds the distance from every point of the box. If the low end of that interval is above zero, no point of the box touches the solid.

A sibling's body is the point version's body with `Vector3DEnclosure` for `Vector3D` and `NumberEnclosure` for `Number`. Compare `ToBox` in [solids.plato](plato/solids.plato) with `ToBox` in the ray marcher's [scene.plato](../../demos/webgpu-raymarcher/plato/scene.plato). The interval arithmetic that makes this work is the standard library's: [enclosures.library.plato](../../stdlib/future/enclosures.library.plato) for numbers and [enclosures-space.library.plato](../../stdlib/future/enclosures-space.library.plato) for points.

The idea and the tiles are from Keeter, "Massively Parallel Rendering of Complex Closed-Form Implicit Surfaces" (SIGGRAPH 2020). That renderer evaluates the surface at every pixel or voxel. This one follows rays by sphere tracing, as the [ray marcher demo](../../demos/webgpu-raymarcher/README.md) does, so its regions are the parts of space that rays pass through.

## Two ways to use the sibling

**Tiles of the picture.** The rays through a tile of pixels fill a pyramid. `PointsAlong` gives a box that holds a slice of that pyramid, `DistanceOver` gives the solid's distance over the box, and `CanTouch` in [main.cu](main.cu) halves the slice until the answer is clear. A solid that cannot touch any ray of the tile leaves the tile's list. Tiles come in levels: each level asks only the solids that its parent tile kept. The lists hold for one position of the camera, and only for rays from the eye.

**Cells of a grid in space.** For each cell, `GridCountAt` finds the least high end among all the solids' intervals. A solid whose low end is above that is the nearest surface at no point of the cell, so it leaves the cell's list. The cell's list then gives exactly the distance that the whole scene gives, at every point of the cell, for any ray: the eye's, a shadow's or a mirror's. The lists hold until the scene changes.

## What is Plato and what is not

| Part | Source | Language |
|---|---|---|
| Intervals, boxes and their arithmetic | the standard library's `enclosures*.plato` in [stdlib/future](../../stdlib/future/) | Plato |
| The few declarations those files need that the demos' core lacks | [foundation.plato](plato/foundation.plato) | Plato |
| Solids as data, interval siblings of the distance functions, the rays of a tile | [solids.plato](plato/solids.plato) | Plato |
| Point distance functions, numbers and vectors | the demos' `scene.plato` and `core.plato` | Plato |
| Scenes, lists, kernels, sphere tracing over a list, timing, picture comparison | [main.cu](main.cu) | CUDA C++, by hand |

The loops over solids are by hand because the default CUDA target gives Plato arrays a fixed capacity, which a scene of thousands of solids exceeds.

## Running it

On Windows, with the CUDA toolkit, Visual Studio 2022's C++ tools and an NVIDIA card. From the root of the repository:

```powershell
dotnet build src/Plato.CLI -c Release
```

```powershell
python experiments/interval-culling/build.py
```

```powershell
python experiments/interval-culling/run.py .temp/interval-culling/results.jsonl
```

```powershell
python experiments/interval-culling/tables.py .temp/interval-culling/results.jsonl
```

`build.py` compiles the Plato sources to `plato.cu` and builds `.temp/interval-culling/interval-culling.exe`. `run.py` runs every group of measurements and writes one JSON object per line; name groups after the file to run only those (`tiles`, `levels`, `bounds`, `large`, `grid`, `cells`, `cpu`). Most of its time goes to marching the largest scenes without culling. `tables.py` prints the results as the tables of the report.

One run of the program prints one line. Its options:

| Option | Meaning |
|---|---|
| `--solids=N` | How many solids the scene has. |
| `--layout=spread` or `clustered` | Solids placed evenly, or gathered into dense clouds. |
| `--shape=mixed` or `beams` | Balls, boxes and rings in turn, or long thin boxes. |
| `--cull=tiles` or `grid` | Which lists to make. |
| `--tiles=128,32,8` | The sides of the tiles, in pixels, one level after another. Each must divide the one before. |
| `--split=2` | A slice of a tile's pyramid is halved while it is longer than this many of its widths. |
| `--grid=64` | How many cells the grid has along the scene's longest side. |
| `--shadows` | Adds a shadow ray toward the sun. Needs the grid. |
| `--bound=ball` | Asks the tiles' question of the ball around each solid, as a renderer with hand-written bounds would. |
| `--target=gpu` or `cpu`, `--threads=N` | Where it runs. |
| `--columns=`, `--rows=`, `--repeats=` | Picture size, and timed repeats after one that is not timed. |
| `--no-plain` | Skips the march of the whole scene, and with it the comparison. |
| `--floor` | Also marches the whole scene with steps nine tenths as long, to show how many pixels that alone changes. |
| `--pictures=prefix` | Writes the pictures as PPM files. |
| `--test` | Runs no picture. Tests the interval functions against the point functions: see below. |

## How a run is checked

- **The siblings themselves.** `--test` takes random solids and boxes, and checks that the distance from points of each box lies inside the interval that the sibling gives for the box. It checks the same for the rays of random tiles against the box from `PointsAlong`. Both counts of failures must be 0, with no allowance: the library rounds every bound outward.
- **Tiles.** The solid that each ray hits when it asks the whole scene must be in the list of that pixel's tile (`culled_by_mistake` must be 0). The two pictures are also compared pixel by pixel. They are not identical: a shorter list lets a ray take longer steps, and a ray that passes within the touching distance of an edge can then land differently. `--floor` measures how many pixels differ from that cause alone.
- **Grid.** The picture must equal, to the last bit, the picture made by asking the whole list inside the scene's box (`unequal_colors` and `unequal_reaches` must be 0). Both step by the distance to the box outside it, which the plain march of the whole scene does not, so against that one the grid's picture differs as the tiles' does.

## What it does not do

- It does not derive the sibling. The interval functions are written by hand, to find out whether deriving them is worth building.
- The ends of the tiles' rectangles and the grid's cells are computed by hand in `main.cu` and rounded to nearest. The cull adds a small slack to cover it.
- The [dated report](../../docs/reports/interval-culling-2026-12-30.md) measured an earlier interval type of this experiment's own, whose ends were rounded to nearest. The library's rounds each end outward, which costs the cull more arithmetic; rerun `run.py` for timings of the current build.
- Solids are joined by the nearer distance only. Melting solids together, as the demo's `Melted` does, is not covered.
- The tiles' lists serve rays from the eye only.
- The grid asks every solid for every cell, with no levels, so building it costs time in proportion to cells times solids.
