#pragma once

// C++17 support for the structured parser. Values own their storage.
#include <cstdint>
#include <stdexcept>
#include <string>
#include <utility>
#include <vector>

using p_Integer = std::int32_t;
using p_Boolean = bool;
using p_Character = char16_t;
using p_String = std::u16string;
using p_Bytes = std::string;
template<class T> using p_Array = std::vector<T>;

// Compute modulo 2^32 and recover the signed result without signed overflow.
inline p_Integer p_SignedBits(std::uint32_t bits)
{
    return bits <= INT32_MAX ? p_Integer(bits) : -1 - p_Integer(UINT32_MAX - bits);
}

inline p_Integer p_AddInt(p_Integer a, p_Integer b)
{
    return p_SignedBits(std::uint32_t(a) + std::uint32_t(b));
}

inline p_Integer p_SubInt(p_Integer a, p_Integer b)
{
    return p_SignedBits(std::uint32_t(a) - std::uint32_t(b));
}

inline p_Boolean p_Between(p_Integer x, p_Integer lower, p_Integer upper)
{
    return lower <= x && x <= upper;
}

inline p_Integer p_ToInteger(p_Character c) { return c; }

template<class Sequence> p_Integer p_Count(const Sequence& xs)
{
    if (xs.size() > INT32_MAX) throw std::length_error("Plato sequence exceeds Integer range");
    return p_Integer(xs.size());
}

inline p_Integer p_At(const p_Bytes& bytes, p_Integer i)
{
    return static_cast<unsigned char>(bytes.at(i));
}

inline p_Character p_At(const p_String& text, p_Integer i) { return text.at(i); }

template<class T> T p_At(const p_Array<T>& xs, p_Integer i) { return xs.at(i); }

// Bytes.Slice calls SubBytes(from, exclusiveTo - from) and clips both ends.
inline p_Bytes p_Slice(const p_Bytes& bytes, p_Integer from, p_Integer exclusiveTo)
{
    auto length = p_SubInt(exclusiveTo, from);
    if (length <= 0 || from >= p_Count(bytes)) return {};
    if (from < 0) {
        length += from;
        if (length <= 0) return {};
        from = 0;
    }
    return bytes.substr(from, length);
}

// Bytes.ToText widens each unsigned byte. The parser checks UTF-8 in Plato.
inline p_String p_ToText(const p_Bytes& bytes)
{
    p_String result;
    result.reserve(bytes.size());
    for (unsigned char value : bytes) result.push_back(value);
    return result;
}

// Builder updates consume the old owner. Returning by value transfers the
// vector through xs = p_Add(xs, item) without copying its existing elements.
template<class T> struct p_List {
    p_Array<T> items;
    p_List() = default;
    p_List(p_List&&) = default;
    p_List& operator=(p_List&&) = default;
};

template<class T> p_Integer p_Count(const p_List<T>& xs) { return p_Count(xs.items); }

template<class T> T p_At(const p_List<T>& xs, p_Integer i) { return p_At(xs.items, i); }

template<class T> p_List<T> p_Add(p_List<T>& xs, T item)
{
    xs.items.push_back(std::move(item));
    return std::move(xs);
}

template<class T> p_List<T> p_Set(p_List<T>& xs, p_Integer i, T item)
{
    xs.items.at(i) = std::move(item);
    return std::move(xs);
}

template<class T> p_List<T> p_AddRange(p_List<T>& xs, const p_Array<T>& items)
{
    xs.items.insert(xs.items.end(), items.begin(), items.end());
    return std::move(xs);
}

template<class T> p_Array<T> p_Freeze(p_List<T>& xs) { return std::move(xs.items); }
