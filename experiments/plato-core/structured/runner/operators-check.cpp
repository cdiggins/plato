#include "operators.cpp"
int main()
{
    if (!p_Opposite(p_Distance(2), p_Distance(3))) return 1;
    if (!p_Compare(p_Distance(2), p_Distance(5))) return 2;
    if (p_Flags(5, 3) != 6) return 3;
    if (p_Guard({}) || !p_Guard({1}) || !p_Skip({}) || p_Skip({3})) return 4;
    if (p_StaticReceiver() != 123) return 5;
}
