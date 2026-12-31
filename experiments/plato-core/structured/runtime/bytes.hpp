#pragma once
#include <algorithm>
#include <cstring>
#include <limits>

inline p_Bytes p_SubBytes(const p_Bytes& bytes, p_Integer start, p_Integer count)
{
    const auto from = std::max<p_Integer>(0, start);
    const auto end = std::min<std::int64_t>(p_Count(bytes), std::int64_t(start) + count);
    return end <= from ? p_Bytes{} : bytes.substr(from, std::size_t(end - from));
}

inline p_Boolean p_LessThanOrEquals(const p_Bytes& a, const p_Bytes& b)
{
    return a.compare(b) <= 0;
}

inline p_Integer p_Hash(const p_Bytes& bytes)
{
    std::uint32_t hash = 2166136261u;
    for (unsigned char b : bytes) hash = (hash ^ b) * 16777619u;
    return p_SignedBits(hash);
}

inline p_Number p_NumberFromBytes(const p_Bytes& bytes)
{
    p_Number value;
    return BootParseNumber(bytes, value) ? value : std::numeric_limits<p_Number>::quiet_NaN();
}

// Publish immutable bytes only after the writer has filled the entire result.
template<class Write> p_Bytes BootWriteBytes(std::uint64_t size, Write write)
{
    if (!size) return {};
    if (size > INT32_MAX) throw std::length_error("Bytes exceeds Integer range");
    const auto count = static_cast<std::size_t>(size);
#ifdef PLATO_BOOT_ARENA
    auto data = boot::Allocator<char>().allocate(count);
    std::uninitialized_default_construct_n(data, count);
    write(data);
    return {data, count};
#else
    p_Bytes result(count, '\0');
    write(result.data());
    return result;
#endif
}

inline p_Bytes p_JoinBytes(const p_Array<p_Bytes>& parts)
{
    std::uint64_t count = 0;
    for (const auto& part : parts) count += part.size();
    return BootWriteBytes(count, [&](char* out) {
        for (const auto& part : parts) {
            if (!part.empty()) std::memcpy(out, part.data(), part.size());
            out += part.size();
        }
    });
}

// Wire format is little endian regardless of host. memcpy also supports
// unaligned views and preserves signed zero and NaN payloads.
static_assert(sizeof(p_Integer) == 4 && sizeof(p_Number) == 8
    && std::numeric_limits<p_Number>::is_iec559);
template<class T> void BootCopyWords(void* destination, const void* source, std::size_t count)
{
    const std::uint16_t one = 1;
    if (*reinterpret_cast<const unsigned char*>(&one)) {
        std::memcpy(destination, source, count * sizeof(T));
        return;
    }
    auto from = static_cast<const char*>(source);
    auto out = static_cast<char*>(destination);
    for (std::size_t i = 0; i < count; ++i, from += sizeof(T))
        out = std::reverse_copy(from, from + sizeof(T), out);
}

template<class T> p_Bytes BootPackBytes(const p_Array<T>& xs)
{
    return BootWriteBytes(std::uint64_t(xs.size()) * sizeof(T), [&](char* out) {
        BootCopyWords<T>(out, &xs.at(0), xs.size());
    });
}

template<class T> p_Array<T> BootUnpackBytes(const p_Bytes& bytes)
{
    p_Array<T> result(bytes.size() / sizeof(T));
    if (!result.empty()) BootCopyWords<T>(&result.at(0), bytes.data(), result.size());
    return result;
}

inline p_Bytes p_Int32sToBytes(const p_Array<p_Integer>& xs) { return BootPackBytes(xs); }
inline p_Bytes p_Float64sToBytes(const p_Array<p_Number>& xs) { return BootPackBytes(xs); }
inline p_Array<p_Integer> p_BytesToInt32s(const p_Bytes& b) { return BootUnpackBytes<p_Integer>(b); }
inline p_Array<p_Number> p_BytesToFloat64s(const p_Bytes& b) { return BootUnpackBytes<p_Number>(b); }
