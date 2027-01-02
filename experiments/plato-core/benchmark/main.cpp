#include "../pipeline/native.hpp"
#include "paired.hpp"
#include <fstream>
#include <iostream>
#include <iterator>

int main(int argc, char** argv)
{
    if (argc != 4 && argc != 5) return 2;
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
    return measure_trials(std::stoi(argv[3]), argc == 5,
        [&] { return std::get<0>(boot::compile(bytes)); },
        [&](const auto& actual) { return actual == expected; });
}
