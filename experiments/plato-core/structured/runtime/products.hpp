#pragma once
#include <tuple>

// Nested tuple expressions inherit the target field types at every level.
// Only tuples recurse. Equal layouts never make two ordinary products equal
// types, and scalar conversions do not participate in shape matching.
template<class From, class To, class = void>
struct BootFieldMatch : std::is_same<From, To> {};

template<class Source, class Target> struct BootShape;
template<class... A, class... B>
struct BootShape<void(A...), void(B...)> {
    static constexpr bool matches() {
        if constexpr (sizeof...(A) != sizeof...(B)) return false;
        else return (BootFieldMatch<A, B>::value && ...);
    }
};

template<class From, class To>
struct BootFieldMatch<From, To, std::void_t<typename From::BootTuple, typename To::BootFields>>
    : std::bool_constant<BootShape<typename From::BootFields, typename To::BootFields>::matches()> {};

// Only generated products expose BootValues. Each tuple contains references
// to the original fields, so comparison does not materialize another record.
template<class T> auto p_Equals(const T& a, const T& b)
    -> decltype(a.BootValues() == b.BootValues())
{
    return a.BootValues() == b.BootValues();
}

template<class A, class B> auto p_NotEquals(const A& a, const B& b)
    -> decltype(a.BootValues(), b.BootValues(), !p_Equals(a, b))
{
    return !p_Equals(a, b);
}
