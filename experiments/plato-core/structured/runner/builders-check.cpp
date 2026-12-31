#include "builders.cpp"

int main()
{
    if (p_BuilderResult() != 9 || p_BuildPair() != 14) return 1;
    if (p_ReplaceLast(3) != p_Array<p_Integer>{4}) return 2;
    if (p_WriteAt(2, 1) != p_Array<p_Integer>{0, 7}) return 3;
}
