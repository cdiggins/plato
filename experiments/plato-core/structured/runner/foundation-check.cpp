#include "foundation.cpp"
#include <cassert>

int main()
{
    // Instantiate generic bodies too. Merely parsing their definitions
    // cannot catch unresolved calls or mistakes moving the merge buffers.
    const auto input = p_ArrayOf(3, 2, 3, 1, 2);
    const std::function<bool(const int&, const int&)> le =
        [](int a, int b) { return a <= b; };
    assert(p_SortedIndices(input, le) == p_ArrayOf(3, 1, 4, 0, 2));
    assert(p_Sort(input, le) == p_ArrayOf(1, 2, 2, 3, 3));
    assert(p_Range(4) == p_ArrayOf(0, 1, 2, 3));
    const auto identity = p_Identity(p_Matrix3x3{});
    assert(identity.p_Row2 == p_Number3(0, 1, 0));
    assert(p_Add(identity.p_Row1, identity.p_Row3) == p_Number3(1, 0, 1));
}
