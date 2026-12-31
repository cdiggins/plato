#include "interfaces.cpp"

int main()
{
    return p_CheckIndexed() && p_CheckInterfaces() && p_Law_ReferenceTourDoubled() && p_Law_ReferenceTourDoubledY() ? 0 : 1;
}
