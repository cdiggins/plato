#pragma once
#include "contract.cuh"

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

__global__ void scan(Device d) {
    if (d.result->error) return;
    Cursor input{d.bytes, d.length};
    if (!input.marker("ISO-10303-21") || !input.marker("HEADER"))
        return fail(d, Syntax);
    if (!input.field("FILE_DESCRIPTION") || !input.field("FILE_NAME") ||
        !input.field("FILE_SCHEMA")) return fail(d, Syntax);
    if (!input.marker("ENDSEC") || !input.marker("DATA"))
        return fail(d, Syntax);
    int count = 0;
    while (input.skipTrivia() && input.pos < input.size && input.text[input.pos] == '#') {
        if (count >= d.capacity) return fail(d, Capacity);
        int begin = input.pos;
        if (!input.record()) return fail(d, Syntax);
        d.spans[count++] = {begin, input.pos - 1};
    }
    if (!input.marker("ENDSEC") || !input.marker("END-ISO-10303-21") ||
        !input.skipTrivia() || input.pos != input.size)
        return fail(d, Syntax);
    d.result->records = count;
}

} // namespace scan_detail

inline void launchScan(Device d) {
    scan_detail::scan<<<1, 1>>>(d);
}
} // namespace step
