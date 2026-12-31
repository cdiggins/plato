// Compares the LLVM code of coverage.plato with the C++ of the same core program, call by call.
#include <cstdint>
#include <cstdio>
#include <stdexcept>
#include <string>
#include <type_traits>
#include <variant>
#include <vector>
namespace cpp {
#include "coverage.cpp"
}
using I = std::int32_t;

// A road is flat, as in the core form: Open, Start.X, Start.Y, End.X, End.Y, Toll.
struct Road { I slots[6]; };

// The LLVM code. An array is passed as a pointer and a count.
extern "C" {
I CoreFn0(I, I);
I CoreFn1(I, I);
I CoreFn2(I, I);
I CoreFn3(I, I);
bool CoreFn4(bool, bool);
char16_t CoreFn5(I);
I CoreFn6(char16_t);
I CoreFn7(I, I);
I CoreFn8(I, I);
I CoreFn9(I);
I CoreFn12(I, I);
I CoreFn16(I, I);
I CoreFn17(const I*, I);
I CoreFn18(const Road*, I, I);
bool CoreFn19(const I*, I);
I CoreFn20(const I*, I, I);
I CoreFn21(I, I);
I CoreFn22(const I*, I);
I CoreFn23(I);
bool CoreFn24(bool, bool);
I CoreFn25(I, I);
I CoreFn26(const I*, I);
bool CoreFn27(char16_t);
}

static int calls = 0, wrong = 0;

template<class T> void same(const char* name, T expected, T actual, I a, I b)
{
    ++calls;
    if (expected != actual && ++wrong <= 20)
        std::printf("%s(%d, %d): C++ gives %d, LLVM %d\n", name, a, b, int(expected), int(actual));
}

// Each of these must stop the program, so each runs in a process of its own.
static int fail(const std::string& name)
{
    const I xs[]{4, 5};
    if (name == "sound") return CoreFn20(xs, 2, 1) == 5 && CoreFn21(-7, 2) == -3 ? 0 : 1;
    if (name == "after") return CoreFn20(xs, 2, 2) & 0;
    if (name == "before") return CoreFn20(xs, 2, -1) & 0;
    if (name == "zero") return CoreFn21(1, 0) & 0;
    if (name == "overflow") return CoreFn21(INT32_MIN, -1) & 0;
    return 2;
}

int main(int argc, char** argv)
{
    if (argc > 1) return fail(argv[1]);
    std::vector<I> values{0, 1, -1, 2, -2, 3, 5, 7, 16, 27, 97, 100, 255, 65535, 65536, 1000003, -1000003,
        INT32_MAX, INT32_MAX - 1, INT32_MIN, INT32_MIN + 1};
    std::uint32_t seed = 12345;
    for (int i = 0; i < 80; ++i) values.push_back(I(seed = seed * 1664525 + 1013904223));
    for (I a : values) {
        same("Letter", cpp::CoreFn5(a), CoreFn5(a), a, 0);
        same("Unit", cpp::CoreFn6(char16_t(a)), CoreFn6(char16_t(a)), a, 0);
        for (I b : values) {
            same("Arithmetic", cpp::CoreFn0(a, b), CoreFn0(a, b), a, b);
            same("Quotient", cpp::CoreFn1(a, b), CoreFn1(a, b), a, b);
            same("Rest", cpp::CoreFn2(a, b), CoreFn2(a, b), a, b);
            same("Compared", cpp::CoreFn3(a, b), CoreFn3(a, b), a, b);
            same("Agree", cpp::CoreFn4(a > 0, b > 0), CoreFn4(a > 0, b > 0), a, b);
            same("Resolved", cpp::CoreFn12(a, b), CoreFn12(a, b), a, b);
            same("Differ", cpp::CoreFn24(a > 0, b > 0), CoreFn24(a > 0, b > 0), a, b);
            same("Nearer", cpp::CoreFn25(a, b), CoreFn25(a, b), a, b);
            same("Journey", cpp::CoreFn16(a, b), CoreFn16(a, b), a, b);
        }
    }
    for (I a = -2; a < 60; ++a) {
        same("Resolved", cpp::CoreFn12(a, -5), CoreFn12(a, -5), a, -5);
        same("Ranges", cpp::CoreFn23(a), CoreFn23(a), a, 0);
        same("Steps", cpp::CoreFn7(a, 90), CoreFn7(a, 90), a, 90);
        for (I b = -2; b < 12; ++b) same("Grid", cpp::CoreFn8(a, b), CoreFn8(a, b), a, b);
        if (a < 16) same("Fibonacci", cpp::CoreFn9(a), CoreFn9(a), a, 0);
    }
    for (I c = 0; c < 300; ++c) same("Marked", cpp::CoreFn27(char16_t(c)), CoreFn27(char16_t(c)), c, 0);
    for (std::size_t count = 0; count <= values.size(); count += 5) {
        const std::vector<I> xs(values.begin(), values.begin() + count);
        std::vector<decltype(cpp::CoreFn13(0, 0))> expected;
        std::vector<Road> roads;
        for (std::size_t i = 0; i + 1 < count; ++i) {
            expected.push_back(cpp::CoreFn13(xs[i], xs[i + 1]));
            Road road;
            for (int k = 0; k < 6; ++k) road.slots[k] = expected.back().fields.at(k);
            roads.push_back(road);
        }
        same("Sum", cpp::CoreFn17(xs), CoreFn17(xs.data(), I(count)), I(count), 0);
        same("Each", cpp::CoreFn22(xs), CoreFn22(xs.data(), I(count)), I(count), 0);
        same("Both", cpp::CoreFn26(xs), CoreFn26(xs.data(), I(count)), I(count), 0);
        same("Leads", cpp::CoreFn19(xs), CoreFn19(xs.data(), I(count)), I(count), 0);
        for (I first = 0; first < 3; ++first)
            same("Tolls", cpp::CoreFn18(expected, first), CoreFn18(roads.data(), I(roads.size()), first), I(count), first);
    }
    std::printf("%d calls, %d differ\n", calls, wrong);
    return wrong || !calls;
}
