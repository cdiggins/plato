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
    // Force an upstream allocation and reuse the grown block twice.
    for (int i = 0; i < 3; ++i) {
        boot::Arena large;
        auto* bytes = static_cast<char*>(boot::Arena::allocate(10 * 1024 * 1024, 1));
        bytes[0] = 'a';
        repeated();
        assert(bytes[0] == 'a');
    }
    boot::Arena outer;
    auto numbers = p_ListWithCapacity(p_List<p_Integer>(), 16);
    assert(p_Count(numbers) == 0);
    for (int i = 0; i < 1024; ++i) numbers = p_Add(numbers, i);
    const auto values = p_Freeze(numbers);
    assert(p_Count(numbers) == 0 && p_Count(values) == 1024);
    const auto copy = values;
    assert(values.begin() == copy.begin());
    numbers = p_AddRange(numbers, copy);
    assert(p_At(numbers, 1023) == 1023);
    auto destination = p_EmptyList(values);
    assert(p_Count(destination) == 0);
    destination = std::move(numbers);
    assert(p_Count(numbers) == 0 && p_Count(destination) == 1024);
    auto transferred = std::move(destination);
    assert(p_Count(destination) == 0 && p_At(transferred, 1) == 1);
    const std::string input("\0\x80\xff", 3);
    const auto slice = p_Slice(input, 1, 4);
    assert(slice.data() == input.data() + 1 && slice.size() == 2);
    const auto widened = p_ToText(input);
    assert(widened.size() == 3 && widened[1] == 128 && widened[2] == 255);
    const auto roundTrip = p_ToBytes(widened);
    assert(p_ToBytes(p_ToText({})).empty());
    auto original = p_ToText("retained across nested calls");
    repeated();
    assert(roundTrip == input);
    assert(p_ToBytes(original) == "retained across nested calls");
}
