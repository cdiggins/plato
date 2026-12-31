#include "tree.hpp"
#include <type_traits>

static_assert(!std::is_copy_constructible_v<BootTree>);
static_assert(!std::is_move_constructible_v<BootTree>);

int main()
{
    // Alter a parsed name. Reparsing the bytes would restore the old name.
    auto parsed = p_ParseSource("library L { Old(): Integer => 42; }");
    parsed.p_Tokens.at(3).p_Text = u"New";
    const BootTree renamed(parsed);
    parsed = p_ParseSource("");
    const auto result = plato::BootEmit(renamed.tree);
    if (result.Kind != result.Kind_Ok || plato::StringToUtf8(result.As_Ok.Value).find("p_New()") == std::string::npos)
        return 1;

    // A temporary parser result can contain inline strings and embedded NULs.
    const BootTree formula(p_ParseFormula(std::string("/*\0*/x + y", 10)));
    const auto& tree = formula.tree;
    if (tree.Source.count != 10 || tree.Source.data[2] != 0 || tree.Source.data[5] != 'x'
        || tree.Tokens.count != 4 || tree.Nodes.count != 3 || tree.Problems.count != 0)
        return 2;
    const auto& plus = tree.Tokens[1];
    if (plus.Kind != u"mark" || plus.Text != u"+" || plus.Start != 7 || plus.End != 8)
        return 3;
    const auto& binary = tree.Nodes[2];
    if (binary.Kind != u"Binary" || binary.First != 0 || binary.Anchor != 1
        || binary.Start != 5 || binary.End != 10)
        return 4;

    const BootTree invalid(p_ParseSource("x\xff"));
    const auto error = plato::BootEmit(invalid.tree);
    if (error.Kind != error.Kind_Err || invalid.tree.Nodes.count != 0
        || error.As_Err.Error.Expected != u"UTF-8" || error.As_Err.Error.Found != u"invalid byte sequence"
        || error.As_Err.Error.Start != 1 || error.As_Err.Error.End != 2)
        return 5;
    return 0;
}
