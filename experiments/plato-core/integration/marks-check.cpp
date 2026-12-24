#include "marks.cpp"

int main()
{
    for (int c = 0; c < 128; ++c)
        for (int d = 0; d < 128; ++d) {
            const std::string pair{char(c), char(d)};
            const bool known = pair == "==" || pair == "!=" || pair == "<=" ||
                pair == ">=" || pair == "=>" || pair == "&&" || pair == "||";
            if (CoreFn0(c, d) != known)
                return 1;
        }
    return 0;
}
