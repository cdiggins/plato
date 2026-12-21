#include "plato_types.hpp"
#include "plato_functions.hpp"
#include <fstream>
#include <iostream>

int main(int argc, char** argv)
{
    if (argc != 2) {
        std::cerr << "usage: corec file.plato\n";
        return 2;
    }
    std::ifstream file(argv[1], std::ios::binary | std::ios::ate);
    const auto length = file.tellg();
    if (length < 0 || length > INT32_MAX) {
        std::cerr << "Cannot read file or file too large: " << argv[1] << '\n';
        return 2;
    }
    std::string bytes(static_cast<size_t>(length), '\0');
    if (!file.seekg(0).read(bytes.data(), length)) {
        std::cerr << "Read failed: " << argv[1] << '\n';
        return 2;
    }
    const auto result = plato::CoreCompile(plato::make_bytes(bytes.data(), static_cast<int32_t>(length)));
    if (result.Kind == result.Kind_Err) {
        const auto& error = result.Err_Error;
        std::cerr << argv[1] << " bytes [" << error.Start << ", " << error.End
                  << "): expected " << plato::StringToUtf8(error.Expected)
                  << ", found " << plato::StringToUtf8(error.Found) << '\n';
        return 1;
    }
    std::cout << plato::StringToUtf8(result.Ok_Value);
    return std::cout ? 0 : 2;
}
