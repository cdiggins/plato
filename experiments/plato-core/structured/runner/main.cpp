#include "parser.cpp"
#include <filesystem>
#include <fstream>
#include <iostream>

namespace {
void quoted(const p_String& text)
{
    // Escaping one UTF-16 unit at a time preserves surrogate pairs in JSON.
    constexpr char hex[] = "0123456789abcdef";
    std::cout << '"';
    for (char16_t c : text) {
        if (c >= 32 && c < 127 && c != '"' && c != '\\')
            std::cout << static_cast<char>(c);
        else
            std::cout << "\\u" << hex[c >> 12] << hex[(c >> 8) & 15]
                      << hex[(c >> 4) & 15] << hex[c & 15];
    }
    std::cout << '"';
}

void fields(const p_SyntaxToken& token)
{
    std::cout << "\"kind\":";
    quoted(token.p_Kind);
    std::cout << ",\"text\":";
    quoted(token.p_Text);
}

void fields(const p_SyntaxNode& node)
{
    std::cout << "\"kind\":";
    quoted(node.p_Kind);
    std::cout << ",\"first\":" << node.p_First << ",\"anchor\":" << node.p_Anchor;
}

void fields(const p_SyntaxProblem& problem)
{
    std::cout << "\"expected\":";
    quoted(problem.p_Expected);
    std::cout << ",\"found\":";
    quoted(problem.p_Found);
}

template<class T> void rows(const p_Array<T>& values)
{
    std::cout << '[';
    bool first = true;
    for (const auto& value : values) {
        if (!first) std::cout << ',';
        first = false;
        std::cout << '{';
        fields(value);
        std::cout << ",\"start\":" << value.p_Start << ",\"end\":" << value.p_End << '}';
    }
    std::cout << ']';
}

int parse(const std::filesystem::path& path, bool formula)
{
    std::ifstream file(path, std::ios::binary | std::ios::ate);
    const std::streamoff size = file.tellg();
    if (size < 0 || size > INT32_MAX)
        throw std::runtime_error("Cannot open file or file exceeds the parser's 32-bit byte range");
    p_Bytes bytes(static_cast<std::size_t>(size), '\0');
    if (!file.seekg(0).read(bytes.data(), size))
        throw std::runtime_error("Cannot read input file");

    const auto tree = formula ? p_ParseFormula(bytes) : p_ParseSource(bytes);
    std::cout << "{\"tokens\":";
    rows(tree.p_Tokens);
    std::cout << ",\"nodes\":";
    rows(tree.p_Nodes);
    std::cout << ",\"problems\":";
    rows(tree.p_Problems);
    std::cout << "}\n" << std::flush;
    if (!std::cout) throw std::runtime_error("Cannot write JSON");
    return tree.p_Problems.empty() ? 0 : 1;
}
} // namespace

#ifdef _WIN32
int wmain(int argc, wchar_t** argv)
#else
int main(int argc, char** argv)
#endif
{
    try {
        const bool formula = argc > 1 && std::filesystem::path(argv[1]) == "--formula";
        if (argc != (formula ? 3 : 2)) {
            std::cerr << "Usage: parser [--formula] file.plato\n";
            return 2;
        }
        std::ios::sync_with_stdio(false);
        return parse(argv[argc - 1], formula);
    }
    catch (const std::exception& error) {
        std::cerr << "parser: " << error.what() << '\n';
        return 2;
    }
}
