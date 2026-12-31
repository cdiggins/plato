#include "plato_types.hpp"
#include "plato_functions.hpp"
#include "compiler.cpp"
#include <fstream>
#include <iostream>
#include <iterator>

int main(int argc, char** argv)
{
    if (argc != 2) return 2;
    std::ifstream file(argv[1], std::ios::binary);
    if (!file) return 2;
    const std::string input(std::istreambuf_iterator<char>{file}, {});
    const auto managed = plato::BootCompile(plato::make_bytes(input.data(), p_Count(input)));
    const auto native = p_BootCompile(input);
    if (managed.Kind != managed.Kind_Ok || native.index() != 0) return 1;
    const auto expected = plato::StringToUtf8(managed.As_Ok.Value);
    if (expected.empty() || expected != p_ToBytes(std::get<0>(native))) return 1;
    std::cout << "Both generated compilers emitted " << expected.size() << " identical bytes\n";
}
