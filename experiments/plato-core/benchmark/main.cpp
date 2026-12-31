#include "../pipeline/native.hpp"
#include <chrono>
#include <fstream>
#include <iostream>
#include <iterator>

int main(int argc, char** argv)
{
    if (argc != 4) return 2;
    std::ifstream file(argv[1], std::ios::binary);
    if (!file) return 2;
    const std::string bytes(std::istreambuf_iterator<char>{file}, {});
    const auto expected = std::get<0>(boot::compile(bytes));
    if (expected.empty()) return 1;
    std::ofstream output(argv[2], std::ios::binary);
    for (char16_t c : expected) {
        if (c > 127) return 1;
        output.put(char(c));
    }
    if (!output.flush()) return 2;
    const int trials = std::stoi(argv[3]);
    using clock = std::chrono::steady_clock;
    for (int i = -3; i < trials; ++i) {
        const auto start = clock::now();
        const auto actual = std::get<0>(boot::compile(bytes));
        const auto elapsed = clock::now() - start;
        if (actual != expected) return 1;
        if (i >= 0)
            std::cout << "ns " << std::chrono::duration_cast<std::chrono::nanoseconds>(elapsed).count() << '\n';
    }
}
