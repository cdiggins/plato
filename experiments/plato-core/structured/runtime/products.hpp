#pragma once
#include <tuple>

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
