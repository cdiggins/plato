#ifdef PLATO_BOOT_ARENA
#include "../../pipeline/array.hpp"
#endif
#include "boot.hpp"
#include "bytes.cpp"
#include <cassert>
int main()
{
#ifdef PLATO_BOOT_ARENA
    boot::Arena arena;
    const p_Bytes source = "abcd";
    assert(p_SubBytes(source, 1, 2).data() == source.data() + 1);
#endif
    assert(p_Law_BootByteSlices() && p_Law_BootByteOrder() && p_Law_BootByteIntegers());
    assert(p_Law_BootByteNumbers() && p_Law_BootByteReal());
    assert(p_LessThanOrEquals(p_Bytes("\x7f"), p_Bytes("\x80")));
    assert(p_SubBytes("abcd", INT32_MIN, INT32_MAX).empty());
    assert(p_SubBytes("abcd", INT32_MIN, INT32_MIN).empty());
    assert(p_JoinBytes({}).empty() && p_Int32sToBytes({}).empty() && p_Float64sToBytes({}).empty());
    assert(p_BytesToInt32s("abc").empty() && p_BytesToFloat64s("abcdefg").empty());
    auto signs = p_BytesToFloat64s(p_Float64sToBytes(p_ArrayOf(-0.0, +0.0)));
    assert(std::signbit(signs.at(0)) && !std::signbit(signs.at(1)));
    assert(std::isnan(p_NumberFromBytes(p_Bytes("1\0", 2))));
    assert(std::signbit(p_NumberFromBytes("-1e-9999")));
    auto words = p_BytesToInt32s(p_Int32sToBytes(p_ArrayOf(INT32_MIN, INT32_MAX)));
    assert(words.at(0) == INT32_MIN && words.at(1) == INT32_MAX);
}
