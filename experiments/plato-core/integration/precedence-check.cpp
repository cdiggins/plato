#include "precedence.cpp"
#include <utility>

int main()
{
    const std::pair<const char16_t*, int> cases[] = {
        {u"=", 1}, {u"?", 2}, {u"||", 3}, {u"&&", 4}, {u"|", 5},
        {u"^", 6}, {u"&", 7}, {u"==", 8}, {u"!=", 8}, {u"<", 9},
        {u">", 9}, {u"<=", 9}, {u">=", 9}, {u"+", 10}, {u"-", 10},
        {u"*", 11}, {u"/", 11}, {u"%", 11}, {u".", 13}, {u"(", 13},
        {u"[", 13}, {u"", 0}, {u"!", 0}, {u"=>", 0}, {u"===", 0}
    };
    for (auto [op, expected] : cases)
        if (CoreFn0(op) != expected)
            return 1;
    return 0;
}
