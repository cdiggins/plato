#include "boot.hpp"
#include <cassert>

template<class F> void expect_bounds(F read)
{
    try { read(); }
    catch (const std::out_of_range&) { return; }
    throw std::logic_error("expected bounds failure");
}

static void check_bytes()
{
    const auto literal = u"a\0b"_plato;
    assert(literal == p_String(u"a\0b", 3));
    auto owned = p_ToText("copied across syntax trees");
    const auto copy = owned;
    assert(owned.data() == copy.data());
    owned = u"replaced"_plato;
    assert(copy == u"copied across syntax trees"_plato);
    p_Bytes bytes;
    for (int i = 0; i < 256; ++i) bytes.push_back(static_cast<char>(i));
    auto text = p_ToText(bytes);
    assert(p_Count(bytes) == 256 && p_Count(text) == 256);
    assert(p_ToBytes(text) == bytes);
    assert(p_ToBytes(p_String{0x141, 0, 0xd83d, 0xde00}) == p_Bytes("A\0=\0", 4));
    assert(p_FromIntegers(p_ArrayOf(-1, 0, 256, 511)) == p_Bytes("\xff\0\0\xff", 4));
    assert(p_FromIntegers({}).empty() && p_ToBytes(u"").empty());
    for (int i = 0; i < 256; ++i) {
        assert(p_At(bytes, i) == i);
        assert(p_ToInteger(p_At(text, i)) == i);
    }
    assert(p_Slice(bytes, -3, 2) == p_Bytes("\0\1", 2));
    assert(p_Slice(bytes, 254, 300) == "\xfe\xff");
    assert(p_Slice(bytes, 65, 68) == "ABC");
    assert(p_Slice(bytes, 4, 2).empty());
    assert(p_Slice(bytes, 256, 300).empty());
    assert(p_Slice(bytes, INT32_MIN, 0).empty());
    expect_bounds([&] { p_At(bytes, -1); });
    expect_bounds([&] { p_At(text, 256); });
}

static void check_arrays()
{
    // Keep the preceding compiler generation's variadic calls usable.
    assert(p_ArrayOf({1}) == p_ArrayOf(1));
    assert(p_ArrayOf({1, 2}) == p_ArrayOf(1, 2));
    assert(p_ArrayOf({u"a"_plato, u"b"_plato}) == p_ArrayOf(u"a"_plato, u"b"_plato));
    assert(p_ArrayOf({p_ArrayOf({1, 2}), p_ArrayOf({3})}) == p_ArrayOf(p_ArrayOf(1, 2), p_ArrayOf(3)));

    struct Node { p_String kind; };
    auto nodes = p_ArrayOf(Node{u"Name"}, Node{u"Method"}, Node{u"File"});
    int visits = 0;
    auto is_method = [&](const auto& node) {
        ++visits;
        return node.kind == u"Method";
    };
    assert(!p_Any(p_Array<Node>{}, is_method) && visits == 0);
    assert(p_Any(nodes, is_method) && visits == 2);
    assert(!p_Any(p_ArrayOf(Node{u"Name"}), is_method) && visits == 3);
}

static void check_builders()
{
    for (int hint : {-1, 0, 2}) {
        auto list = p_ListWithCapacity(p_List<int>(), hint);
        assert(p_Count(list) == 0);
        for (int i = 0; i < 3; ++i) list = p_Add(list, i);
        assert(p_Freeze(list) == p_ArrayOf(0, 1, 2));
    }
    p_Buffer<p_Character> chars(2);
    assert(p_Count(chars) == 2);
    chars = p_Set(chars, 1, p_ToCharacter(65));
    assert(p_FromCharacters(p_Freeze(chars)) == p_String(u"\0A", 2));
    auto integers = p_Freeze(p_Add(p_Add(p_List<int>(), 1), 2));
    assert(integers == p_ArrayOf(1, 2));
    p_List<p_String> names;
    names = p_Add(names, p_String(u"one"));
    names = p_AddRange(names, p_Array<p_String>{u"two", u"three"});
    names = p_Set(names, 0, p_At(names, 1));
    assert(p_Count(names) == 3 && p_At(names, 0) == u"two");
    expect_bounds([&] { names = p_Set(names, 3, p_String()); });
    expect_bounds([&] { p_At(names, -1); });
    auto result = p_Freeze(names);
    assert((result == p_Array<p_String>{u"two", u"two", u"three"}));
    expect_bounds([&] { p_At(result, 3); });

    // Move-only elements catch accidental vector copies on the update path.
    p_List<p_List<p_Integer>> rows;
    for (int i = 0; i < 4096; ++i) {
        p_List<p_Integer> row;
        row = p_Add(row, i);
        rows = p_Add(rows, std::move(row));
    }
    auto values = p_Freeze(rows);
    assert(p_Count(values) == 4096 && p_At(values.back(), 0) == 4095);
}

int main()
{
    p_Result<int, int> ok = p_Ok(4), err = p_Err(9);
    assert(p_ValueOr(ok, 0) == 4 && p_ErrorOr(ok, 0) == 0);
    assert(p_ValueOr(err, 0) == 0 && p_ErrorOr(err, 0) == 9);
    assert(p_MulInt(INT32_MAX, 2) == -2);
    assert(p_DivInt(-7, 3) == -2 && p_RemInt(-7, 3) == -1);
    using Binary = p_Integer (*)(p_Integer, p_Integer);
    for (Binary op : std::initializer_list<Binary>{p_DivInt, p_RemInt}) {
        try { op(INT32_MIN, -1); return 1; }
        catch (const std::overflow_error&) {}
        try { op(1, 0); return 1; }
        catch (const std::domain_error&) {}
    }
    assert(p_AddInt(INT32_MAX, 1) == INT32_MIN);
    assert(p_SubInt(INT32_MIN, 1) == INT32_MAX);
    assert(p_SubInt(0, INT32_MIN) == INT32_MIN);
    assert(p_Between(0, 0, 1) && p_Between(1, 0, 1));
    assert(!p_Between(-1, 0, 1) && !p_Between(2, 0, 1));
    check_bytes();
    check_arrays();
    check_builders();
}
