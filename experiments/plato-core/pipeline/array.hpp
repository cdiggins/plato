#pragma once

#include "arena.hpp"
#include <type_traits>
#include <utility>

namespace boot {
// A growable buffer owns its current slice until Freeze. Frozen slices
// are immutable, so copying the descriptor never duplicates the elements.
template<class T>
class Array {
    static_assert(std::is_trivially_copyable_v<T>);
    T* data_ = nullptr;
    std::uint32_t used = 0;
    std::uint32_t capacity = 0;
public:
    Array() = default;
    explicit Array(std::size_t size) {
        reserve(size);
        if (size) std::uninitialized_value_construct_n(data_, size);
        used = static_cast<std::uint32_t>(size);
    }
    void reserve(std::size_t count) {
        if (count <= capacity) return;
        if (count > INT32_MAX) throw std::length_error("array exceeds Integer range");
        auto storage = Allocator<T>().allocate(count);
        if (used) std::uninitialized_copy_n(data_, used, storage);
        capacity = static_cast<std::uint32_t>(count);
        data_ = storage;
    }
    void push_back(T item) {
        if (used == INT32_MAX) throw std::length_error("array exceeds Integer range");
        if (used == capacity)
            reserve(capacity ? std::min<std::size_t>(2ull * capacity, INT32_MAX) : 4);
        ::new (data_ + used++) T(item);
    }
    void insert(T* position, const T* from, const T* to) {
        if (position != end()) throw std::logic_error("only append is supported");
        if (from == to) return;
        reserve(used + (to - from));
        std::uninitialized_copy(from, to, data_ + used);
        used += static_cast<std::uint32_t>(to - from);
    }
    auto size() const { return used; }
    bool empty() const { return !used; }
    friend bool operator==(const Array& a, const Array& b) {
        return a.used == b.used && (!a.used || std::equal(a.begin(), a.end(), b.begin()));
    }
    friend bool operator!=(const Array& a, const Array& b) { return !(a == b); }
    auto begin() const { return static_cast<const T*>(data_); }
    auto end() const { return used ? begin()+used : begin(); }
    auto end() { return used ? data_+used : data_; }
    auto begin() { return data_; }
    const T& at(std::size_t i) const {
        if (i >= used) throw std::out_of_range("array index");
        return data_[i];
    }
    T& at(std::size_t i) { return const_cast<T&>(std::as_const(*this).at(i)); }
};
}
