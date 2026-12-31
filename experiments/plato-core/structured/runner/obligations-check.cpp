#include "obligations.cpp"

int main()
{
    if (p_ReadOne(p_Present(9)) != 9) return 1;
    try { p_ReadOne(p_Missing(0)); return 2; }
    catch (const std::logic_error&) {}
    try { p_WriteOne(p_Sink(0)); return 3; }
    catch (const std::logic_error&) {}
    try { p_MakeBox(p_Pending(0)); return 4; }
    catch (const std::logic_error&) {}
}
