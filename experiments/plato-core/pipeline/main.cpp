#include "plato_types.hpp"
#include "plato_functions.hpp"
#ifdef PLATO_GENERATED_PARSER
#include "../structured/bridge/tree.hpp"
#endif
#include <fstream>
#include <iostream>
#include <vector>

struct Input {
    const char* name;
    size_t start;
};

static bool append(std::string& bytes, const char* name)
{
    std::ifstream file(name, std::ios::binary | std::ios::ate);
    const auto length = file.tellg();
    if (length < 0 || length > INT32_MAX - static_cast<int64_t>(bytes.size()))
        return false;
    const auto start = bytes.size();
    bytes.resize(start + static_cast<size_t>(length));
    return bool(file.seekg(0).read(bytes.data() + start, length));
}

int main(int argc, char** argv)
{
    const bool structured = argc > 1 && std::string(argv[1]) == "--structured";
    const int first = structured ? 2 : 1;
    if (argc <= first) {
        std::cerr << "usage: corec [--structured] file.plato [more.plato ...]\n";
        return 2;
    }
    std::vector<Input> inputs;
    std::string bytes;
    for (int i = first; i < argc; ++i) {
        if (i > first) bytes += '\n';
        inputs.push_back({argv[i], bytes.size()});
        if (!append(bytes, argv[i])) {
            std::cerr << "Cannot read file or input too large: " << argv[i] << '\n';
            return 2;
        }
    }
#ifdef PLATO_GENERATED_PARSER
    const BootTree view(p_ParseSource(bytes));
    const auto result = structured ? plato::BootEmit(view.tree) : plato::CoreCompileTree(view.tree);
#else
    const auto source = plato::make_bytes(bytes.data(), static_cast<int32_t>(bytes.size()));
    const auto result = structured ? plato::BootCompile(source) : plato::CoreCompile(source);
#endif
    if (result.Kind == result.Kind_Err) {
        const auto& error = result.As_Err.Error;
        auto input = inputs.front();
        for (const auto& item : inputs)
            if (item.start <= static_cast<size_t>(error.Start)) input = item;
        std::cerr << input.name << " bytes [" << error.Start - input.start << ", " << error.End - input.start
                  << "): expected " << plato::StringToUtf8(error.Expected)
                  << ", found " << plato::StringToUtf8(error.Found) << '\n';
        return 1;
    }
    if (structured) std::cout << "#include \"boot.hpp\"\n";
    std::cout << plato::StringToUtf8(result.As_Ok.Value);
    return std::cout ? 0 : 2;
}
