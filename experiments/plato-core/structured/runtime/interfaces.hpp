#pragma once
#include <tuple>
#include <stdexcept>

[[noreturn]] inline void BootMissingOperation()
{
    throw std::logic_error("LINT001: unimplemented interface member");
}

// Compile-time nominal membership is separate from the body check that
// verifies each required operation. Substitution sees only the type graph.
template<class T> struct BootInterfaces;
template<class T, class I> inline constexpr bool BootImplements =
    std::is_same_v<T, I> || BootInterfaces<T>::template includes<I>;

// Follow inherited specializations until the requested interface occurs.
template<class T, template<class...> class I> struct BootArguments
    : BootInterfaces<T>::template arguments<I> {};
template<template<class...> class I, class... Args> struct BootArguments<I<Args...>, I> {
    using type = std::tuple<Args...>;
};
template<template<class...> class I, class... Parents> struct BootSearch { using type = void; };
template<template<class...> class I, class P, class... Rest> struct BootSearch<I,P,Rest...> {
    using head = typename BootArguments<P,I>::type;
    using type = std::conditional_t<std::is_void_v<head>, typename BootSearch<I,Rest...>::type, head>;
};
template<class T, template<class...> class I, std::size_t Index>
using BootArgument = std::tuple_element_t<Index, typename BootArguments<T,I>::type>;

template<class... Parents> struct BootParents {
    template<template<class...> class I> using arguments = BootSearch<I,Parents...>;
    template<class I> static constexpr bool includes = (BootImplements<Parents, I> || ...);
};
template<class T> struct BootInterfaces : BootParents<> {};
