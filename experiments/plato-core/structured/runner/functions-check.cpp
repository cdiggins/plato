#include "functions.cpp"
#include <stdexcept>

int main()
{
    if (!p_EmptyInts().empty() || !p_EmptyFlags().empty() || !p_EmptyOf(5).empty()) return 8;
    const auto rows = p_EmptyRows();
    if (rows.size() != 2 || !rows[0].empty() || rows[1] != p_ArrayOf(1, 2)) return 9;
    if (!p_EmptyBranch(true).empty() || p_EmptyBranch(false) != p_ArrayOf(1)) return 10;
    if (p_Capture(5) != 30 || p_Ordered(10) != 7 || p_Three() != 14) return 1;
    if (p_Prefix(4) != 1234 || p_Prefix(0) != 0 || p_Prefix(-1) != 0) return 2;
    if (p_Pairs(3) != p_ArrayOf(0, 0, 1, -1, 2, -2)) return 3;
    if (p_Nested(9) != 20) return 4;
    if (p_ObserveArrayOrder() != p_ArrayOf(2, 2)) return 7;

    // MapRange must materialize every element once, in ascending order.
    int visits = 0;
    const auto values = p_MapRange(3, [&](int i) {
        if (i != visits++) throw std::logic_error("unexpected callback order");
        return i;
    });
    if (visits != 3 || p_At(values, 1) != 1 || p_At(values, 1) != 1 || visits != 3) return 5;
    if (!p_MapRange(-1, [&](int i) { ++visits; return i; }).empty() || visits != 3) return 6;
}
