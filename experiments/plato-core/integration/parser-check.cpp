#include "plato_types.hpp"
#include "plato_functions.hpp"
#include "parser.cpp"
#include <algorithm>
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

static bool compare(const std::string& input, bool formula, bool valid)
{
    const auto bytes = plato::make_bytes(input.data(), p_Count(input));
    const auto scan = p_ScanSource(input);
    const auto reference = plato::ScanSource(bytes);
    if (!same(scan.p_Tokens, reference.Tokens) || !same(scan.p_Problems, reference.Problems))
        return false;
    const auto tree = formula ? p_ParseFormula(input) : p_ParseSource(input);
    const auto expected = formula ? plato::ParseFormula(bytes) : plato::ParseSource(bytes);
    return tree.p_Source == input && !tree.p_Tokens.empty()
        && (valid ? !tree.p_Nodes.empty() && tree.p_Problems.empty() : !tree.p_Problems.empty())
        && same(tree.p_Tokens, expected.Tokens) && same(tree.p_Nodes, expected.Nodes)
        && same(tree.p_Problems, expected.Problems);
}

int main(int argc, char** argv)
{
    if (argc < 2) return 1;
    for (int i = 1; i < argc; ++i) {
        std::ifstream file(argv[i], std::ios::binary);
        if (!file) return 2;
        const std::string input(std::istreambuf_iterator<char>{file}, {});
        if (!compare(input, false, true)) {
            std::cerr << "source mismatch: " << argv[i] << '\n';
            return 3;
        }
        plato::arena_reset();
    }
    for (const auto& s : {"x + y * z", "a.b(1, 2)[0]", "x ? y : z", "0x2A", "1.25e-3",
                          "\xef\xbb\xbf/*\xf0\x9f\x98\x80*/x", "\"a\\\"b\""})
        if (!compare(s, true, true)) return 4;
    for (const auto& s : {"/*", "1e+", "0x", "x + )", "\xc0\xaf", "\xf0\x9f", "\xed\xa0\x80", "\"open"})
        if (!compare(s, true, false)) return 5;
    if (!compare("library L { F(): Integer => ; G(): Integer => 2; }", false, false)) return 6;
    std::cout << "Scanner and parser agree on " << argc - 1 << " files and expression/error cases\n";
}
