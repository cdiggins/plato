#pragma once
#include "decode.cuh"
#include "edges.cuh"
#include "trim.cuh"
#include "assembly.cuh"

namespace step::weld {
// The assembly pass writes an instance tag per triangle. Vertices may share
// indices within an occurrence, never between different placed parts.
__device__ inline unsigned mix(double value) {
    auto bits = __double_as_longlong(value == 0 ? 0.0 : value);
    unsigned h = unsigned(bits) ^ unsigned(bits >> 32);
    h ^= h >> 16;
    h *= 0x7feb352dU;
    return h ^ (h >> 15);
}

__global__ void assign(Device d, int* table, int* mapping, double3* output) {
    int i = blockIdx.x*blockDim.x+threadIdx.x;
    if (i >= 3*d.result->triangles || atomicAdd(&d.result->error,0)) return;
    auto v = d.positions[i];
    int tag = d.indices[i/3].x;
    unsigned key = mix(v.x)*31u + mix(v.y)*97u + mix(v.z) + unsigned(tag)*7919u;
    unsigned slot = key % (2*d.meshCapacity);
    for (int attempt=0; attempt<1024; ++attempt) {
        int other = atomicCAS(table+slot,0,i+1)-1;
        if (other<0) {
            int vi = atomicAdd(&d.result->vertices,1);
            output[vi] = v;
            mapping[i] = vi;
            return;
        }
        auto w = d.positions[other];
        if (tag==d.indices[other/3].x && v.x==w.x && v.y==w.y && v.z==w.z) {
            // Resolve after the owning thread has stored the compact index.
            mapping[i] = -1-other;
            return;
        }
        if (++slot == 2*d.meshCapacity) slot=0;
    }
    fail(d,Capacity);
}

__global__ void finish(Device d, const int* mapping) {
    int i = blockIdx.x*blockDim.x+threadIdx.x;
    if (i >= d.result->triangles || atomicAdd(&d.result->error,0)) return;
    int v[3];
    for (int k=0;k<3;++k) {
        int entry = mapping[3*i+k];
        v[k] = entry<0 ? mapping[-entry-1] : entry;
    }
    if (v[0]==v[1] || v[1]==v[2] || v[2]==v[0]) return fail(d,Geometry);
    d.indices[i] = {v[0],v[1],v[2]};
}
}
