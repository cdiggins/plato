#pragma once

// C++17 support for the structured parser. Values own their storage.
#include <cstdint>
#include <stdexcept>
#include <memory>
#include <string_view>
#include <string>
#include <type_traits>
#include <utility>
#include <variant>
#include <vector>

using p_Integer = std::int32_t;
using p_Boolean = bool;
using p_Character = char16_t;
// The compiler driver supplies a scoped allocator. Ordinary generated
// libraries keep independent ownership of all values.
#ifdef PLATO_BOOT_ARENA
using p_String = boot::Text;
template<class T> using p_Array = boot::Array<T>;
#else
// Grammar keys and emitted fragments are immutable. Only literals can
// borrow static storage. Dynamic text keeps its owner across tree copies.
class p_String {
    std::shared_ptr<const std::u16string> owner;
    std::u16string_view literal;

    explicit p_String(std::u16string_view text) : literal(text) {}
    friend p_String operator""_plato(const char16_t*, std::size_t);
    std::u16string_view view() const { return owner ? std::u16string_view(*owner) : literal; }
public:
    p_String() = default;
    p_String(std::u16string text) : owner(std::make_shared<const std::u16string>(std::move(text))) {}
    p_String(const char16_t* text) : p_String(std::u16string(text)) {}
    p_String(const char16_t* text, std::size_t size) : p_String(std::u16string(text, size)) {}
    p_String(std::initializer_list<char16_t> text) : p_String(std::u16string(text)) {}
    auto data() const { return view().data(); }
    auto size() const { return view().size(); }
    auto empty() const { return view().empty(); }
    auto begin() const { return view().begin(); }
    auto end() const { return view().end(); }
    auto at(std::size_t i) const { return view().at(i); }
    friend bool operator==(const p_String& a, const p_String& b) { return a.view() == b.view(); }
    friend bool operator!=(const p_String& a, const p_String& b) { return !(a == b); }
};

template<class T> using p_Array = std::vector<T>;
#endif

inline p_String operator""_plato(const char16_t* text, std::size_t size)
{
    return p_String(std::u16string_view(text, size));
}
#ifdef PLATO_BOOT_ARENA
// The host owns the input throughout compilation. Derived byte sequences
// either borrow a subrange or point into this invocation's arena.
using p_Bytes = std::string_view;
#else
using p_Bytes = std::string;
#endif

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

// Portable foundation bodies take precedence over the fallback templates
// when the input supplies the corresponding concrete overload.
template<class = void>
inline p_Boolean p_Between(p_Integer x, p_Integer lower, p_Integer upper)
{
    return lower <= x && x <= upper;
}

inline p_Integer p_ToInteger(p_Character c) { return c; }

template<class Sequence> auto p_Count(const Sequence& xs) -> decltype(xs.size(), p_Integer{})
{
    if (xs.size() > INT32_MAX) throw std::length_error("Plato sequence exceeds Integer range");
    return p_Integer(xs.size());
}

inline p_Integer p_At(const p_Bytes& bytes, p_Integer i)
{
    return static_cast<unsigned char>(bytes.at(i));
}

inline p_Character p_At(const p_String& text, p_Integer i) { return text.at(i); }

template<class T> decltype(auto) p_At(const p_Array<T>& xs, p_Integer i) { return xs.at(i); }

// Braced array initialization sequences expressions left to right. A
// homogeneous rvalue array deduces one T and lets us move nested arrays.
template<class T, std::size_t N> p_Array<T> p_ArrayOf(T (&&items)[N])
{
    p_Array<T> result;
    result.reserve(N);
    for (auto& item : items) result.push_back(std::move(item));
    return result;
}

template<class T, class... Rest> p_Array<T> p_ArrayOf(T first, Rest... rest)
{
    static_assert((std::is_same_v<T, Rest> && ...), "Plato array elements must have one type");
    p_Array<T> result;
    result.reserve(1 + sizeof...(rest));
    result.push_back(std::move(first));
    (result.push_back(std::move(rest)), ...);
    return result;
}

// The concrete Array<T> library overload is more specialized than this
// bootstrap fallback. Leave it in charge when compiling foundation itself.
template<class Sequence, class Predicate>
auto p_Any(const Sequence& xs, const Predicate& predicate)
    -> decltype(predicate(*xs.begin()), p_Boolean{})
{
    for (const auto& item : xs)
        if (predicate(item)) return true;
    return false;
}

// Bytes.ToText widens each unsigned byte. The parser checks UTF-8 in Plato.
inline p_String p_ToText(const p_Bytes& bytes)
{
#ifdef PLATO_BOOT_ARENA
    if (bytes.empty()) return {};
    auto data = boot::Allocator<char16_t>().allocate(bytes.size());
    auto next = data;
    for (unsigned char value : bytes) ::new (next++) char16_t(value);
    return p_String(std::u16string_view(data, bytes.size()));
#else
    std::u16string result;
    result.reserve(bytes.size());
    for (unsigned char value : bytes) result.push_back(value);
    return result;
#endif
}

// Byte conversion retains the low eight bits of each integer or UTF-16 unit.
template<class Sequence> p_Bytes p_LowBytes(const Sequence& values)
{
#ifdef PLATO_BOOT_ARENA
    if (values.empty()) return {};
    auto data = boot::Allocator<char>().allocate(values.size());
    auto next = data;
    for (auto value : values) ::new (next++) char(static_cast<char>(value & 255));
    return {data, values.size()};
#else
    p_Bytes result;
    result.reserve(values.size());
    for (auto value : values) result.push_back(static_cast<char>(value & 255));
    return result;
#endif
}

inline p_Bytes p_FromIntegers(const p_Array<p_Integer>& xs) { return p_LowBytes(xs); }
template<class = void>
inline p_Bytes p_ToBytes(const p_String& text) { return p_LowBytes(text); }

// Builder updates consume the old owner. Returning an rvalue reference lets
// xs = p_Add(xs, item) reuse storage without moving the vector twice.
template<class T> struct p_List {
    p_Array<T> items;
    p_List() = default;
    explicit p_List(p_Integer length) : items(length) {}
    p_List(p_List&& other) noexcept : items(std::exchange(other.items, {})) {}
    // Chained updates return the receiver. Self-assignment preserves storage.
    p_List& operator=(p_List&& other) noexcept
    {
        if (this != &other) items = std::exchange(other.items, {});
        return *this;
    }
};

// Buffer uses the sized constructor. A List capacity is only a hint.
template<class T> p_List<T> p_ListWithCapacity(p_List<T> list, p_Integer capacity)
{
    if (capacity > 0) list.items.reserve(capacity);
    return list;
}

// The argument supplies the element type only, including inside generic methods.
template<class T> p_List<T> p_EmptyList(const p_Array<T>&) { return {}; }

template<class T> p_Integer p_Count(const p_List<T>& xs) { return p_Count(xs.items); }

template<class T> T p_At(const p_List<T>& xs, p_Integer i) { return p_At(xs.items, i); }

template<class T> p_List<T>&& p_Add(p_List<T>& xs, T item)
{
    xs.items.push_back(std::move(item));
    return std::move(xs);
}

template<class T> p_List<T>&& p_Set(p_List<T>& xs, p_Integer i, T item)
{
    xs.items.at(i) = std::move(item);
    return std::move(xs);
}

template<class T> p_List<T> p_AddRange(p_List<T>& xs, const p_Array<T>& items)
{
    xs.items.insert(xs.items.end(), items.begin(), items.end());
    return std::move(xs);
}

template<class T> p_Array<T> p_Freeze(p_List<T>& xs) { return std::exchange(xs.items, {}); }

inline p_Integer p_MulInt(p_Integer a, p_Integer b)
{
    return p_SignedBits(std::uint32_t(a) * std::uint32_t(b));
}

// The CLR traps both division and remainder for the overflowing quotient.
inline void p_CheckDivision(p_Integer a, p_Integer b)
{
    if (b == 0) throw std::domain_error("division by zero");
    if (a == INT32_MIN && b == -1) throw std::overflow_error("integer division overflow");
}

inline p_Integer p_DivInt(p_Integer a, p_Integer b)
{
    p_CheckDivision(a, b);
    return a / b;
}

inline p_Integer p_RemInt(p_Integer a, p_Integer b)
{
    p_CheckDivision(a, b);
    return a % b;
}

template<class = void>
inline p_Integer p_Abs(p_Integer value) { return value < 0 ? p_SubInt(0, value) : value; }
inline p_Character p_ToCharacter(p_Integer value) { return p_Character(value); }
inline p_String p_FromCharacters(const p_Array<p_Character>& units)
{
#ifdef PLATO_BOOT_ARENA
    if (units.empty()) return {};
    // The frozen array remains live until this compilation returns.
    return p_String(std::u16string_view(units.begin(), units.size()));
#else
    return std::u16string(units.begin(), units.end());
#endif
}

// Both builders transfer ownership on update. Only Buffer starts with slots.
template<class T> using p_Buffer = p_List<T>;

template<class T> p_List<T>&& p_Add(p_List<T>&& xs, T item)
{
    return p_Add(xs, std::move(item));
}

template<class T> p_List<T>&& p_Set(p_List<T>&& xs, p_Integer i, T item)
{ return p_Set(xs, i, std::move(item)); }

template<class T> p_List<T> p_AddRange(p_List<T>&& xs, const p_Array<T>& items)
{ return p_AddRange(xs, items); }

template<class T> p_Array<T> p_Freeze(p_List<T>&& xs) { return p_Freeze(xs); }

// The enclosing return type supplies the other alternative of Ok and Err.
// Indexing preserves the case even for Result<T,T>.
template<class T, class E> using p_Result = std::variant<T, E>;

template<std::size_t Tag, class V> struct p_Case {
    V value;
    template<class T, class E> operator p_Result<T,E>() &&
    {
        return p_Result<T,E>(std::in_place_index<Tag>, std::move(value));
    }
};

template<class T> p_Case<0,T> p_Ok(T value) { return {std::move(value)}; }
template<class E> p_Case<1,E> p_Err(E error) { return {std::move(error)}; }

template<class T, class E, class U> T p_ValueOr(const p_Result<T,E>& r, const U& fallback)
{
    return r.index() == 0 ? std::get<0>(r) : fallback;
}

template<class T, class E, class U> E p_ErrorOr(const p_Result<T,E>& r, const U& fallback)
{
    return r.index() == 1 ? std::get<1>(r) : fallback;
}

// A range owns only its upper bound. The last increment reaches at most
// INT32_MAX, and nonpositive counts have equal begin and end cursors.
struct BootRange {
    struct Cursor {
        p_Integer index;
        p_Integer operator*() const { return index; }
        Cursor& operator++() { ++index; return *this; }
        bool operator!=(Cursor other) const { return index != other.index; }
    };
    p_Integer count;
    Cursor begin() const { return {0}; }
    Cursor end() const { return {count > 0 ? count : 0}; }
};

template<class = void>
inline BootRange p_Range(p_Integer n) { return {n}; }

// Restrict foreach to arrays and counted ranges. Taking an array by value
// snapshots lvalues before the body can rebind them and moves temporaries.
template<class T> p_Array<T> BootIteration(p_Array<T> items) { return items; }
inline BootRange BootIteration(BootRange range) { return range; }

// cpu64i32 pairs binary64 Number with signed 32-bit Integer. Preserve the
// existing function names so earlier bootstrap generations can rebuild.
#include <cmath>
using p_Number = double;
inline p_Number p_ToNumber(p_Integer value) { return value; }
template<class = void>
inline p_Number p_Abs(p_Number value) { return std::abs(value); }
inline p_Integer BootNegate(p_Integer value) { return p_SubInt(0, value); }
inline p_Number BootNegate(p_Number value) { return -value; }

// Keep integer-only operands on their wrapping and checked operations.
// A mixed pair widens the integer exactly before the arithmetic.
template<class A, class B>
using BootFloating = std::enable_if_t<
    std::is_arithmetic_v<A> && std::is_arithmetic_v<B>
    && (std::is_same_v<A, p_Number> || std::is_same_v<B, p_Number>), p_Number>;

template<class A, class B> BootFloating<A,B> p_AddInt(A a, B b) { return a + b; }
template<class A, class B> BootFloating<A,B> p_SubInt(A a, B b) { return a - b; }
template<class A, class B> BootFloating<A,B> p_MulInt(A a, B b) { return a * b; }
template<class A, class B> BootFloating<A,B> p_DivInt(A a, B b) { return a / b; }
template<class A, class B> BootFloating<A,B> p_RemInt(A a, B b) { return std::fmod(a, b); }

// Concrete FunctionN parameters use std::function. The array intrinsics
// take the callable directly so a lambda can be inlined at each use.
#include <functional>

template<class F> auto p_MapRange(p_Integer count, const F& f)
{
    p_Array<std::decay_t<decltype(f(count))>> result;
    if (count <= 0) return result;
    result.reserve(count);
    for (p_Integer i = 0; i < count; ++i) result.push_back(f(i));
    return result;
}

template<class F> auto p_ParallelMapRange(p_Integer count, const F& f)
{
    return p_MapRange(count, f);
}

template<class T, class U, class F> U p_Reduce(const p_Array<T>& xs, U state, const F& f)
{
    for (const auto& value : xs) state = f(state, value);
    return state;
}

template<class T, class F> auto p_FlatMap(const p_Array<T>& xs, const F& f)
{
    std::decay_t<decltype(f(std::declval<const T&>()))> result;
    for (const auto& value : xs) {
        const auto& row = f(value);
        result.insert(result.end(), row.begin(), row.end());
    }
    return result;
}

// Dependent calls use argument-dependent lookup after the generated
// declarations are visible. A missing named operation removes the candidate.
template<class A, class B>
using BootCustom = std::enable_if_t<!std::is_arithmetic_v<A> || !std::is_arithmetic_v<B>, int>;

template<class A, class B, BootCustom<A, B> = 0> auto p_AddInt(const A& a, const B& b)
    -> decltype(p_Add(a, b)) { return p_Add(a, b); }
template<class A, class B, BootCustom<A, B> = 0> auto p_SubInt(const A& a, const B& b)
    -> decltype(p_Subtract(a, b)) { return p_Subtract(a, b); }
template<class A, class B, BootCustom<A, B> = 0> auto p_MulInt(const A& a, const B& b)
    -> decltype(p_Multiply(a, b)) { return p_Multiply(a, b); }
template<class A, class B, BootCustom<A, B> = 0> auto p_DivInt(const A& a, const B& b)
    -> decltype(p_Divide(a, b)) { return p_Divide(a, b); }
template<class A, class B, BootCustom<A, B> = 0> auto p_RemInt(const A& a, const B& b)
    -> decltype(p_Modulo(a, b)) { return p_Modulo(a, b); }
template<class A, class B> auto operator==(const A& a, const B& b)
    -> decltype(p_Equals(a, b)) { return p_Equals(a, b); }
template<class A, class B> auto operator!=(const A& a, const B& b)
    -> decltype(p_NotEquals(a, b)) { return p_NotEquals(a, b); }
template<class A, class B> auto operator<(const A& a, const B& b)
    -> decltype(p_LessThan(a, b)) { return p_LessThan(a, b); }
template<class A, class B> auto operator>(const A& a, const B& b)
    -> decltype(p_GreaterThan(a, b)) { return p_GreaterThan(a, b); }
template<class A, class B> auto operator<=(const A& a, const B& b)
    -> decltype(p_LessThanOrEquals(a, b)) { return p_LessThanOrEquals(a, b); }
template<class A, class B> auto operator>=(const A& a, const B& b)
    -> decltype(p_GreaterThanOrEquals(a, b)) { return p_GreaterThanOrEquals(a, b); }
template<class A, class B> auto operator&(const A& a, const B& b)
    -> decltype(p_BitwiseAnd(a, b)) { return p_BitwiseAnd(a, b); }
template<class A, class B> auto operator|(const A& a, const B& b)
    -> decltype(p_BitwiseOr(a, b)) { return p_BitwiseOr(a, b); }
template<class A, class B> auto operator^(const A& a, const B& b)
    -> decltype(p_XOr(a, b)) { return p_XOr(a, b); }
template<class A, class B> auto operator&&(const A& a, const B& b)
    -> decltype(p_And(a, b)) { return p_And(a, b); }
template<class A, class B> auto operator||(const A& a, const B& b)
    -> decltype(p_Or(a, b)) { return p_Or(a, b); }
template<class A> auto BootNegate(const A& a)
    -> decltype(p_Negative(a)) { return p_Negative(a); }
template<class A> auto operator!(const A& a)
    -> decltype(p_Not(a)) { return p_Not(a); }
template<class A> auto operator~(const A& a)
    -> decltype(p_Complement(a)) { return p_Complement(a); }

// Defer value initialization to the type supplied by the enclosing context.
struct BootDefault {
    template<class T> operator T() const { return T{}; }
};

// Each type-named Plato conversion specializes one exact pair. Only those
// pairs make a constructor viable. Built-in targets cannot have constructors,
// so conversions to scalars live on the source record instead.
template<class Target, class Source> struct BootConversion {};
#define BOOT_CONVERSIONS(Type) \
    template<class S, class = decltype(&BootConversion<Type, S>::apply)> \
    Type(const S& s) : Type(BootConversion<Type, S>::apply(s)) {} \
    template<class T, class = std::enable_if_t<std::is_arithmetic_v<T>>, \
             class = decltype(&BootConversion<T, Type>::apply)> \
    operator T() const { return BootConversion<T, Type>::apply(*this); }

#include "scalars.hpp"
#include "text.hpp"
#include "bytes.hpp"
#include "interfaces.hpp"
#include "products.hpp"

template<class = void>
inline p_Bytes p_Slice(const p_Bytes& bytes, p_Integer from, p_Integer exclusiveTo)
{
    return p_SubBytes(bytes, from, p_SubInt(exclusiveTo, from));
}

// Transfer ownership only for the two builder types (Buffer aliases List).
template<class T> const T& BootTransfer(const T& value) { return value; }
template<class T> p_List<T>&& BootTransfer(p_List<T>& value) { return std::move(value); }
