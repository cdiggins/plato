#pragma once

#include <algorithm>
#include <cstddef>
#include <cstring>
#include <stdexcept>
#include <cstdint>
#include <memory>
#include <memory_resource>
#include <string>
#include <string_view>

// A file compilation owns all transient arrays and text. Nested invocations
// use separate resources. Never change the process-wide PMR default.
namespace boot {
class Arena {
    inline static thread_local Arena* current = nullptr;
    Arena* previous = current;

    // Reuse a bounded first block across files. Larger compilations spill to
    // the upstream resource and release those extra blocks on return.
    static void* storage()
    {
        static thread_local std::unique_ptr<std::byte[]> bytes(new std::byte[capacity]);
        return bytes.get();
    }
    static constexpr std::size_t capacity = 8 * 1024 * 1024;
    std::pmr::monotonic_buffer_resource pool;
public:
    Arena() : pool(previous ? nullptr : storage(), previous ? 0 : capacity) { current = this; }
    ~Arena() { current = previous; }
    static void* allocate(std::size_t count, std::size_t alignment)
    {
        if (!current) throw std::logic_error("missing compilation arena");
        return current->pool.allocate(count, alignment);
    }
};

template<class T> struct Allocator {
    using value_type = T;
    Allocator() = default;
    template<class U> Allocator(const Allocator<U>&) {}
    T* allocate(std::size_t n)
    {
        if (n > SIZE_MAX / sizeof(T)) throw std::bad_array_new_length();
        return static_cast<T*>(Arena::allocate(n * sizeof(T), alignof(T)));
    }
    void deallocate(T*, std::size_t) noexcept {}
    bool operator==(const Allocator&) const noexcept { return true; }
    bool operator!=(const Allocator&) const noexcept { return false; }
};

struct Text : std::u16string_view {
    Text() = default;
    friend bool operator==(Text a, Text b) noexcept
    {
        return a.size() == b.size() && (a.empty() || a.data() == b.data()
            || std::memcmp(a.data(), b.data(), a.size() * sizeof(char16_t)) == 0);
    }
    friend bool operator!=(Text a, Text b) noexcept { return !(a == b); }
    explicit Text(std::u16string_view view) : std::u16string_view(view) {}
    Text(const std::u16string& s)
    {
        if (s.empty()) return;
        auto data = Allocator<char16_t>().allocate(s.size());
        std::uninitialized_copy(s.begin(), s.end(), data);
        static_cast<std::u16string_view&>(*this) = {data, s.size()};
    }
};
}
