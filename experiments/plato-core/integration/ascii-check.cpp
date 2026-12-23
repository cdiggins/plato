#include "ascii.cpp"
#include <cctype>

int main()
{
    // The initial C locale gives an independent classification of ASCII bytes.
    for (int code = -1; code <= 256; ++code) {
        const bool ascii = code >= 0 && code < 128;
        const bool start = ascii && (std::isalpha(code) || code == '_');
        const bool digit = ascii && std::isdigit(code);
        if (CoreFn0(code) != (ascii && std::isalpha(code)) || CoreFn1(code) != digit ||
            CoreFn2(code) != (ascii && std::isxdigit(code)) || CoreFn3(code) != start ||
            CoreFn4(code) != (start || digit) || CoreFn5(code) != (ascii && std::isspace(code)))
            return 1;
    }
    return 0;
}
