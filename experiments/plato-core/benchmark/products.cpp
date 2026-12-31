#include "plato_types.hpp"
#include "plato_functions.hpp"
#include "compiler.cpp"
#include <fstream>
#include <iostream>
#include <iterator>

int main(int argc, char** argv)
{
    const bool invalid = argc == 3 && std::string_view(argv[2]) == "--error";
    if (argc != 2 && !invalid) return 2;
    std::ifstream file(argv[1], std::ios::binary);
    if (!file) return 2;
    const std::string input(std::istreambuf_iterator<char>{file}, {});
    const auto managed = plato::BootCompile(plato::make_bytes(input.data(), p_Count(input)));
    const auto native = p_BootCompile(input);
    if (invalid) {
        if (managed.Kind != managed.Kind_Err || native.index() != 1) return 1;
        const auto& expected = managed.As_Err.Error;
        const auto& actual = std::get<1>(native);
        if (expected.Start != actual.p_Start || expected.End != actual.p_End ||
            plato::StringToUtf8(expected.Expected) != p_ToBytes(actual.p_Expected) ||
            plato::StringToUtf8(expected.Found) != p_ToBytes(actual.p_Found))
            return 1;
        std::cout << "Both generated compilers reported the same diagnostic at bytes ["
                  << expected.Start << ", " << expected.End << ")\n";
        return 0;
    }
    if (managed.Kind != managed.Kind_Ok || native.index() != 0) return 1;
    const auto expected = plato::StringToUtf8(managed.As_Ok.Value);
    if (expected.empty() || expected != p_ToBytes(std::get<0>(native))) return 1;
    std::cout << "Both generated compilers emitted " << expected.size() << " identical bytes\n";
}
