#pragma once

// Compile-time nominal membership is separate from the body check that
// verifies each required operation. Substitution sees only the type graph.
template<class T> struct BootInterfaces;
template<class T, class I> inline constexpr bool BootImplements =
    std::is_same_v<T, I> || BootInterfaces<T>::template includes<I>;

template<class... Parents> struct BootParents {
    template<class I> static constexpr bool includes = (BootImplements<Parents, I> || ...);
};
template<class T> struct BootInterfaces : BootParents<> {};
