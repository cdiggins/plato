#include "function-fields.cpp"
int main()
{
    if (!p_Law_FieldCalls() || !p_Law_Delay()) return 1;
    p_Stored<p_Integer> box([](p_Integer n) { return n * n; });
    if (p_UseStored(box, 3) != 9) return 2;
}
