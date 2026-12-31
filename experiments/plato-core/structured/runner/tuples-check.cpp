#include "tuples.cpp"
#include <type_traits>
using Pair = p_Tuple2<p_Integer, p_Integer>;
static_assert(std::is_convertible_v<Pair, p_Point>);
static_assert(!std::is_convertible_v<Pair, p_Sample>);
static_assert(!std::is_convertible_v<p_Point, Pair>);
static_assert(std::is_convertible_v<p_Tuple2<Pair, Pair>, p_Segment>);
static_assert(!std::is_convertible_v<p_Tuple2<Pair, p_Sample>, p_Segment>);
static_assert(!std::is_convertible_v<p_Tuple2<Pair, p_Tuple2<int, bool>>, p_Segment>);
static_assert(!std::is_convertible_v<p_Tuple3<p_Integer, p_Integer, p_Integer>, p_Point>);

int main()
{
    if (p_Pair(4).p_X0 != 4 || !p_Pair(4).p_X1 || p_Pair(-4).p_X1) return 1;
    if (p_Coordinates(7).p_Y != 8 || p_ViaArgument(7) != 15) return 2;
    if (p_Identity(p_Pair(3)).p_X0 != 3) return 4;
    if (p_Third(16) != 16 || p_Nested(5) != 5) return 3;
    if (p_Endpoints(4).p_Start.p_Y != 5 || p_Endpoints(4).p_End.p_X != 6) return 5;
}
