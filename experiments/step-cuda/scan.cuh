#pragma once
#include "contract.cuh"
#include <cub/block/block_scan.cuh>

namespace step {
namespace scan_detail {

// A single device cursor keeps record boundaries exact across lines and strings.
struct Cursor {
    const char* text;
    int size;
    int pos = 0;

    __device__ bool skipTrivia() {
        while (pos < size) {
            char c = text[pos];
            if (c == ' ' || c == '\n' || c == '\r' || c == '\t') {
                ++pos;
                continue;
            }
            if (c != '/' || pos + 1 >= size || text[pos + 1] != '*') break;
            pos += 2;
            while (pos < size && pos + 1 < size &&
                   !(text[pos] == '*' && text[pos + 1] == '/')) ++pos;
            if (pos == size || pos + 1 >= size) return false;
            pos += 2;
        }
        return true;
    }

    __device__ bool keyword(const char* word) {
        if (!skipTrivia()) return false;
        while (*word)
            if (pos == size || text[pos++] != *word++) return false;
        return skipTrivia() && pos < size;
    }

    __device__ bool marker(const char* word) {
        return keyword(word) && text[pos++] == ';';
    }

    __device__ bool quoted(char delimiter) {
        while (pos < size) {
            if (text[pos++] != delimiter) continue;
            if (delimiter != '\'' || pos == size || text[pos] != '\'') return true;
            ++pos; // Embedded apostrophe encoded as two apostrophes.
        }
        return false;
    }

    __device__ bool record() {
        int depth = 0;
        while (skipTrivia() && pos < size) {
            char c = text[pos++];
            if (c == ';') return depth == 0;
            if (c == '(') ++depth;
            if (c == ')' && --depth < 0) return false;
            if ((c == '\'' || c == '"') && !quoted(c)) return false;
        }
        return false;
    }

    __device__ bool field(const char* name) {
        return keyword(name) && text[pos] == '(' && record();
    }
};

__device__ inline bool header(Cursor& input) {
    return input.marker("ISO-10303-21") && input.marker("HEADER") &&
           input.field("FILE_DESCRIPTION") && input.field("FILE_NAME") &&
           input.field("FILE_SCHEMA") && input.marker("ENDSEC") && input.marker("DATA");
}

__device__ inline bool footer(Cursor& input) {
    return input.marker("ENDSEC") && input.marker("END-ISO-10303-21") &&
           input.skipTrivia() && input.pos == input.size;
}

__global__ void serial(Device d) {
    if (d.result->error) return;
    Cursor input{d.bytes, d.length};
    if (!header(input)) return fail(d, Syntax);
    int count = 0;
    while (input.skipTrivia() && input.pos < input.size && input.text[input.pos] == '#') {
        if (count >= d.capacity) return fail(d, Capacity);
        int begin = input.pos;
        if (!input.record()) return fail(d, Syntax);
        d.spans[count++] = {begin, input.pos - 1};
    }
    if (!footer(input)) return fail(d, Syntax);
    d.result->records = count;
}

// The incoming state of each tile is unknown until we prefix-compose the
// transitions. Open and Close consume the second byte of a comment delimiter
// even when that byte belongs to the next tile. Adjacent apostrophes toggle
// twice, so an escaped quote keeps the lexer inside the same string.
enum State { Text, String, Binary, Comment, Open, Close, States };
constexpr int Bytes = 32;
constexpr int Threads = 128;
constexpr int HeaderEnds = 7;
constexpr int FooterEnds = 2;

__device__ inline int advance(int state, char c, char next) {
    switch (state) {
        case String: return c == '\'' ? Text : String;
        case Binary: return c == '"' ? Text : Binary;
        case Comment: return c == '*' && next == '/' ? Close : Comment;
        case Open: return Comment;
        case Close: return Text;
        default:
            if (c == '\'') return String;
            if (c == '"') return Binary;
            return c == '/' && next == '*' ? Open : Text;
    }
}

// Each entry packs a delimiter count above three bits of outgoing state.
// The host's 64 MiB file limit leaves ample space for the sum of counts.
struct Transition {
    int value[States];
};
__device__ inline Transition identity() {
    return {{Text, String, Binary, Comment, Open, Close}};
}

struct Compose {
    __device__ Transition operator()(Transition a, Transition b) const {
        Transition out;
        #pragma unroll
        for (int s = 0; s < States; ++s)
            out.value[s] = (a.value[s] & ~7) + b.value[a.value[s] & 7];
        return out;
    }
};

using Scan = cub::BlockScan<Transition, Threads>;
static_assert(2 * sizeof(Transition) * (128 / Bytes) <= 64 * sizeof(int));

// Scan within each block. Keep a local prefix per tile and one aggregate
// per block in the caller's scratch buffer.
__global__ void summarize(Device d, Transition* local, Transition* totals) {
    __shared__ typename Scan::TempStorage work;
    int i = blockIdx.x * Threads + threadIdx.x;
    int start = i * Bytes;
    int end = min(start + Bytes, d.length);
    Transition tile = identity();
    for (int p = start; p < end; ++p) {
        char c = d.bytes[p];
        char next = p + 1 < d.length ? d.bytes[p + 1] : 0;
        #pragma unroll
        for (int s = 0; s < States; ++s) {
            int v = tile.value[s];
            int state = v & 7;
            int increment = state == Text && c == ';' ? 8 : 0;
            tile.value[s] = (v & ~7) + increment + advance(state, c, next);
        }
    }
    Transition prefix, total;
    Scan(work).ExclusiveScan(tile, prefix, identity(), Compose{}, total);
    if (start < d.length) local[i] = prefix;
    if (threadIdx.x == 0) totals[blockIdx.x] = total;
}

// One block scans the much smaller list of block totals in batches.
__global__ void offsets(Device d, Transition* totals, int blocks) {
    __shared__ typename Scan::TempStorage work;
    Transition carry = identity();
    for (int base = 0; base < blocks; base += Threads) {
        int i = base + threadIdx.x;
        Transition in = i < blocks ? totals[i] : identity();
        Transition prefix, total;
        Scan(work).ExclusiveScan(in, prefix, carry, Compose{}, total);
        if (i < blocks) totals[i] = prefix;
        carry = Compose{}(carry, total);
        __syncthreads();
    }
    if (threadIdx.x != 0) return;
    int finalState = carry.value[Text];
    int count = (finalState >> 3) - HeaderEnds - FooterEnds;
    if ((finalState & 7) != Text || count < 0) return fail(d, Syntax);
    if (count > d.capacity) return fail(d, Capacity);
    d.result->records = count;
}

__global__ void delimiters(Device d, const Transition* local, const Transition* totals) {
    int i = blockIdx.x * Threads + threadIdx.x;
    int start = i * Bytes;
    if (start >= d.length || d.result->error) return;
    int block = totals[blockIdx.x].value[Text];
    int entry = local[i].value[block & 7];
    int state = entry & 7;
    int rank = (block >> 3) + (entry >> 3) - HeaderEnds;
    for (int p = start; p < min(start + Bytes, d.length); ++p) {
        char c = d.bytes[p];
        if (state == Text && c == ';') {
            if (rank >= 0 && rank < d.result->records) d.spans[rank].end = p;
            ++rank;
        }
        state = advance(state, c, p + 1 < d.length ? d.bytes[p + 1] : 0);
    }
}

// Validate each record independently. Bound the cursor to its own interval,
// so malformed input cannot turn validation into a series of suffix scans.
__global__ void validate(Device d) {
    int i = blockIdx.x * Threads + threadIdx.x;
    int count = d.result->records;
    if (i > count || (count == 0 && atomicAdd(&d.result->error, 0))) return;
    Cursor input{d.bytes, i < count ? d.spans[i].end + 1 : d.length};
    if (i == 0) {
        if (!header(input)) return fail(d, Syntax);
    } else {
        input.pos = d.spans[i - 1].end + 1;
    }
    if (i == count) {
        if (!footer(input)) fail(d, Syntax);
        return;
    }
    if (!input.skipTrivia() || input.pos >= input.size || input.text[input.pos] != '#')
        return fail(d, Syntax);
    d.spans[i].begin = input.pos;
    if (!input.record() || input.pos != input.size) fail(d, Syntax);
}

} // namespace scan_detail

inline void launchSerialScan(Device d) {
    scan_detail::serial<<<1, 1>>>(d);
}

inline void launchScan(Device d) {
    using namespace scan_detail;
    int tiles = (d.length + Bytes - 1) / Bytes;
    int blocks = (tiles + Threads - 1) / Threads;
    auto* local = reinterpret_cast<Transition*>(d.scanScratch);
    auto* totals = local + tiles;
    summarize<<<blocks, Threads>>>(d, local, totals);
    offsets<<<1, Threads>>>(d, totals, blocks);
    delimiters<<<blocks, Threads>>>(d, local, totals);
    validate<<<d.capacity / Threads + 1, Threads>>>(d);
}
} // namespace step
