#pragma once

#include <stdexcept>
#include "array.hpp"
#define PLATO_BOOT_ARENA
#include "compiler.cpp"
#undef PLATO_BOOT_ARENA

namespace boot {
struct Problem {
    int start, end;
    std::u16string expected, found;
};
using Result = std::variant<std::u16string, Problem>;

// Copy only the public result across the lifetime boundary.
enum class Purpose { Structured, Closed, Check };
inline Result compile(const std::string& bytes, Purpose purpose = Purpose::Structured)
{
    Arena scope;
    const auto result = purpose == Purpose::Check ? p_BootCheckSource(bytes)
        : purpose == Purpose::Closed ? p_BootCompileClosed(bytes) : p_BootCompile(bytes);
    if (result.index() == 0) {
        const auto& text = std::get<0>(result);
        return std::u16string(text.begin(), text.end());
    }
    const auto& e = std::get<1>(result);
    return Problem{e.p_Start, e.p_End, {e.p_Expected.begin(), e.p_Expected.end()},
                   {e.p_Found.begin(), e.p_Found.end()}};
}
}
