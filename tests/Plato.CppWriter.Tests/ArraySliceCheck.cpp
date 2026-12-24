// Native check of the Array sub-ranges (plato-brep TKT-1301). Built by ArraySliceTests. The reference is the Plato body
// of each function in primitives.library.plato: a MapRange over the window, which faults on the first read outside xs.
// PLATO_ASSERT records instead of aborting, so one program sees both the fault a debug build raises and the view a
// release build returns.
static bool faulted = false;
#define PLATO_ASSERT(c) ((c) ? (void)0 : (void)(faulted = true))
#include "plato_cpu.hpp"
#include <cstdio>
#include <limits>

static const int32_t five_values[] = { 10, 11, 12, 13, 14 };
static const int32_t five_count = 5;
static int failures = 0;

// got must be the window [from, exclusiveTo) of five_values: empty when the range is empty or reversed, a fault when it
// reads outside, and in every case a view inside the storage.
static void check(const char* name, plato::Array<int32_t> got, int64_t from, int64_t exclusiveTo)
{
    const bool empty = exclusiveTo <= from;
    const bool outside = !empty && (from < 0 || exclusiveTo > five_count);
    bool ok = faulted == outside && got.has_value && got.count >= 0;
    if (got.count > 0)
        ok = ok && got.data >= five_values && got.data + got.count <= five_values + five_count;
    if (!outside)
    {
        ok = ok && got.count == (empty ? 0 : exclusiveTo - from);
        for (int32_t i = 0; ok && i < got.count; i++)
            ok = got.data[i] == five_values[from + i];
    }
    if (!ok)
    {
        std::printf("FAIL %s [%lld, %lld): count %d, faulted %d\n", name, static_cast<long long>(from), static_cast<long long>(exclusiveTo), got.count, faulted);
        failures++;
    }
    faulted = false;
}

int main()
{
    const plato::Array<int32_t> xs(five_values, five_count);
    for (int32_t from = -2; from <= five_count + 2; from++)
        for (int32_t to = -2; to <= five_count + 2; to++)
            check("Slice", plato::Slice(xs, from, to), from, to);
    for (int32_t n = -2; n <= five_count + 2; n++)
    {
        check("Take", plato::Take(xs, n), 0, n);
        check("Skip", plato::Skip(xs, n), n, five_count);
    }
    const int32_t lowest = std::numeric_limits<int32_t>::min(), highest = std::numeric_limits<int32_t>::max();
    check("Slice", plato::Slice(xs, 1, highest), 1, highest);
    check("Slice", plato::Slice(xs, lowest, highest), lowest, highest);
    check("Slice", plato::Slice(xs, highest, lowest), highest, lowest);
    const plato::Array<int32_t> none = plato::make_array_empty<int32_t>();
    const plato::Array<int32_t> slice_of_none = plato::Slice(none, 0, 0);
    if (slice_of_none.count != 0 || faulted) { std::printf("FAIL Slice of the empty array\n"); failures++; }
    return failures == 0 ? 0 : 1;
}
