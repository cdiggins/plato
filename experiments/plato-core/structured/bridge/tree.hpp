#pragma once

#include "plato_types.hpp"
#include "plato_functions.hpp"
#include "parser.cpp"

// The emitter borrows source bytes, UTF-16 strings and arrays. Keep the
// parser result and converted rows together for the lifetime of these views.
struct BootTree {
private:
    const p_SyntaxTree input;
    std::vector<plato::SyntaxToken> tokens;
    std::vector<plato::SyntaxNode> nodes;
    std::vector<plato::SyntaxProblem> problems;

    static plato::String text(const p_String& value)
    {
        return {value.data(), value.size()};
    }

    template<class T>
    static plato::Array<T> rows(const std::vector<T>& values)
    {
        return {values.data(), p_Count(values)};
    }

    plato::SyntaxTree convert()
    {
        tokens.reserve(input.p_Tokens.size());
        for (const auto& t : input.p_Tokens)
            tokens.push_back({text(t.p_Kind), text(t.p_Text), t.p_Start, t.p_End});

        nodes.reserve(input.p_Nodes.size());
        for (const auto& n : input.p_Nodes)
            nodes.push_back({text(n.p_Kind), n.p_First, n.p_Anchor, n.p_Start, n.p_End});

        problems.reserve(input.p_Problems.size());
        for (const auto& p : input.p_Problems)
            problems.push_back({text(p.p_Expected), text(p.p_Found), p.p_Start, p.p_End});

        return {plato::make_bytes(input.p_Source.data(), p_Count(input.p_Source)),
                rows(tokens), rows(nodes), rows(problems)};
    }

public:
    const plato::SyntaxTree tree;

    explicit BootTree(const p_SyntaxTree& source) : BootTree(p_SyntaxTree(source)) {}
    explicit BootTree(p_SyntaxTree&& source) : input(std::move(source)), tree(convert()) {}

    // A copied or relocated wrapper could still point into the old storage.
    BootTree(const BootTree&) = delete;
    BootTree& operator=(const BootTree&) = delete;
};
