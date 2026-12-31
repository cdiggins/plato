#include "../pipeline/native.hpp"
#include <cassert>
#include <future>

// Results must own their text once the next compilation reuses the arena.
static void repeated()
{
    const auto first = boot::compile("library L { Original(): Integer => 1; }");
    const auto problem = boot::compile("library L { F(): Integer => ; }");
    const auto second = boot::compile("library L { Replaced(): Integer => 2; }");
    assert(std::get<0>(first).find(u"p_Original") != std::u16string::npos);
    assert(std::get<0>(second).find(u"p_Replaced") != std::u16string::npos);
    assert(!std::get<1>(problem).expected.empty());
}

int main()
{
    auto other = std::async(std::launch::async, repeated);
    repeated();
    other.get();
    boot::Arena outer;
    auto original = p_ToText("retained across nested calls");
    repeated();
    assert(p_ToBytes(original) == "retained across nested calls");
}
