#include "named.cpp"
#include <stdexcept>

int main()
{
    if (p_Direct() != 234 || p_Receiver(7) != 734) return 1;
    if (p_X(p_Record()) != 2 || p_Y(p_Record()) != 4) return 2;
    if (p_Read(p_Variant()) != -2) return 3;
    if (p_Lazy(0)) return 4;
    if (p_Intrinsic() != 123 || p_Build() != 5) return 6;
    try { p_FirstFault(0); }
    catch (const std::domain_error&) { return 0; }
    return 5;
}
