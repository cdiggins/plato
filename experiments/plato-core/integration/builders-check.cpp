#include "builders.cpp"

int main()
{
    if (CoreFn2() != 9 || !CoreFn0(0).empty() || !CoreFn1({}).empty())
        return 1;
    auto squares = CoreFn0(4096);
    auto reversed = CoreFn1(squares);
    if (squares.size() != 4096 || reversed.size() != squares.size())
        return 2;
    for (int i = 0; i < 4096; ++i) {
        if (squares.at(i) != i * i || reversed.at(4095 - i) != i * i)
            return 3;
    }
    if (CoreFn3(41) != CoreSlots{42} || CoreFn4() != 14)
        return 4;
    try { CoreFn5(-1, 0); return 5; }
    catch (const std::length_error&) {}
    for (int index : {-1, 2}) {
        try { CoreFn5(2, index); return 6; }
        catch (const std::out_of_range&) {}
    }
    return CoreFn5(2, 1) == CoreSlots{0, 7} ? 0 : 7;
}
