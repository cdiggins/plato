#include "plato_types.hpp"
#include "plato_functions.hpp"
#include "parser.cpp"
#include <algorithm>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <iterator>

static bool same(const p_String& a, plato::String b)
{
    return a.size() == b.size() && (a.empty() || std::equal(a.begin(), a.end(), b.data()));
}

static bool same(const p_SyntaxToken& a, const plato::SyntaxToken& b)
{
    return same(a.p_Kind, b.Kind) && same(a.p_Text, b.Text)
        && a.p_Start == b.Start && a.p_End == b.End;
}

static bool same(const p_SyntaxNode& a, const plato::SyntaxNode& b)
{
    return same(a.p_Kind, b.Kind) && a.p_First == b.First && a.p_Anchor == b.Anchor
        && a.p_Start == b.Start && a.p_End == b.End;
}

static bool same(const p_SyntaxProblem& a, const plato::SyntaxProblem& b)
{
    return same(a.p_Expected, b.Expected) && same(a.p_Found, b.Found)
        && a.p_Start == b.Start && a.p_End == b.End;
}

template<class T, class U>
static bool same(const std::vector<T>& a, const plato::Array<U>& b)
{
    if (p_Count(a) != b.count) return false;
    for (int i = 0; i < b.count; ++i)
        if (!same(a[i], b[i])) {
            std::cerr << "first differing row " << i << '\n';
            return false;
        }
    return true;
}

static bool compare(const std::string& input, bool formula, bool valid, int node_count = -1, int root_anchor = -1)
{
    plato::arena_reset();
    const auto bytes = plato::make_bytes(input.data(), p_Count(input));
    const auto scan = p_ScanSource(input);
    const auto reference = plato::ScanSource(bytes);
    if (!same(scan.p_Tokens, reference.Tokens) || !same(scan.p_Problems, reference.Problems))
        return false;
    const auto tree = formula ? p_ParseFormula(input) : p_ParseSource(input);
    const auto expected = formula ? plato::ParseFormula(bytes) : plato::ParseSource(bytes);
    return tree.p_Source == input && expected.Source.count == bytes.count
        && std::equal(bytes.data, bytes.data + bytes.count, expected.Source.data)
        && !tree.p_Tokens.empty()
        && (valid ? !tree.p_Nodes.empty() && tree.p_Problems.empty() : !tree.p_Problems.empty())
        && (node_count < 0 || p_Count(tree.p_Nodes) == node_count)
        && (root_anchor < 0 || tree.p_Nodes.back().p_Anchor == root_anchor)
        && same(tree.p_Tokens, expected.Tokens) && same(tree.p_Nodes, expected.Nodes)
        && same(tree.p_Problems, expected.Problems);
}

static bool stress()
{
    constexpr int depth = 2048;
    const auto nested = std::string(depth, '(') + "x" + std::string(depth, ')');
    if (!compare(nested, true, true, depth + 1)) {
        std::cerr << "nested groups mismatch\n";
        return false;
    }
    std::string chain = "x";
    for (int i = 0; i < depth; ++i) chain += "-x";
    if (!compare(chain, true, true, 2 * depth + 1, 2 * depth - 1)) {
        std::cerr << "subtraction chain mismatch\n";
        return false;
    }

    // For ties the second operator is the root because binary operations associate left.
    struct Operator { const char* text; int precedence; };
    const Operator ops[] = {
        {"||", 3}, {"&&", 4}, {"|", 5}, {"^", 6}, {"&", 7}, {"==", 8}, {"!=", 8},
        {"<", 9}, {">", 9}, {"<=", 9}, {">=", 9}, {"+", 10}, {"-", 10},
        {"*", 11}, {"/", 11}, {"%", 11}
    };
    for (auto left : ops) for (auto right : ops) {
        const auto expression = std::string("x ") + left.text + " y " + right.text + " z";
        const int root = left.precedence < right.precedence ? 1 : 3;
        if (!compare(expression, true, true, 5, root)) {
            std::cerr << "operator mismatch: " << expression << '\n';
            return false;
        }
    }
    return true;
}

int main(int argc, char** argv)
{
    if (argc < 2) return 1;
    namespace fs = std::filesystem;
    std::vector<fs::path> files;
    const bool corpus = std::string(argv[1]) == "--corpus";
    if (corpus) {
        if (argc != 3) return 1;
        try {
            for (const auto& entry : fs::directory_iterator(argv[2]))
                if (entry.is_regular_file() && entry.path().extension() == ".plato")
                    files.push_back(entry.path());
        } catch (const fs::filesystem_error& error) {
            std::cerr << error.what() << '\n';
            return 2;
        }
        if (files.empty()) {
            std::cerr << "no Plato files in " << argv[2] << '\n';
            return 2;
        }
        std::sort(files.begin(), files.end());
    } else {
        for (int i = 1; i < argc; ++i) files.emplace_back(argv[i]);
    }
    for (const auto& path : files) {
        std::ifstream file(path, std::ios::binary);
        if (!file) return 2;
        const std::string input(std::istreambuf_iterator<char>{file}, {});
        if (!compare(input, false, true)) {
            std::cerr << "source mismatch: " << path << '\n';
            return 3;
        }
    }
    for (const auto& s : {"x + y * z", "a.b(1, 2)[0]", "x ? y : z", "0x2A", "1.25e-3",
                          "\xef\xbb\xbf/*\xf0\x9f\x98\x80*/x", "\"a\\\"b\""})
        if (!compare(s, true, true)) return 4;
    for (const auto& s : {"/*", "1e+", "0x", "x + )", "\xc0\xaf", "\xf0\x9f", "\xed\xa0\x80", "\"open"})
        if (!compare(s, true, false)) return 5;
    if (!compare("library L { F(): Integer => ; G(): Integer => 2; }", false, false)) return 6;
    if (!stress()) return 7;
    std::cout << "Scanner and parser agree on " << files.size()
        << " files, deep expressions, operator pairs and error cases\n";
}
