#include "named.cpp"

int main()
{
    if (CoreFn0(1) != 136 || CoreFn4() != 8) return 1;
    // Both arguments fault. Parameter order requires division before indexing.
    try { CoreFn3(0); }
    catch (const std::domain_error&) { return 0; }
    return 2;
}
