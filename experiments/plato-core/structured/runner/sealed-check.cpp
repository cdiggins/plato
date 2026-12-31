#include "sealed.cpp"

int main()
{
    // Sealing restricts Plato callers. The host retains public constructors.
    const auto external = p_Ticket(9, true);
    return p_ReadTicket(external) == 9 && p_CheckTicket() && p_Law_ReferenceSealed()
        && p_Law_ReferenceTuple() && p_Law_ReferenceImmutableSetter() ? 0 : 1;
}
