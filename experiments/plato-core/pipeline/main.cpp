#ifdef PLATO_SELF_HOSTED
#include "native.hpp"
#ifdef _WIN32
#include <fcntl.h>
#include <io.h>
#endif
// The structured emitter spells non-ASCII literals as numeric code units.
static std::string narrow(const std::u16string& text)
{
    // The compilation arena has already been released.
    std::string bytes;
    bytes.reserve(text.size());
    for (auto unit : text) bytes.push_back(static_cast<char>(unit & 255));
    return bytes;
}
#else
#include "plato_types.hpp"
#include "plato_functions.hpp"
#ifdef PLATO_GENERATED_PARSER
#include "../structured/bridge/tree.hpp"
#endif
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
#ifdef PLATO_SELF_HOSTED
    const bool closed = argc > 1 && std::string(argv[1]) == "--closed";
    const bool check = argc > 1 && std::string(argv[1]) == "--check";
    if (!structured && !closed && !check) {
        std::cerr << "usage: bootstrap (--structured|--closed|--check) file.plato [more.plato ...]\n";
        return 2;
    }
    const int first = 2;
#else
    const int first = structured ? 2 : 1;
#endif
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
#ifdef PLATO_SELF_HOSTED
    const auto result = boot::compile(bytes, check ? boot::Purpose::Check
        : closed ? boot::Purpose::Closed : boot::Purpose::Structured);
    if (result.index() == 1) {
        const auto& error = std::get<1>(result);
        const auto start = error.start, end = error.end;
#else
#ifdef PLATO_GENERATED_PARSER
    const BootTree view(p_ParseSource(bytes));
    const auto result = structured ? plato::BootEmit(view.tree) : plato::CoreCompileTree(view.tree);
#else
    const auto source = plato::make_bytes(bytes.data(), static_cast<int32_t>(bytes.size()));
    const auto result = structured ? plato::BootCompile(source) : plato::CoreCompile(source);
#endif
    if (result.Kind == result.Kind_Err) {
        const auto& error = result.As_Err.Error;
        const auto start = error.Start, end = error.End;
        const auto expected = plato::StringToUtf8(error.Expected), found = plato::StringToUtf8(error.Found);
#endif
#ifdef PLATO_SELF_HOSTED
        // File spans exclude the joining LF. The program error keeps its
        // absolute byte range so Plato can locate it in the joined tree.
        boot::Arena scope;
        p_List<p_BootDiagnosticFile> files;
        for (size_t i = 0; i < inputs.size(); ++i) {
            const auto limit = i + 1 == inputs.size() ? bytes.size() : inputs[i + 1].start - 1;
            files.items.push_back(p_BootDiagnosticInput(inputs[i].name,
                static_cast<p_Integer>(inputs[i].start), static_cast<p_Integer>(limit)));
        }
        // Text mode would also rewrite newlines inside quoted source.
#ifdef _WIN32
        const bool crlf = _setmode(_fileno(stderr), _O_BINARY) != -1;
#else
        const bool crlf = false;
#endif
        std::cerr << p_BootDiagnosticOutput(bytes, p_Freeze(files),
            p_SyntaxProblem(error.expected, error.found, start, end), crlf);
#else
        size_t index = 0;
        while (index + 1 < inputs.size() && inputs[index + 1].start <= static_cast<size_t>(start)) ++index;
        const auto& input = inputs[index];
        std::cerr << input.name << " bytes [" << start - input.start << ", " << end - input.start
                  << "): expected " << expected << ", found " << found << '\n';
#endif
        return 1;
    }
#ifdef PLATO_SELF_HOSTED
    if (check) return 0;
    std::cout << "#include \"boot.hpp\"\n";
    std::cout << narrow(std::get<0>(result));
#else
    if (structured) std::cout << "#include \"boot.hpp\"\n";
    std::cout << plato::StringToUtf8(result.As_Ok.Value);
#endif
    return std::cout ? 0 : 2;
}
