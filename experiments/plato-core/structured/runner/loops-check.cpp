#include "boot.hpp"
#include "loops.cpp"

int main()
{
    if (p_Snapshot({2, 3, 7}) != 12 || p_Snapshot({}) != 0) return 1;
    if (p_Counted(5) != 10 || p_Counted(0) != 0 || p_Counted(-5) != 0) return 2;
    if (p_Mixed(4) != 11 || p_Mixed(0) != 2) return 3;
    // Returning immediately from a huge range must not materialize an array.
    if (p_First(INT32_MAX) != 0 || p_First(INT32_MIN) != -1) return 4;
}
