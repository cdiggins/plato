// Times a ray marcher over a list of solids with and without interval culling of the list for each tile of the
// picture, on the graphics card or on the processor's threads, and compares the two pictures.
//
// The distance functions, their interval siblings and the interval arithmetic are Plato, in plato.cu, which build.py
// generates. This file is the part Plato's default CUDA target has no arrays for: the scene, the lists, the kernels
// and the clock. README.md has the commands and the method.

#include "plato.cu"

#include <omp.h>

#include <algorithm>
#include <chrono>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <vector>

// How far from a surface point the normal's four samples are taken, along each axis.
#define NORMAL_REACH 0.0008f

// What every kernel reads about the picture.
struct Frame
{
    View view;
    int columns;
    int rows;
    float3 sun;
    float farEnd;      // Farther than this along a ray nothing is looked for.
    float touching;    // Closer than this, times one plus the distance from the eye, counts as on the surface.
    int mostSteps;
    float slack;       // Added to what counts as touching when the tiles cull: see where main sets it.
    float split;       // A slice of a tile's pyramid is halved while it is longer than this many of its widths.
    float shortest;    // No slice is halved below this length.
    float widest;      // The longer of Across and Upward.
    float pace;        // The share of the safe distance that a ray steps by: 1, or less to see what shorter steps change.
    int shadows;       // Whether a second ray goes from each surface toward the sun.
};

// Where a distance call finds its solids. Without a grid: one list, the same wherever the point is. With a grid: the
// list of the cell that the point is in.
struct Scope
{
    const Solid* solids;
    const int* list;       // Null for the solids in order.
    int count;
    // The box around every solid, with `pad` to spare. Outside it a ray steps by its distance to the box.
    int bounded;
    float3 low;
    float3 high;
    float pad;
    // The grid that divides the box into cubes of side `cell`, when cells is not null. Cell c's solids are
    // cells[c * cellStride] onward, cellCounts[c] of them.
    const int* cells;
    const int* cellCounts;
    int cellStride;
    float cell;
    int along[3];
};

// The lists of one level of tiles. Tile t's solids are lists[t * stride] onward, counts[t] of them. A level with no
// lists stands for the whole scene: every tile has all `stride` solids, in order.
struct Level
{
    int tile;          // Pixels along a side.
    int across;        // Tiles in a row.
    int down;
    int stride;
    const int* lists;
    const int* counts;
};

// Solid is what the ray hit: -1 for the floor, -2 for nothing.
// Calls is how many solids' distances the pixel asked for.
struct Pixel { uint32_t color; float reach; int steps; int solid; int calls; };

// The list for a point. False outside the box, where there is none.
PLATO_FN bool ListAt(const Scope& s, float3 p, const int*& list, int& count)
{
    list = s.list;
    count = s.count;
    if (!s.bounded) return true;
    if (p.x < s.low.x || p.y < s.low.y || p.z < s.low.z || p.x >= s.high.x || p.y >= s.high.y || p.z >= s.high.z) return false;
    if (!s.cells) return true;
    int x = plato::min_((int)((p.x - s.low.x) / s.cell), s.along[0] - 1);
    int y = plato::min_((int)((p.y - s.low.y) / s.cell), s.along[1] - 1);
    int z = plato::min_((int)((p.z - s.low.z) / s.cell), s.along[2] - 1);
    int c = (z * s.along[1] + y) * s.along[0] + x;
    list = s.cells + (size_t)c * s.cellStride;
    count = s.cellCounts[c];
    return true;
}

// Outside the scene's box, no solid is nearer than this.
PLATO_FN float ToSceneBox(const Scope& s, float3 p)
{ return ToBox(p - (s.low + s.high) * 0.5f, (s.high - s.low) * 0.5f, 0.0f) + s.pad; }

// The distance to the floor and the solids. `calls` counts the solids asked.
PLATO_FN float SceneDistance(const Scope& s, float3 p, int& calls)
{
    const int* list;
    int count;
    if (!ListAt(s, p, list, count)) return Min(p.y, ToSceneBox(s, p));
    calls += count;
    float distance = p.y;
    if (list) for (int k = 0; k < count; k++) distance = Min(distance, Distance(s.solids[list[k]], p));
    else for (int k = 0; k < count; k++) distance = Min(distance, Distance(s.solids[k], p));
    return distance;
}

// The solid nearest to a point, or -1 for the floor.
PLATO_FN int NearestSolid(const Scope& s, float3 p)
{
    const int* list;
    int count;
    if (!ListAt(s, p, list, count)) return -1;
    float distance = p.y;
    int nearest = -1;
    for (int k = 0; k < count; k++)
    {
        int i = list ? list[k] : k;
        float d = Distance(s.solids[i], p);
        if (d < distance) { distance = d; nearest = i; }
    }
    return nearest;
}

PLATO_FN float3 SlopeToward(const Scope& s, float3 p, float3 corner, int& calls)
{ return corner * SceneDistance(s, p + corner * NORMAL_REACH, calls); }

// The share of the sun that reaches a place, as the demo's Sunlit has it. Outside the scene's box the ray steps by its
// distance to the box and takes no shade from it: that distance says how far the box is, not how nearly a solid
// blocks the sun.
PLATO_FN float Sunlit(const Frame& f, const Scope& s, float3 origin, int& calls)
{
    float share = 1.0f;
    float t = 0.02f;
    for (int steps = 0; steps < 70 && t < 9.0f; steps++)
    {
        const int* list;
        int count;
        if (!ListAt(s, origin + f.sun * t, list, count)) { t += ToSceneBox(s, origin + f.sun * t); continue; }
        float distance = SceneDistance(s, origin + f.sun * t, calls);
        if (distance < f.touching) return 0.0f;
        share = Min(share, 14.0f * distance / t);
        t += Clamp(distance, 0.015f, 0.4f);
    }
    return share * share * (3.0f - 2.0f * share);
}

PLATO_FN uint32_t Shown(float3 c)
{
    uint32_t r = (uint32_t)(sqrtf(Clamp(c.x, 0.0f, 1.0f)) * 255.0f + 0.5f);
    uint32_t g = (uint32_t)(sqrtf(Clamp(c.y, 0.0f, 1.0f)) * 255.0f + 0.5f);
    uint32_t b = (uint32_t)(sqrtf(Clamp(c.z, 0.0f, 1.0f)) * 255.0f + 0.5f);
    return r | (g << 8) | (b << 16) | 0xff000000u;
}

// One pixel: sphere tracing as in the demo's Reach, then the normal, the sun, its shadow if asked, and the haze.
PLATO_FN Pixel MarchPixel(const Frame& f, const Scope& s, int column, int row)
{
    int calls = 0;
    float x = 2.0f * (column + 0.5f) / f.columns - 1.0f;
    float y = 1.0f - 2.0f * (row + 0.5f) / f.rows;
    float3 direction = Normalize(f.view.Ahead + f.view.Across * x + f.view.Upward * y);
    float t = 0.0f;
    int steps = 0;
    bool hit = false;
    while (steps < f.mostSteps && t < f.farEnd)
    {
        float distance = SceneDistance(s, f.view.Eye + direction * t, calls);
        if (distance < f.touching * (1.0f + t)) { hit = true; break; }
        t += distance * f.pace;
        steps++;
    }
    float3 sky = Blend(make_float3(0.42f, 0.50f, 0.58f), make_float3(0.08f, 0.19f, 0.42f), sqrtf(Max(direction.y, 0.0f)));
    Pixel pixel;
    pixel.steps = steps;
    pixel.calls = calls;
    if (!hit) { pixel.color = Shown(sky); pixel.reach = f.farEnd; pixel.solid = -2; return pixel; }
    float3 p = f.view.Eye + direction * t;
    float3 normal = Normalize(SlopeToward(s, p, make_float3(1.0f, -1.0f, -1.0f), calls)
        + SlopeToward(s, p, make_float3(-1.0f, 1.0f, -1.0f), calls)
        + SlopeToward(s, p, make_float3(-1.0f, -1.0f, 1.0f), calls)
        + SlopeToward(s, p, make_float3(1.0f, 1.0f, 1.0f), calls));
    int nearest = NearestSolid(s, p);
    uint32_t h = (uint32_t)(nearest + 1) * 2654435761u;
    float3 paint = nearest < 0 ? make_float3(0.30f, 0.32f, 0.35f)
        : make_float3(0.2f + 0.7f * ((h >> 8) & 255) / 255.0f, 0.2f + 0.7f * ((h >> 16) & 255) / 255.0f, 0.2f + 0.7f * (h >> 24) / 255.0f);
    float facing = Max(Dot(normal, f.sun), 0.0f);
    if (f.shadows && facing > 0.0f) facing *= Sunlit(f, s, p + normal * 0.004f, calls);
    float3 light = paint * (0.25f + 0.9f * facing);
    pixel.color = Shown(Blend(light, sky, 1.0f - expf(-0.0022f * t * t)));
    pixel.reach = t;
    pixel.solid = nearest;
    pixel.calls = calls;
    return pixel;
}

// The part of the picture that a tile covers, as PointsAlong counts it: from -1 to 1 both ways.
PLATO_FN NumberEnclosure TileAcross(const Frame& f, int tile, int column)
{ return NumberEnclosure{ 2.0f * (column * tile) / f.columns - 1.0f, 2.0f * Min((column + 1) * tile, f.columns) / f.columns - 1.0f }; }
PLATO_FN NumberEnclosure TileDown(const Frame& f, int tile, int row)
{ return NumberEnclosure{ 1.0f - 2.0f * Min((row + 1) * tile, f.rows) / f.rows, 1.0f - 2.0f * (row * tile) / f.rows }; }

// Whether a ray through the rectangle x, y of the picture can come to touch the solid. False is proof that none
// does: some set of boxes holds every point of those rays, and over each the solid's distance stays above touching.
// True may be a false alarm.
//
// The pyramid of rays is cut into slices by depth, and a slice is one call of the interval sibling over the box that
// PointsAlong gives. A slice that leaves the question open is halved, until it is about as long as it is wide.
PLATO_FN bool CanTouch(const Frame& f, Solid solid, NumberEnclosure x, NumberEnclosure y)
{
    NumberEnclosure lengths = DirectionLengths(f.view, x, y);
    float width = Max(x.High - x.Low, y.High - y.Low) * f.widest;
    float from[32];
    float to[32];
    int waiting = 1;
    from[0] = 0.0f;
    to[0] = f.farEnd / lengths.Low;
    while (waiting > 0)
    {
        waiting--;
        float near = from[waiting];
        float far = to[waiting];
        NumberEnclosure distance = DistanceOver(solid, PointsAlong(f.view, x, y, NumberEnclosure{ near, far }));
        float touching = f.touching * (1.0f + far * lengths.High) + f.slack;
        if (distance.Low > touching) continue;
        if (distance.High <= touching) return true;
        float length = far - near;
        if (length <= f.split * far * width || length <= f.shortest || waiting > 29) return true;
        float middle = 0.5f * (near + far);
        from[waiting] = middle; to[waiting] = far; waiting++;
        from[waiting] = near; to[waiting] = middle; waiting++;
    }
    return false;
}

// Place g of the flags is one tile of the new level and one place in its parent tile's list.
PLATO_FN unsigned char FlagAt(const Frame& f, const Solid* solids, Level parent, int tile, int across, size_t g)
{
    int t = (int)(g / parent.stride);
    int place = (int)(g % parent.stride);
    int column = t % across;
    int row = t / across;
    int above = (row * tile / parent.tile) * parent.across + column * tile / parent.tile;
    int count = parent.lists ? parent.counts[above] : parent.stride;
    if (place >= count) return 0;
    int i = parent.lists ? parent.lists[(size_t)above * parent.stride + place] : place;
    return CanTouch(f, solids[i], TileAcross(f, tile, column), TileDown(f, tile, row)) ? 1 : 0;
}

PLATO_FN int CountAt(const unsigned char* flags, int stride, int t)
{
    int count = 0;
    for (int k = 0; k < stride; k++) count += flags[(size_t)t * stride + k];
    return count;
}

PLATO_FN void FillAt(const unsigned char* flags, Level parent, int tile, int across, int stride, int* lists, int t)
{
    int above = ((t / across) * tile / parent.tile) * parent.across + (t % across) * tile / parent.tile;
    int count = 0;
    for (int k = 0; k < parent.stride; k++)
        if (flags[(size_t)t * parent.stride + k])
            lists[(size_t)t * stride + count++] = parent.lists ? parent.lists[(size_t)above * parent.stride + k] : k;
}

// The box of grid cell c.
PLATO_FN Vector3DEnclosure CellBox(const Scope& s, int c)
{
    int x = c % s.along[0], y = (c / s.along[0]) % s.along[1], z = c / (s.along[0] * s.along[1]);
    return Vector3DEnclosure{ NumberEnclosure{ s.low.x + x * s.cell, s.low.x + (x + 1) * s.cell }, NumberEnclosure{ s.low.y + y * s.cell, s.low.y + (y + 1) * s.cell },
        NumberEnclosure{ s.low.z + z * s.cell, s.low.z + (z + 1) * s.cell } };
}

// A solid stays in a cell's list unless its distance is, over the whole cell, more than some other surface's: more
// than `upper`, the least of the high ends. One that is dropped is the nearest surface at no point of the cell, so the
// cell's list gives the same distance there as the whole scene. The small number allows for rounding.
PLATO_FN bool StaysIn(Solid solid, Vector3DEnclosure cell, float upper) { return DistanceOver(solid, cell).Low <= upper + 1e-4f; }

PLATO_FN int GridCountAt(const Scope& s, int c, float& upper)
{
    Vector3DEnclosure cell = CellBox(s, c);
    upper = cell.Y.High;
    for (int i = 0; i < s.count; i++) upper = Min(upper, DistanceOver(s.solids[i], cell).High);
    int count = 0;
    for (int i = 0; i < s.count; i++) count += StaysIn(s.solids[i], cell, upper);
    return count;
}

PLATO_FN void GridFillAt(const Scope& s, int c, float upper, int stride, int* lists)
{
    Vector3DEnclosure cell = CellBox(s, c);
    int count = 0;
    for (int i = 0; i < s.count; i++)
        if (StaysIn(s.solids[i], cell, upper)) lists[(size_t)c * stride + count++] = i;
}

__global__ void GridCountKernel(Scope s, int first, int cells, float* uppers, int* counts)
{
    int c = first + blockIdx.x * blockDim.x + threadIdx.x;
    if (c < cells) counts[c] = GridCountAt(s, c, uppers[c]);
}

__global__ void GridFillKernel(Scope s, int first, int cells, const float* uppers, int stride, int* lists)
{
    int c = first + blockIdx.x * blockDim.x + threadIdx.x;
    if (c < cells) GridFillAt(s, c, uppers[c], stride, lists);
}

__global__ void FlagKernel(Frame f, const Solid* solids, Level parent, int tile, int across, size_t total, unsigned char* flags)
{
    size_t g = (size_t)blockIdx.x * blockDim.x + threadIdx.x;
    if (g < total) flags[g] = FlagAt(f, solids, parent, tile, across, g);
}

__global__ void CountKernel(const unsigned char* flags, int stride, int tiles, int* counts)
{
    int t = blockIdx.x * blockDim.x + threadIdx.x;
    if (t < tiles) counts[t] = CountAt(flags, stride, t);
}

__global__ void FillKernel(const unsigned char* flags, Level parent, int tile, int across, int stride, int tiles, int* lists)
{
    int t = blockIdx.x * blockDim.x + threadIdx.x;
    if (t < tiles) FillAt(flags, parent, tile, across, stride, lists, t);
}

// The scope of a pixel: with tiles, the list of its tile.
PLATO_FN Scope ScopeAt(Scope s, Level level, int column, int row)
{
    if (!level.lists) return s;
    int t = (row / level.tile) * level.across + column / level.tile;
    s.list = level.lists + (size_t)t * level.stride;
    s.count = level.counts[t];
    return s;
}

// A block is 8 by 8 pixels, so with tiles of 8 every thread of a block walks the same list.
__global__ void MarchKernel(Frame f, Scope scope, Level level, int left, int top, int right, int bottom,
    uint32_t* colors, float* reaches, int* steps, int* hits, int* calls)
{
    int column = left + blockIdx.x * blockDim.x + threadIdx.x;
    int row = top + blockIdx.y * blockDim.y + threadIdx.y;
    if (column >= right || row >= bottom) return;
    Pixel pixel = MarchPixel(f, ScopeAt(scope, level, column, row), column, row);
    int at = row * f.columns + column;
    colors[at] = pixel.color;
    reaches[at] = pixel.reach;
    steps[at] = pixel.steps;
    hits[at] = pixel.solid;
    calls[at] = pixel.calls;
}

static void Check(cudaError_t error, const char* what)
{
    if (error == cudaSuccess) return;
    fprintf(stderr, "%s: %s\n", what, cudaGetErrorString(error));
    exit(1);
}

static double Now()
{ return std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now().time_since_epoch()).count(); }

// Memory that either the card or the host holds, grown when asked for more.
template <typename T> struct Store
{
    T* data = nullptr;
    size_t size = 0;
    bool card = false;
    void Ensure(size_t wanted)
    {
        if (wanted <= size) return;
        if (card) { if (data) cudaFree(data); Check(cudaMalloc(&data, wanted * sizeof(T)), "cudaMalloc"); }
        else { free(data); data = (T*)malloc(wanted * sizeof(T)); if (!data) { fprintf(stderr, "out of memory\n"); exit(1); } }
        size = wanted;
    }
    std::vector<T> ToHost(size_t count) const
    {
        std::vector<T> host(count);
        if (card) Check(cudaMemcpy(host.data(), data, count * sizeof(T), cudaMemcpyDeviceToHost), "download");
        else memcpy(host.data(), data, count * sizeof(T));
        return host;
    }
};

struct Picture
{
    Store<uint32_t> colors;
    Store<float> reaches;
    Store<int> steps;
    Store<int> hits;
    Store<int> calls;
    void Ensure(bool card, size_t pixels)
    {
        colors.card = reaches.card = steps.card = hits.card = calls.card = card;
        colors.Ensure(pixels); reaches.Ensure(pixels); steps.Ensure(pixels); hits.Ensure(pixels); calls.Ensure(pixels);
    }
};

struct Lists
{
    Store<int> lists;
    Store<int> counts;
    Level level;
};

static bool onCard = true;

// Marches the whole picture. On the card it goes in pieces, because Windows stops a kernel that runs for more than
// about two seconds. A piece is as many rows as `budget` distance calls allow, by the caller's guess of the calls for
// a pixel. The budget keeps a piece well above the hundred thousand pixels that the card needs to be busy.
static double March(const Frame& f, Scope scope, Level level, double callsPerPixel, Picture& picture)
{
    double start = Now();
    if (!onCard)
    {
        #pragma omp parallel for schedule(dynamic, 1)
        for (int band = 0; band < (f.rows + 7) / 8; band++)
            for (int row = band * 8; row < std::min(f.rows, band * 8 + 8); row++)
                for (int column = 0; column < f.columns; column++)
                {
                    Pixel pixel = MarchPixel(f, ScopeAt(scope, level, column, row), column, row);
                    int at = row * f.columns + column;
                    picture.colors.data[at] = pixel.color;
                    picture.reaches.data[at] = pixel.reach;
                    picture.steps.data[at] = pixel.steps;
                    picture.hits.data[at] = pixel.solid;
                    picture.calls.data[at] = pixel.calls;
                }
        return Now() - start;
    }
    const double budget = 6e10;
    double pixels = budget / std::max(1.0, callsPerPixel);
    int wide = f.columns, tall = f.rows;
    if (pixels < (double)f.columns * f.rows)
    {
        // Rows of blocks while a row fits the budget, and otherwise part of one row.
        tall = 8 * std::max(1, (int)(pixels / f.columns / 8.0));
        if (pixels < f.columns * 8.0) wide = 64 * std::max(1, (int)(pixels / 8.0 / 64.0));
    }
    for (int top = 0; top < f.rows; top += tall)
        for (int left = 0; left < f.columns; left += wide)
        {
            int right = std::min(f.columns, left + wide);
            int bottom = std::min(f.rows, top + tall);
            MarchKernel<<<dim3((right - left + 7) / 8, (bottom - top + 7) / 8), dim3(8, 8)>>>(f, scope, level, left, top, right, bottom,
                picture.colors.data, picture.reaches.data, picture.steps.data, picture.hits.data, picture.calls.data);
            if (wide < f.columns || tall < f.rows) Check(cudaDeviceSynchronize(), "march piece");
        }
    Check(cudaDeviceSynchronize(), "march");
    return Now() - start;
}

// Makes the lists of one level from its parent's. Returns the milliseconds.
static double Cull(const Frame& f, const Solid* solids, Level parent, int tile, Store<unsigned char>& flags, Lists& made)
{
    double start = Now();
    int across = (f.columns + tile - 1) / tile;
    int down = (f.rows + tile - 1) / tile;
    int tiles = across * down;
    size_t total = (size_t)tiles * parent.stride;
    made.lists.card = made.counts.card = flags.card = onCard;
    flags.Ensure(std::max<size_t>(total, 1));
    made.counts.Ensure(tiles);
    std::vector<int> counts;
    if (onCard)
    {
        if (total > 0) FlagKernel<<<(unsigned)((total + 255) / 256), 256>>>(f, solids, parent, tile, across, total, flags.data);
        CountKernel<<<(tiles + 63) / 64, 64>>>(flags.data, parent.stride, tiles, made.counts.data);
        counts = made.counts.ToHost(tiles);
    }
    else
    {
        #pragma omp parallel for schedule(dynamic, 1)
        for (int t = 0; t < tiles; t++)
        {
            for (int k = 0; k < parent.stride; k++)
            {
                size_t g = (size_t)t * parent.stride + k;
                flags.data[g] = FlagAt(f, solids, parent, tile, across, g);
            }
            made.counts.data[t] = CountAt(flags.data, parent.stride, t);
        }
        counts.assign(made.counts.data, made.counts.data + tiles);
    }
    int stride = std::max(1, *std::max_element(counts.begin(), counts.end()));
    made.lists.Ensure((size_t)tiles * stride);
    if (onCard)
    {
        FillKernel<<<(tiles + 63) / 64, 64>>>(flags.data, parent, tile, across, stride, tiles, made.lists.data);
        Check(cudaDeviceSynchronize(), "cull");
    }
    else
    {
        #pragma omp parallel for schedule(dynamic, 16)
        for (int t = 0; t < tiles; t++) FillAt(flags.data, parent, tile, across, stride, made.lists.data, t);
    }
    made.level = Level{ tile, across, down, stride, made.lists.data, made.counts.data };
    return Now() - start;
}

// Makes the lists of the grid's cells: scope.cells, cellCounts and cellStride. Returns the milliseconds.
static double BuildGrid(Scope& scope, Store<float>& uppers, Store<int>& counts, Store<int>& lists)
{
    double start = Now();
    int cells = scope.along[0] * scope.along[1] * scope.along[2];
    uppers.card = counts.card = lists.card = onCard;
    uppers.Ensure(cells);
    counts.Ensure(cells);
    scope.cells = nullptr;
    // A cell asks every solid, so a piece is as many cells as two thousand million questions allow.
    int piece = (int)std::max(4096.0, 2e9 / std::max(1, scope.count));
    if (onCard)
        for (int first = 0; first < cells; first += piece)
        {
            GridCountKernel<<<(std::min(piece, cells - first) + 63) / 64, 64>>>(scope, first, std::min(cells, first + piece), uppers.data, counts.data);
            if (piece < cells) Check(cudaDeviceSynchronize(), "grid piece");
        }
    else
    {
        #pragma omp parallel for schedule(dynamic, 16)
        for (int c = 0; c < cells; c++) counts.data[c] = GridCountAt(scope, c, uppers.data[c]);
    }
    std::vector<int> host = counts.ToHost(cells);
    int stride = std::max(1, *std::max_element(host.begin(), host.end()));
    lists.Ensure((size_t)cells * stride);
    if (onCard)
    {
        for (int first = 0; first < cells; first += piece)
        {
            GridFillKernel<<<(std::min(piece, cells - first) + 63) / 64, 64>>>(scope, first, std::min(cells, first + piece), uppers.data, stride, lists.data);
            if (piece < cells) Check(cudaDeviceSynchronize(), "grid piece");
        }
        Check(cudaDeviceSynchronize(), "grid");
    }
    else
    {
        #pragma omp parallel for schedule(dynamic, 16)
        for (int c = 0; c < cells; c++) GridFillAt(scope, c, uppers.data[c], stride, lists.data);
    }
    scope.cells = lists.data;
    scope.cellCounts = counts.data;
    scope.cellStride = stride;
    return Now() - start;
}

// A sequence that fills the unit interval evenly, for any count.
static float Halton(int i, int base)
{
    float f = 1.0f, r = 0.0f;
    for (i++; i > 0; i /= base) { f /= base; r += f * (i % base); }
    return r;
}

static uint32_t randomState = 12345;
static float Random() { randomState = randomState * 1664525u + 1013904223u; return (randomState >> 8) / 16777216.0f; }
static float Bell() { return (Random() + Random() + Random() + Random() - 2.0f) * 1.7320508f; }

// Solids in a slab 16 by 2.8 by 16 above the floor. Their size follows from the count, so that they fill about the
// same share of the slab. Spread places them evenly. Clustered gathers them into a few clouds, eight times as dense.
// The solids are balls, boxes and rings in turn, or with `beams` all long thin boxes, which a ball fits badly.
static std::vector<Solid> MakeScene(int count, bool clustered, bool beams)
{
    const float volume = 16.0f * 2.8f * 16.0f;
    float radius = 0.35f * cbrtf(volume / count);
    int clusters = std::max(1, (int)ceilf(sqrtf((float)count) / 2.0f));
    float cloud = 0.5f * cbrtf(((float)count / clusters) * volume / count / 8.0f);
    std::vector<Solid> solids(count);
    for (int i = 0; i < count; i++)
    {
        float3 middle;
        if (clustered)
        {
            int c = i % clusters;
            middle = make_float3(-8.0f + 16.0f * Halton(c, 2) + cloud * Bell(), 0.2f + 2.8f * Halton(c, 3) + cloud * Bell(),
                -8.0f + 16.0f * Halton(c, 5) + cloud * Bell());
            middle.y = fabsf(middle.y);
        }
        else middle = make_float3(-8.0f + 16.0f * Halton(i, 2), 0.2f + 2.8f * Halton(i, 3), -8.0f + 16.0f * Halton(i, 5));
        Solid& s = solids[i];
        s.Middle = middle;
        s.Kind = beams ? 1 : i % 3;
        s.Rounding = 0.0f;
        if (beams)
        {
            float thin = radius * 0.15f;
            int axis = i % 3;
            s.Size = make_float3(axis == 0 ? radius * 3.0f : thin, axis == 1 ? radius * 3.0f : thin, axis == 2 ? radius * 3.0f : thin);
            s.Rounding = 0.2f * thin;
            continue;
        }
        if (s.Kind == 0) s.Size = make_float3(radius * (0.7f + 0.3f * Random()), 0.0f, 0.0f);
        else if (s.Kind == 1)
        {
            s.Size = make_float3(radius * (0.5f + 0.5f * Random()), radius * (0.5f + 0.5f * Random()), radius * (0.5f + 0.5f * Random()));
            s.Rounding = 0.15f * radius;
        }
        else s.Size = make_float3(radius * 0.8f, radius * 0.25f, 0.0f);
    }
    return solids;
}

static void WritePicture(const std::string& path, const std::vector<uint32_t>& colors, int columns, int rows)
{
    FILE* file = fopen(path.c_str(), "wb");
    if (!file) { fprintf(stderr, "cannot write %s\n", path.c_str()); return; }
    fprintf(file, "P6\n%d %d\n255\n", columns, rows);
    for (uint32_t c : colors) { unsigned char rgb[3] = { (unsigned char)c, (unsigned char)(c >> 8), (unsigned char)(c >> 16) }; fwrite(rgb, 1, 3, file); }
    fclose(file);
}

static double Median(std::vector<double> xs)
{
    std::sort(xs.begin(), xs.end());
    return xs.empty() ? 0.0 : xs[xs.size() / 2];
}

static double Least(const std::vector<double>& xs) { return xs.empty() ? 0.0 : *std::min_element(xs.begin(), xs.end()); }

// How many pixels differ by more than `allowed` of 255 in a channel.
static size_t Differing(const std::vector<uint32_t>& a, const std::vector<uint32_t>& b, int allowed, int* worst = nullptr)
{
    size_t differing = 0;
    for (size_t i = 0; i < a.size(); i++)
    {
        int most = 0;
        for (int shift = 0; shift < 24; shift += 8)
            most = std::max(most, abs((int)((a[i] >> shift) & 255) - (int)((b[i] >> shift) & 255)));
        if (worst) *worst = std::max(*worst, most);
        differing += most > allowed;
    }
    return differing;
}

template <typename T> static void Upload(Store<T>& store, const std::vector<T>& host)
{
    store.card = onCard;
    store.Ensure(host.size());
    if (onCard) Check(cudaMemcpy(store.data, host.data(), host.size() * sizeof(T), cudaMemcpyHostToDevice), "upload");
    else memcpy(store.data, host.data(), host.size() * sizeof(T));
}

static double Mean(const std::vector<int>& xs)
{
    double sum = 0.0;
    for (int x : xs) sum += x;
    return xs.empty() ? 0.0 : sum / xs.size();
}

// Asks the interval siblings directly: for random solids and boxes, is the distance from points of the box inside
// the interval? And for random tiles and depths, are the points of the rays inside the box? Prints how many are not.
static int TestSiblings(const Frame& f)
{
    const float allowed = 0.0f;
    size_t distances = 0, outside = 0, points = 0, astray = 0;
    for (int i = 0; i < 200000; i++)
    {
        Solid solid;
        solid.Middle = make_float3(4.0f * Bell(), 4.0f * Bell(), 4.0f * Bell());
        solid.Kind = i % 3;
        float size = 0.05f + 2.0f * Random();
        solid.Size = solid.Kind == 2 ? make_float3(size, size * 0.3f * Random(), 0.0f)
            : make_float3(size * (0.1f + Random()), size * (0.1f + Random()), size * (0.1f + Random()));
        solid.Rounding = solid.Kind == 1 ? 0.5f * Random() * Min(Min(solid.Size.x, solid.Size.y), solid.Size.z) : 0.0f;
        // Boxes of every size, near the solid and through it.
        float3 middle = solid.Middle + make_float3(3.0f * Bell(), 3.0f * Bell(), 3.0f * Bell());
        float wide = powf(10.0f, -3.0f + 3.5f * Random());
        float3 half = make_float3(wide * Random(), wide * Random(), wide * Random());
        Vector3DEnclosure box = Vector3DEnclosure{ NumberEnclosure{ middle.x - half.x, middle.x + half.x }, NumberEnclosure{ middle.y - half.y, middle.y + half.y },
            NumberEnclosure{ middle.z - half.z, middle.z + half.z } };
        NumberEnclosure over = DistanceOver(solid, box);
        for (int k = 0; k < 16; k++)
        {
            // Corners and faces as well as the inside: an end of the interval is often reached there.
            auto pick = [&](NumberEnclosure a) { float r = Random(); return r < 0.25f ? a.Low : r < 0.5f ? a.High : a.Low + (a.High - a.Low) * Random(); };
            float distance = Distance(solid, make_float3(pick(box.X), pick(box.Y), pick(box.Z)));
            distances++;
            outside += distance < over.Low - allowed || distance > over.High + allowed;
        }
        NumberEnclosure x = NumberEnclosure{ -1.0f + 2.0f * Random(), 0.0f }, y = NumberEnclosure{ -1.0f + 2.0f * Random(), 0.0f }, depth = NumberEnclosure{ 40.0f * Random(), 0.0f };
        x.High = x.Low + 0.2f * Random(); y.High = y.Low + 0.2f * Random(); depth.High = depth.Low + 5.0f * Random();
        Vector3DEnclosure slice = PointsAlong(f.view, x, y, depth);
        for (int k = 0; k < 16; k++)
        {
            auto pick = [&](NumberEnclosure a) { float r = Random(); return r < 0.25f ? a.Low : r < 0.5f ? a.High : a.Low + (a.High - a.Low) * Random(); };
            float3 p = f.view.Eye + (f.view.Ahead + f.view.Across * pick(x) + f.view.Upward * pick(y)) * pick(depth);
            points++;
            astray += p.x < slice.X.Low - allowed || p.x > slice.X.High + allowed || p.y < slice.Y.Low - allowed || p.y > slice.Y.High + allowed
                || p.z < slice.Z.Low - allowed || p.z > slice.Z.High + allowed;
        }
    }
    printf("{\"distances\": %zu, \"outside_their_interval\": %zu, \"ray_points\": %zu, \"outside_their_box\": %zu}\n", distances, outside, points, astray);
    return outside + astray == 0 ? 0 : 1;
}

// Windows' own header is left out because it defines `near` and `far`.
extern "C" __declspec(dllimport) void* __stdcall GetCurrentProcess();
extern "C" __declspec(dllimport) int __stdcall SetPriorityClass(void*, unsigned long);

int main(int argc, char** argv)
{
    int count = 100, columns = 1920, rows = 1080, repeats = 5, threads = 0, cellsAlong = 64;
    bool clustered = false, plain = true, balls = false, floorToo = false, grid = false, shadows = false, beams = false, test = false;
    float split = 2.0f;
    std::vector<int> tiles = { 128, 32, 8 };
    std::string pictures;
    for (int i = 1; i < argc; i++)
    {
        std::string a = argv[i];
        auto value = [&](const char* name) { size_t n = strlen(name); return a.compare(0, n, name) == 0 ? a.c_str() + n : nullptr; };
        if (auto v = value("--solids=")) count = atoi(v);
        else if (auto v = value("--columns=")) columns = atoi(v);
        else if (auto v = value("--rows=")) rows = atoi(v);
        else if (auto v = value("--repeats=")) repeats = atoi(v);
        else if (auto v = value("--threads=")) threads = atoi(v);
        else if (auto v = value("--split=")) split = (float)atof(v);
        else if (auto v = value("--grid=")) cellsAlong = atoi(v);
        else if (auto v = value("--layout=")) clustered = std::string(v) == "clustered";
        else if (auto v = value("--target=")) onCard = std::string(v) != "cpu";
        else if (auto v = value("--cull=")) grid = std::string(v) == "grid";
        else if (auto v = value("--shape=")) beams = std::string(v) == "beams";
        else if (auto v = value("--pictures=")) pictures = v;
        else if (a == "--no-plain") plain = false;
        else if (a == "--bound=ball") balls = true;
        else if (a == "--floor") floorToo = true;
        else if (a == "--shadows") shadows = true;
        else if (a == "--test") test = true;
        else if (auto v = value("--tiles="))
        {
            tiles.clear();
            for (const char* p = v; *p; ) { tiles.push_back(atoi(p)); while (*p && *p != ',') p++; if (*p) p++; }
        }
        else { fprintf(stderr, "unknown argument %s\n", a.c_str()); return 2; }
    }
    // A tile finds its parent from its own corner, so each side must divide the one before.
    bool nested = !tiles.empty();
    for (size_t l = 0; l < tiles.size(); l++) nested = nested && tiles[l] > 0 && (l == 0 || tiles[l - 1] % tiles[l] == 0);
    if (!nested) { fprintf(stderr, "--tiles needs sides above zero, each dividing the one before\n"); return 2; }
    if (shadows && !grid) { fprintf(stderr, "--shadows needs --cull=grid: a shadow ray leaves the tile that its pixel is in\n"); return 2; }
    if (balls && grid) { fprintf(stderr, "--bound=ball is for tiles\n"); return 2; }
    if (threads > 0) omp_set_num_threads(threads);
    // Above the other programs of the machine, so that their work does not show up in the times.
    SetPriorityClass(GetCurrentProcess(), 0x80);

    Frame f;
    float3 eye = make_float3(0.0f, 7.0f, -17.0f);
    float3 ahead = Normalize(make_float3(0.0f, 0.8f, 0.0f) - eye);
    float3 right = Normalize(CrossOf(make_float3(0.0f, 1.0f, 0.0f), ahead));
    float3 up = CrossOf(ahead, right);
    f.view = View{ eye, ahead, right * (0.42f * columns / rows), up * 0.42f };
    f.columns = columns;
    f.rows = rows;
    f.sun = Normalize(make_float3(0.5f, 0.8f, -0.35f));
    f.farEnd = 40.0f;
    f.touching = 0.0006f;
    f.mostSteps = 180;
    // A sample for the normal is up to the square root of 3 reaches from the surface point. A culled solid must be
    // farther from the sample than the surface is, so twice that, and a little for rounding.
    f.slack = 2.0f * 1.7320508f * NORMAL_REACH + 0.0005f;
    f.split = split;
    f.shortest = 0.02f;
    f.widest = Max(LengthOf(f.view.Across), LengthOf(f.view.Upward));
    f.pace = 1.0f;
    f.shadows = shadows;

    if (test) return TestSiblings(f);

    std::vector<Solid> scene = MakeScene(count, clustered, beams);
    Store<Solid> solids;
    Upload(solids, scene);
    Scope all = {};
    all.solids = solids.data;
    all.count = count;

    // What the tiles ask their question of: the solids themselves, or the ball around each, as a renderer without
    // interval siblings would.
    Store<Solid> bounds;
    const Solid* asked = solids.data;
    std::vector<float> reach(count);
    for (int i = 0; i < count; i++)
        reach[i] = scene[i].Kind == 0 ? scene[i].Size.x : scene[i].Kind == 1 ? LengthOf(scene[i].Size) : scene[i].Size.x + scene[i].Size.y;
    if (balls)
    {
        std::vector<Solid> around = scene;
        for (int i = 0; i < count; i++) { around[i].Kind = 0; around[i].Size = make_float3(reach[i], 0.0f, 0.0f); }
        Upload(bounds, around);
        asked = bounds.data;
    }

    // The box around the scene, cut into cubes. `boxed` has the box and no cells.
    Scope boxed = all;
    boxed.bounded = 1;
    boxed.pad = 0.05f;
    boxed.low = make_float3(1e30f, 1e30f, 1e30f);
    float3 top = make_float3(-1e30f, -1e30f, -1e30f);
    for (int i = 0; i < count; i++)
    {
        boxed.low = LowerOf(boxed.low, scene[i].Middle - make_float3(reach[i], reach[i], reach[i]));
        top = UpperOf(top, scene[i].Middle + make_float3(reach[i], reach[i], reach[i]));
    }
    boxed.low = boxed.low - make_float3(boxed.pad, boxed.pad, boxed.pad);
    top = top + make_float3(boxed.pad, boxed.pad, boxed.pad);
    boxed.cell = MaxComponent(top - boxed.low) / cellsAlong;
    boxed.along[0] = (int)ceilf((top.x - boxed.low.x) / boxed.cell);
    boxed.along[1] = (int)ceilf((top.y - boxed.low.y) / boxed.cell);
    boxed.along[2] = (int)ceilf((top.z - boxed.low.z) / boxed.cell);
    boxed.high = boxed.low + make_float3(boxed.along[0] * boxed.cell, boxed.along[1] * boxed.cell, boxed.along[2] * boxed.cell);
    Scope gridded = boxed;

    size_t pixels = (size_t)columns * rows;
    Picture culledPicture, plainPicture;
    culledPicture.Ensure(onCard, pixels);
    plainPicture.Ensure(onCard, pixels);
    const Level none = Level{ 1, 1, 1, 0, nullptr, nullptr };
    Level whole = Level{ columns > rows ? columns : rows, 1, 1, count, nullptr, nullptr };
    whole.tile = ((whole.tile + tiles[0] - 1) / tiles[0]) * tiles[0];
    // A guess of the distance calls for a pixel and a solid, for March's pieces: a little above what the runs
    // measured, which a shadow ray about doubles.
    double rays = shadows ? 40.0 : 20.0;

    // The first turn is not timed: it loads the kernels and grows the memory.
    std::vector<Lists> levels(tiles.size());
    Store<unsigned char> flags;
    Store<float> uppers;
    Store<int> cellCounts, cellLists;
    std::vector<std::vector<double>> cullTimes(grid ? 1 : tiles.size());
    std::vector<double> cullTotals, marchTimes, totalTimes;
    double meanCount = 0.0;
    for (int turn = 0; turn <= repeats; turn++)
    {
        double total = 0.0;
        if (grid)
        {
            total = BuildGrid(gridded, uppers, cellCounts, cellLists);
            if (turn > 0) cullTimes[0].push_back(total);
            if (turn == 0) meanCount = Mean(cellCounts.ToHost((size_t)gridded.along[0] * gridded.along[1] * gridded.along[2]));
        }
        else
        {
            for (size_t l = 0; l < tiles.size(); l++)
            {
                double ms = Cull(f, asked, l == 0 ? whole : levels[l - 1].level, tiles[l], flags, levels[l]);
                if (turn > 0) cullTimes[l].push_back(ms);
                total += ms;
            }
            const Level& last = levels.back().level;
            if (turn == 0) meanCount = Mean(levels.back().counts.ToHost((size_t)last.across * last.down));
        }
        double ms = March(f, grid ? gridded : all, grid ? none : levels.back().level, rays * (meanCount + 1.0), culledPicture);
        if (turn > 0) { cullTotals.push_back(total); marchTimes.push_back(ms); totalTimes.push_back(total + ms); }
    }

    std::vector<uint32_t> culledColors = culledPicture.colors.ToHost(pixels);
    std::vector<float> culledReaches = culledPicture.reaches.ToHost(pixels);
    double culledCalls = Mean(culledPicture.calls.ToHost(pixels)), culledSteps = Mean(culledPicture.steps.ToHost(pixels));

    // Times are the least of the repeats, which is the run that other programs disturbed least. The medians follow.
    printf("{\"target\": \"%s\", \"solids\": %d, \"layout\": \"%s\", \"shape\": \"%s\", \"columns\": %d, \"rows\": %d, \"threads\": %d",
        onCard ? "gpu" : "cpu", count, clustered ? "clustered" : "spread", beams ? "beams" : "mixed", columns, rows, onCard ? 0 : omp_get_max_threads());
    printf(", \"cull\": \"%s\", \"bound\": \"%s\", \"shadows\": %s, \"repeats\": %d", grid ? "grid" : "tiles", balls ? "ball" : "sibling",
        shadows ? "true" : "false", repeats);
    std::vector<int> lastCounts, lastLists;
    Level last = none;
    if (grid)
    {
        int cells = gridded.along[0] * gridded.along[1] * gridded.along[2];
        lastCounts = cellCounts.ToHost(cells);
        printf(", \"grid\": [%d, %d, %d], \"mean_list\": [%.2f], \"longest_list\": %d", gridded.along[0], gridded.along[1], gridded.along[2],
            Mean(lastCounts), gridded.cellStride);
    }
    else
    {
        last = levels.back().level;
        printf(", \"split\": %g, \"tiles\": [", split);
        for (size_t l = 0; l < tiles.size(); l++) printf("%s%d", l ? ", " : "", tiles[l]);
        printf("], \"mean_list\": [");
        for (size_t l = 0; l < tiles.size(); l++)
        {
            const Level& level = levels[l].level;
            lastCounts = levels[l].counts.ToHost((size_t)level.across * level.down);
            printf("%s%.2f", l ? ", " : "", Mean(lastCounts));
        }
        int empty = 0;
        for (int c : lastCounts) empty += c == 0;
        printf("], \"longest_list\": %d, \"empty_tiles\": %.4f", last.stride, (double)empty / lastCounts.size());
        lastLists = levels.back().lists.ToHost((size_t)last.across * last.down * last.stride);
    }
    printf(", \"cull_parts_ms\": [");
    for (size_t l = 0; l < cullTimes.size(); l++) printf("%s%.3f", l ? ", " : "", Least(cullTimes[l]));
    printf("], \"cull_ms\": %.3f, \"march_ms\": %.3f, \"culled_ms\": %.3f, \"cull_median_ms\": %.3f, \"march_median_ms\": %.3f, \"culled_median_ms\": %.3f",
        Least(cullTotals), Least(marchTimes), Least(totalTimes), Median(cullTotals), Median(marchTimes), Median(totalTimes));
    printf(", \"culled_steps\": %.2f, \"culled_calls\": %.2f", culledSteps, culledCalls);

    if (plain)
    {
        // The whole list for every pixel. A slow frame is timed once.
        std::vector<double> times;
        double guess = rays * (count + 1.0);
        double first = March(f, all, none, guess, plainPicture);
        if (first > 5000.0) times.push_back(first);
        else for (int turn = 0; turn < repeats; turn++) times.push_back(March(f, all, none, guess, plainPicture));
        std::vector<uint32_t> plainColors = plainPicture.colors.ToHost(pixels);
        std::vector<float> plainReaches = plainPicture.reaches.ToHost(pixels);
        std::vector<int> plainHits = plainPicture.hits.ToHost(pixels);
        // A ray that hits in one picture and misses in the other is counted apart from a pixel that only differs.
        size_t otherSurface = 0;
        for (size_t i = 0; i < pixels; i++) otherSurface += (culledReaches[i] < f.farEnd) != (plainReaches[i] < f.farEnd);
        int worst = 0;
        size_t differing = Differing(culledColors, plainColors, 2, &worst);
        printf(", \"plain_ms\": %.3f, \"plain_median_ms\": %.3f, \"plain_repeats\": %d, \"plain_steps\": %.2f, \"plain_calls\": %.2f",
            Least(times), Median(times), (int)times.size(), Mean(plainPicture.steps.ToHost(pixels)), Mean(plainPicture.calls.ToHost(pixels)));
        printf(", \"speedup\": %.2f, \"speedup_march_only\": %.2f, \"differing_pixels\": %zu, \"worst_channel\": %d, \"hit_or_miss_pixels\": %zu",
            Least(times) / Least(totalTimes), Least(times) / Least(marchTimes), differing, worst, otherSurface);
        if (!grid)
        {
            // The audit: the solid that the whole scene's ray hit must be in the list of the pixel's tile. One that is
            // missing was culled by mistake.
            size_t culledByMistake = 0;
            for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                {
                    int hit = plainHits[(size_t)row * columns + column];
                    if (hit < 0) continue;
                    int t = (row / last.tile) * last.across + column / last.tile;
                    const int* list = lastLists.data() + (size_t)t * last.stride;
                    culledByMistake += std::find(list, list + lastCounts[t], hit) == list + lastCounts[t];
                }
            printf(", \"culled_by_mistake\": %zu", culledByMistake);
        }
        else
        {
            // The whole list inside the scene's box, and the same steps outside it as the grid's rays take. The grid's
            // lists give the same distance at every point, so every pixel must be the same to the last bit.
            std::vector<double> boxedTimes;
            double firstBoxed = March(f, boxed, none, guess, plainPicture);
            if (firstBoxed > 5000.0) boxedTimes.push_back(firstBoxed);
            else for (int turn = 0; turn < repeats; turn++) boxedTimes.push_back(March(f, boxed, none, guess, plainPicture));
            std::vector<uint32_t> boxedColors = plainPicture.colors.ToHost(pixels);
            std::vector<float> boxedReaches = plainPicture.reaches.ToHost(pixels);
            size_t unequalColors = 0, unequalReaches = 0;
            for (size_t i = 0; i < pixels; i++)
            {
                unequalColors += boxedColors[i] != culledColors[i];
                unequalReaches += memcmp(&boxedReaches[i], &culledReaches[i], sizeof(float)) != 0;
            }
            printf(", \"boxed_ms\": %.3f, \"boxed_calls\": %.2f, \"speedup_over_boxed\": %.2f, \"unequal_colors\": %zu, \"unequal_reaches\": %zu",
                Least(boxedTimes), Mean(plainPicture.calls.ToHost(pixels)), Least(boxedTimes) / Least(totalTimes), unequalColors, unequalReaches);
        }
        if (floorToo)
        {
            // How much the whole scene's picture changes when its rays step nine tenths as far: what any change of
            // the steps costs, with no culling at all.
            Frame shorter = f;
            shorter.pace = 0.9f;
            March(shorter, all, none, guess, plainPicture);
            printf(", \"floor_differing_pixels\": %zu", Differing(plainPicture.colors.ToHost(pixels), plainColors, 2));
        }
        if (!pictures.empty()) WritePicture(pictures + "-plain.ppm", plainColors, columns, rows);
    }
    printf("}\n");

    if (!pictures.empty())
    {
        WritePicture(pictures + "-culled.ppm", culledColors, columns, rows);
        if (!grid)
        {
            // How many solids each pixel's tile kept: black for none, white for the longest list.
            std::vector<uint32_t> heat(pixels);
            for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                {
                    int c = lastCounts[(row / last.tile) * last.across + column / last.tile];
                    uint32_t v = c == 0 ? 0 : (uint32_t)(60.0 + 195.0 * c / last.stride);
                    heat[(size_t)row * columns + column] = v | (v << 8) | (v << 16);
                }
            WritePicture(pictures + "-lists.ppm", heat, columns, rows);
        }
    }
    return 0;
}
