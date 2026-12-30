// Native check of ParallelMapRange (prelude/plato_parallel.hpp): the contract, the three decision functions, the
// arena hand-over, and the measured cost where it does not help. Built and run by ParallelMapTests.
// Usage: parallel.exe [threads]. Prints "ok" and exits 0, or the failed checks and exits 1.
#include "plato_cpu.hpp"
#include "plato_threads.hpp"
#include <cstring>
#include <algorithm>
#include <cstdio>
#include <cstdlib>
#include <mutex>
#include <new>
#include <stdexcept>
#include <thread>

using namespace plato;

static int g_failures = 0;
#define CHECK(c) do { if (!(c)) { ++g_failures; std::printf("FAILED %s:%d: %s\n", __FILE__, __LINE__, #c); } } while (0)

// While set, operator new fails on this thread.
static thread_local bool g_new_fails = false;
void* operator new(std::size_t n)
{
    if (!g_new_fails)
        if (void* p = std::malloc(n ? n : 1)) return p;
    throw std::bad_alloc();
}
void operator delete(void* p) noexcept { std::free(p); }
void operator delete(void* p, std::size_t) noexcept { std::free(p); }

static int64_t now_ns() { return parallel_detail::now_ns(); }

// Busy work of a stated length, so a row's cost does not depend on the scheduler.
static double spin_ns(int64_t ns)
{
    const int64_t end = now_ns() + ns;
    double x = 1.0;
    while (now_ns() < end) x = x * 1.0000001 + 1e-9;
    return x;
}

static int block_count()
{
    int n = 0;
    for (ArenaBlock* b = arena_state().head; b; b = b->next) ++n;
    return n;
}

// A policy that goes parallel after the first row whatever it cost, one row per claim.
static ParallelPolicy forced()
{
    ParallelPolicy p;
    p.probe_ns = 0;
    p.grain_ns = 0;
    p.claim_ns = 0;
    return p;
}

static void test_plan()
{
    const ParallelPolicy p;
    // Too little work for a second thread: 10 rows of 1 us.
    CHECK(PlanParallel(10, 1000.0, 22, p).participants == 1);
    // 1,000 rows of 10 us are 10 ms: every thread.
    const ParallelPlan a = PlanParallel(1000, 10000.0, 22, p);
    CHECK(a.participants == 22);
    CHECK(a.chunk == 5);            // 1000 / (22 * 8) = 5 rows, 50 us a claim
    // 300 us of work are worth three threads, not twenty-two.
    CHECK(PlanParallel(30, 10000.0, 22, p).participants == 3);
    // Never more threads than rows.
    CHECK(PlanParallel(4, 1e7, 22, p).participants == 4);
    CHECK(PlanParallel(4, 1e7, 22, p).chunk == 1);
    // 100,000 rows of 100 ns, 10 ms: the claim is the larger of the even share and chunk_ns of work.
    const ParallelPlan b = PlanParallel(100000, 100.0, 22, p);
    CHECK(b.participants == 22);
    CHECK(b.chunk == 500);          // claim_ns of work, under the cap of 100000 / (22 * 8) = 568
    // 20,000 rows of 10 ns, 200 us: two threads, and the cap of 20000 / (2 * 8) is under claim_ns of work.
    const ParallelPlan d = PlanParallel(20000, 10.0, 22, p);
    CHECK(d.participants == 2);
    CHECK(d.chunk == 1250);
    CHECK(PlanParallel(100000, 1.0, 22, p).participants == 1);   // 100 us in all
    // Degenerate arguments are serial.
    CHECK(PlanParallel(1, 1e9, 22, p).participants == 1);
    CHECK(PlanParallel(100, 1e9, 1, p).participants == 1);
    CHECK(PlanParallel(100, -5.0, 22, p).participants == 1);
    // grain 0: every thread, whatever the rows cost.
    ParallelPolicy all = p;
    all.grain_ns = 0;
    CHECK(PlanParallel(100, 0.0, 22, all).participants == 22);
    // The estimate is the larger of the window's mean and its last row.
    CHECK(EstimateRowNs(1000.0, 10, 100.0) == 100.0);
    CHECK(EstimateRowNs(200000.0, 601, 199000.0) == 199000.0);
    CHECK(EstimateRowNs(1000.0, 10, 5.0) == 100.0);
    CHECK(EstimateRowNs(0.0, 0, 0.0) == 0.0);
    // No claim takes more than a 1 / (threads * 8) share of what is left, and never less than one row.
    CHECK(GuidedCap(6400, 8, p) == 100);
    CHECK(GuidedCap(128, 8, p) == 2);
    CHECK(GuidedCap(63, 8, p) == 1);
    CHECK(GuidedCap(0, 8, p) == 1);
    // A claim that took claim_ns keeps its size; a short one doubles; a long one shrinks in proportion, to one at least.
    CHECK(NextClaim(100, 50000.0, p) == 100);
    CHECK(NextClaim(100, 1000.0, p) == 200);
    CHECK(NextClaim(100, 0.0, p) == 200);
    CHECK(NextClaim(100, 500000.0, p) == 10);
    CHECK(NextClaim(4, 12800000.0, p) == 1);
    CHECK(NextClaim(0, 50000.0, p) == 1);
    CHECK(NextClaim(100, 1.0, all) == 200);
    ParallelPolicy single = p;
    single.claim_ns = 0;
    CHECK(NextClaim(100, 1.0, single) == 1);
    CHECK(PlanParallel(1000, 10.0, 22, all).chunk == 5);
}

static void test_equals_map_range(const ParallelExecutor& ex)
{
    const int sizes[] = { -3, 0, 1, 2, 7, 1000, 100000 };
    for (int n : sizes)
    {
        auto f = [](int32_t i) { return i * 31 + 7; };
        const Array<int32_t> want = MapRange(n, f);
        ParallelStats stats;
        const Array<int32_t> got = ParallelMapRangeOn(ex, forced(), n, f, &stats);
        CHECK(got.count == want.count);
        CHECK(got.has_value == want.has_value);
        bool same = true;
        for (int i = 0; i < want.count; ++i) same = same && got[i] == want[i];
        CHECK(same);
        if (n >= 3) CHECK(stats.participants > 1);
        if (n < 2) CHECK(stats.participants == 1);
    }
}

static void test_each_row_once(const ParallelExecutor& ex)
{
    const int n = 50000;
    std::vector<std::atomic<int>> hits(n);
    const auto got = ParallelMapRangeOn(ex, forced(), n, [&](int32_t i) { hits[i].fetch_add(1); return i; });
    bool once = true, placed = true;
    for (int i = 0; i < n; ++i) { once = once && hits[i].load() == 1; placed = placed && got[i] == i; }
    CHECK(once);
    CHECK(placed);
}

// Rows that allocate: the arrays they return are in the caller's arena afterwards and leave with a rollback.
static void test_rows_allocate(const ParallelExecutor& ex)
{
    const int n = 4000;
    // After row 0, the caller's rows wait until another thread has run one: the hand-over is exercised on every run.
    const std::thread::id callerId = std::this_thread::get_id();
    std::atomic<int> foreign{ 0 };
    auto row = [&](int32_t i) {
        if (std::this_thread::get_id() != callerId) foreign.fetch_add(1);
        else while (i > 0 && foreign.load() == 0) std::this_thread::yield();
        return MapRange(i % 17, [i](int32_t j) { return i * 1000 + j; });
    };
    const ArenaMark mark = arena_mark();
    const size_t before = arena_bytes();
    ParallelStats stats;
    const auto got = ParallelMapRangeOn(ex, forced(), n, row, &stats);
    bool same = true;
    for (int i = 0; i < n; ++i)
    {
        same = same && got[i].count == i % 17;
        for (int j = 0; j < got[i].count; ++j) same = same && got[i][j] == i * 1000 + j;
    }
    CHECK(same);
    CHECK(stats.participants > 1);
    CHECK(foreign.load() > 0);
    CHECK(stats.adopted_bytes > 0);
    // Whatever other threads allocated is now counted on the caller.
    size_t payload = 0;
    for (int i = 0; i < n; ++i) payload += ((static_cast<size_t>(i % 17) * sizeof(int32_t)) + 15) & ~size_t(15);
    CHECK(arena_bytes() - before >= payload);
    // The caller can go on allocating, and what it allocates does not overlap the rows.
    const Array<int32_t> later = MapRange(1000, [](int32_t i) { return -i; });
    bool intact = true;
    for (int i = 0; i < n; ++i)
        for (int j = 0; j < got[i].count; ++j) intact = intact && got[i][j] == i * 1000 + j;
    for (int i = 0; i < 1000; ++i) intact = intact && later[i] == -i;
    CHECK(intact);
    arena_rollback(mark);
    CHECK(arena_bytes() == before);
    // What allocation relies on, and what lets a rollback stop at the current block: nothing after it is in use.
    auto spares_empty = [] {
        const ArenaState& a = arena_state();
        for (ArenaBlock* b = a.cur ? a.cur->next : a.head; b; b = b->next)
            if (b->used != 0) return false;
        return true;
    };
    CHECK(spares_empty());
    {
        const auto again = ParallelMapRangeOn(ex, forced(), n, row);
        CHECK(spares_empty());          // straight after the hand-over, before any rollback
        // A mark taken after the call rolls back to it and leaves the rows alone.
        const ArenaMark inner = arena_mark();
        MapRange(50000, [](int32_t i) { return i; });
        arena_rollback(inner);
        bool kept = true;
        for (int i = 0; i < n && kept; ++i)
            for (int j = 0; j < again[i].count; ++j)
                if (again[i][j] != i * 1000 + j) { kept = false; break; }
        CHECK(kept);
        arena_rollback(mark);
        CHECK(spares_empty());
        foreign.store(0);
    }
    // Repeated calls reuse the blocks earlier calls brought: what the chain holds stays within what every thread
    // would need if it ran all the rows alone, however the rows fall among the threads from call to call.
    auto capacity = [] { size_t c = 0; for (ArenaBlock* b = arena_state().head; b; b = b->next) c += b->cap; return c; };
    const size_t capacity0 = capacity();
    size_t capacity30 = 0;
    for (int round = 0; round < 60; ++round)
    {
        foreign.store(0);
        const auto again = ParallelMapRangeOn(ex, forced(), n, row);
        CHECK(again[n - 1].count == (n - 1) % 17);
        arena_rollback(mark);
        if (round == 29) capacity30 = capacity();
    }
    const size_t bound = static_cast<size_t>(ex.threads + 1) * 2 * (payload + 2 * parallel_detail::first_block);
    CHECK(capacity() <= capacity0 + bound);
    std::printf("  rows allocate: %d participants, %lld bytes in %d blocks adopted; chain capacity %zu KB, after 30 calls %zu KB, after 60 calls %zu KB in %d blocks\n",
        stats.participants, static_cast<long long>(stats.adopted_bytes), stats.adopted_blocks, capacity0 >> 10, capacity30 >> 10, capacity() >> 10, block_count());
}

static std::atomic<int> g_live{ 0 };
struct Counted
{
    int value = 0;
    Counted() { g_live.fetch_add(1); }
    Counted(const Counted& o) : value(o.value) { g_live.fetch_add(1); }
    Counted& operator=(const Counted&) = default;
    ~Counted() { g_live.fetch_sub(1); }
};

// Rows that allocate values with destructors on other threads: each is destroyed once, by the caller's rollback.
static void test_cleanups(const ParallelExecutor& ex)
{
    const int n = 2000;
    const ArenaMark mark = arena_mark();
    const int before = g_live.load();
    const auto got = ParallelMapRangeOn(ex, forced(), n, [](int32_t i) {
        Counted* c = arena_alloc<Counted>(3);
        c[2].value = i;
        return Array<Counted>{ c, 3 };
    });
    bool same = true;
    for (int i = 0; i < n; ++i) same = same && got[i][2].value == i;
    CHECK(same);
    CHECK(g_live.load() - before == 3 * n);
    arena_rollback(mark);
    CHECK(g_live.load() == before);
}

// A call made from a row stays on that row's thread, and its rows still come back to the outer caller.
static void test_nested(const ParallelExecutor& ex)
{
    const int n = 300;
    std::atomic<int> innerParallel{ 0 };
    const ArenaMark mark = arena_mark();
    const auto got = ParallelMapRangeOn(ex, forced(), n, [&](int32_t i) {
        ParallelStats inner;
        const auto row = ParallelMapRangeOn(ex, forced(), 40, [i](int32_t j) { return i + j; }, &inner);
        if (inner.participants > 1) innerParallel.fetch_add(1);
        return row;
    });
    bool same = true;
    for (int i = 0; i < n; ++i)
        for (int j = 0; j < 40; ++j) same = same && got[i].count == 40 && got[i][j] == i + j;
    CHECK(same);
    // Row 0 ran on the caller before any thread was asked, so its inner call was free to go parallel; no other was.
    CHECK(innerParallel.load() <= 1);
    CHECK(parallel_depth == 0);
    arena_rollback(mark);
}

// Calls f(slot) at the same time on every thread of the executor.
template <class F>
static void on_every_thread(const ParallelExecutor& ex, F f)
{
    struct Context { F* f; std::atomic<int> arrived; int threads; } context{ &f, { 0 }, ex.threads };
    ex.run(ex.self, ex.threads, [](void* p, int slot) {
        Context& c = *static_cast<Context*>(p);
        // No thread leaves before all have come, so none takes two slots.
        c.arrived.fetch_add(1);
        while (c.arrived.load() < c.threads) std::this_thread::yield();
        (*c.f)(slot);
    }, &context);
}

// What a thread allocated in its own arena before the rows ran, and what that arena counted.
struct Before { Array<int32_t> values; size_t bytes; int blocks; };
static thread_local Before g_before;

// Rows that throw, on the threads or on the caller: the exception arrives, every thread keeps its own arena with what it
// had allocated, and what the rows allocated is destroyed once.
static void test_throws(const ParallelExecutor& ex, bool onCaller)
{
    const std::thread::id callerId = std::this_thread::get_id();
    const ArenaMark mark = arena_mark();
    const int live = g_live.load();
    std::atomic<int> threadsRead{ 0 };
    on_every_thread(ex, [](int slot) {
        const auto values = MapRange(1000, [slot](int32_t i) { return slot * 10000 + i; });
        g_before = Before{ values, arena_bytes(), block_count() };
    });
    for (int round = 0; round < 20; ++round)
    {
        std::atomic<int> foreign{ 0 };
        std::atomic<bool> callerThrows{ false };
        bool caught = false;
        try
        {
            ParallelMapRangeOn(ex, forced(), 1000, [&](int32_t i) {
                Counted* c = arena_alloc<Counted>(3);
                const bool caller = std::this_thread::get_id() == callerId;
                if (!caller) foreign.fetch_add(1);
                // After row 0, the caller's rows wait until another thread has one, and if the caller is to throw, the other
                // rows wait for that: neither side can run out of rows before the other has had one.
                if (caller) while (i > 0 && foreign.load() == 0) std::this_thread::yield();
                if (caller && i > 0) callerThrows = onCaller;
                if (!caller) while (onCaller && !callerThrows.load()) std::this_thread::yield();
                if (i > 0 && caller == onCaller) throw std::runtime_error("row");
                return Array<Counted>{ c, 3 };
            });
        }
        catch (const std::runtime_error&) { caught = true; }
        CHECK(caught);
        CHECK(foreign.load() > 0);
        CHECK(parallel_depth == 0);
    }
    std::atomic<bool> kept{ true };
    on_every_thread(ex, [&](int) {
        const Before& b = g_before;
        bool same = std::this_thread::get_id() == callerId || (arena_bytes() == b.bytes && block_count() == b.blocks);
        for (int i = 0; i < 1000; ++i) same = same && b.values[i] == b.values[0] + i;
        // The arena still works: a new array does not overlap the old one.
        const auto later = MapRange(1000, [](int32_t i) { return -i; });
        for (int i = 0; i < 1000; ++i) same = same && later[i] == -i && b.values[i] == b.values[0] + i;
        if (!same) kept = false;
        threadsRead.fetch_add(1);
    });
    CHECK(kept.load());
    CHECK(threadsRead.load() == ex.threads);
    arena_rollback(mark);
    CHECK(g_live.load() == live);
    // The executor goes on working.
    CHECK(ParallelMapRangeOn(ex, forced(), 1000, [](int32_t i) { return i; })[999] == 999);
}

// A row that throws ends the call: the threads finish the rows they have claimed and take no others.
static void test_throw_ends_claims(const ParallelExecutor& ex)
{
    std::atomic<int> ran{ 0 };
    std::atomic<bool> threw{ false };
    const ArenaMark mark = arena_mark();
    try
    {
        ParallelMapRangeOn(ex, forced(), 100000, [&](int32_t i) {
            ran.fetch_add(1);
            if (i == 1) { threw = true; throw std::runtime_error("row"); }
            // Nobody finishes a row before the throw, and a row lasts long enough for the thrower to unwind.
            while (i > 0 && !threw.load()) std::this_thread::yield();
            if (i > 0) spin_ns(100000);
            return i;
        });
    }
    catch (const std::runtime_error&) {}
    CHECK(threw.load());
    CHECK(ran.load() < 50000);
    arena_rollback(mark);
}

// No room for the cleanups: nothing changes hands, so each block and each value keeps one owner.
static void test_adopt_without_memory()
{
    const int live = g_live.load();
    {
        ArenaState into, from;
        {
            ArenaExchange exchange(arena_state(), from);
            arena_alloc<Counted>(3);
        }
        ArenaBlock* const head = from.head;
        const size_t bytes = from.bytes;
        bool caught = false;
        g_new_fails = true;
        try { arena_adopt(into, from); }
        catch (const std::bad_alloc&) { caught = true; }
        g_new_fails = false;
        CHECK(caught);
        CHECK(into.head == nullptr && into.bytes == 0 && into.cleanups.empty());
        CHECK(head != nullptr && from.head == head && from.bytes == bytes && from.cleanups.size() == 1);
        CHECK(arena_adopt(into, from) == 1);
        CHECK(into.head == head && from.head == nullptr && from.cleanups.empty());
        CHECK(g_live.load() - live == 3);
    }
    CHECK(g_live.load() == live);
}

// Whether the chain is as allocation, hand-over and rollback rely on: no block twice, `tail` last, `prev` before `cur`,
// nothing in use after `cur`, and what the blocks use is what the arena counts.
static bool chain_holds(const ArenaState& a)
{
    bool past = false, met = a.cur == nullptr;
    const ArenaBlock* before = nullptr;
    int count = 0;
    size_t used = 0;
    for (const ArenaBlock* b = a.head; b; before = b, b = b->next)
    {
        if (++count > 100000 || (past && b->used != 0)) return false;
        used += b->used;
        if (b == a.cur)
        {
            if (a.prev != before) return false;
            past = met = true;
        }
    }
    return met && a.tail == before && used == a.bytes;
}

static int blocks_of(const ArenaState& a)
{
    int count = 0;
    for (const ArenaBlock* b = a.head; b; b = b->next) ++count;
    return count;
}

// Allocations, hand-overs, marks and rollbacks in random order, from an arena without blocks: what is still allocated keeps
// its bytes, the chain holds, and only an allocation adds a block.
static void test_random_hand_overs()
{
    struct Piece { unsigned char* at; int32_t count; unsigned char value; };
    struct Level { ArenaMark mark; size_t pieces; };
    uint32_t seed = 1;
    const auto below = [&seed](uint32_t n) { seed = seed * 1664525u + 1013904223u; return (seed >> 8) % n; };
    ArenaState fresh;
    ArenaExchange with(arena_state(), fresh);
    std::vector<Piece> pieces;
    unsigned char value = 0;
    const int live = g_live.load();
    std::vector<int> counted{ 0 };   // values with destructors allocated up to each level
    int cleanups = 0;
    const auto allocate = [&](int32_t count) {
        auto* at = arena_alloc<unsigned char>(count);
        std::memset(at, ++value, static_cast<size_t>(count));
        pieces.push_back({ at, count, value });
        if (below(4) == 0) { arena_alloc<Counted>(1); ++cleanups; }
    };
    bool chain = true, kept = true, returned = true, conserved = true;
    const auto fill = [&](ArenaState& slot) {
        ArenaExchange exchange(arena_state(), slot);
        for (uint32_t i = below(4); i > 0; --i) allocate(static_cast<int32_t>(1 + below(50000)));
    };
    const ArenaMark start = arena_mark();
    std::vector<Level> levels{ { start, 0 } };
    ArenaState slots[2];   // kept from one hand-over to the next: an emptied arena is as good as a new one
    for (int step = 0; step < 20000; ++step)
    {
        const uint32_t what = below(10);
        if (what < 4) allocate(static_cast<int32_t>(1 + below(below(20) == 0 ? 400000 : 3000)));
        else if (what < 7)
        {
            slots[0].next_block = slots[1].next_block = parallel_detail::first_block;
            if (below(2)) arena_lend_spares(arena_state(), slots, 2);
            for (auto& slot : slots)
            {
                fill(slot);
                if (below(4) == 0)
                {
                    ArenaState inner;
                    inner.next_block = parallel_detail::first_block;
                    fill(inner);
                    arena_adopt(slot, inner);
                }
                chain = chain && chain_holds(slot);
                ArenaExchange exchange(arena_state(), slot);
                const ArenaMark mark = arena_mark();
                const size_t bytes = arena_bytes();
                arena_alloc<unsigned char>(static_cast<int32_t>(1 + below(100000)));
                arena_rollback(mark);
                returned = returned && arena_bytes() == bytes;
            }
            for (auto& slot : slots)
            {
                const int blocks = blocks_of(arena_state()) + blocks_of(slot);
                arena_adopt(arena_state(), slot);
                conserved = conserved && blocks_of(arena_state()) == blocks && blocks_of(slot) == 0;
            }
        }
        else if (what < 9) { levels.push_back({ arena_mark(), pieces.size() }); counted.push_back(cleanups); }
        else
        {
            size_t to = below(4) == 0 ? below(static_cast<uint32_t>(levels.size())) : levels.size() - 1;
            if (pieces.size() > 400) to = 0;
            const int blocks = blocks_of(arena_state());
            arena_rollback(levels[to].mark);
            conserved = conserved && blocks_of(arena_state()) == blocks;
            returned = returned && arena_bytes() == levels[to].mark.bytes && g_live.load() - live == counted[to];
            cleanups = counted[to];
            pieces.resize(levels[to].pieces);
            levels.resize(to + 1);
            counted.resize(to + 1);
        }
        chain = chain && chain_holds(arena_state());
        for (const auto& piece : pieces)
            kept = kept && piece.at[0] == piece.value && piece.at[piece.count / 2] == piece.value && piece.at[piece.count - 1] == piece.value;
    }
    CHECK(chain);
    CHECK(kept);
    CHECK(returned);
    CHECK(conserved);
    arena_rollback(start);
    CHECK(arena_bytes() == 0 && g_live.load() == live);
}

// A request larger than the usual block gets one of its own, and small ones go on in the block that has room.
static void test_large_requests_leave_the_room()
{
    ArenaState fresh;
    ArenaExchange with(arena_state(), fresh);
    ArenaState& a = arena_state();
    for (int32_t i = 0; a.next_block < arena_largest_block; ++i) arena_alloc<unsigned char>(900000);
    arena_alloc<unsigned char>(static_cast<int32_t>(arena_largest_block / 2 + 1000));   // starts a block of the largest size
    const int blocks = blocks_of(a);
    const ArenaMark mark = arena_mark();
    for (int i = 0; i < 6; ++i)
    {
        arena_alloc<unsigned char>(static_cast<int32_t>(arena_largest_block + arena_first_block));
        arena_alloc<unsigned char>(1000);
    }
    CHECK(a.next_block == arena_largest_block);
    CHECK(blocks_of(a) == blocks + 6);
    CHECK(chain_holds(a));
    arena_rollback(mark);
    CHECK(chain_holds(a) && blocks_of(a) == blocks + 6);
}

// An emptied arena starts again in a block of usual size, not in the one made for a large request.
static void test_an_emptied_arena_starts_in_a_usual_block()
{
    for (const bool reset : { false, true })
    {
        ArenaState fresh;
        ArenaExchange with(arena_state(), fresh);
        ArenaState& a = arena_state();
        const ArenaMark empty = arena_mark();
        arena_alloc<unsigned char>(1000);
        for (int i = 0; i < 2; ++i) arena_alloc<unsigned char>(static_cast<int32_t>(arena_largest_block + arena_first_block));
        CHECK(a.head->cap > arena_largest_block);
        if (reset) arena_reset(); else arena_rollback(empty);
        CHECK(a.cur == a.head && a.head->cap <= arena_largest_block);
        CHECK(chain_holds(a) && blocks_of(a) == 3);
    }
}

// Doubling stops at the largest usual size, whatever size a host asked for next.
static void test_doubling_stops_at_the_largest_block()
{
    ArenaState fresh;
    ArenaExchange with(arena_state(), fresh);
    ArenaState& a = arena_state();
    a.next_block = arena_largest_block / 8 * 5;
    for (int i = 0; i < 3; ++i)
    {
        arena_alloc<unsigned char>(static_cast<int32_t>(a.next_block));
        CHECK(a.next_block <= arena_largest_block);
    }
}

// Of the blocks it lends, a caller keeps the roomiest.
static void test_caller_keeps_the_roomiest_spare()
{
    ArenaState fresh;
    ArenaExchange with(arena_state(), fresh);
    ArenaState& a = arena_state();
    const ArenaMark mark = arena_mark();
    for (int i = 0; i < 4; ++i) arena_alloc<unsigned char>(static_cast<int32_t>(a.next_block));
    size_t largest = 0;
    arena_rollback(mark);
    for (ArenaBlock* b = a.cur->next; b; b = b->next) if (b->cap > largest) largest = b->cap;
    ArenaState slots[2];
    CHECK(arena_lend_spares(a, slots, 2) == 2);
    CHECK(a.cur->next && a.cur->next->cap == largest && !a.cur->next->next && chain_holds(a));
}

// A caller of many parallel loops goes on filling its own block, so it asks for no new one at each loop.
static void test_caller_keeps_its_room()
{
    const int loops = 8;
    ArenaState fresh;
    ArenaExchange with(arena_state(), fresh);
    for (int loop = 0; loop < loops; ++loop)
    {
        arena_alloc<unsigned char>(100000);   // more than a slot's first block has
        ArenaState slot;
        slot.next_block = parallel_detail::first_block;
        {
            ArenaExchange exchange(arena_state(), slot);
            arena_alloc<unsigned char>(2000);
        }
        arena_adopt(arena_state(), slot);
    }
    size_t held = 0;
    for (ArenaBlock* b = arena_state().head; b; b = b->next) held += b->cap;
    CHECK(held <= (size_t(1) << 20) + loops * parallel_detail::first_block);
    std::printf("  %d loops: %zu KB allocated in %zu KB of blocks\n", loops, arena_bytes() >> 10, held >> 10);
}

// The decision under the default policy.
static void test_decision(const ParallelExecutor& ex)
{
    const ParallelPolicy p;
    ParallelStats s;
    // 1,000 rows of a few nanoseconds end inside the probe: no thread is asked. (A one-second window, so that
    // a thread switch in the middle of the rows cannot end it; with the default 100 us it holds all but rarely.)
    ParallelPolicy patient;
    patient.probe_ns = 1000000000;
    ParallelMapRangeOn(ex, patient, 1000, [](int32_t i) { return i; }, &s);
    CHECK(s.participants == 1);
    CHECK(s.probed == 1000);
    CHECK(s.windows == 0);
    // 64 rows of 200 us: the first row passes the probe and the rest is worth every thread there is.
    const int64_t t0 = now_ns();
    ParallelMapRangeOn(ex, p, 64, [](int32_t) { return spin_ns(200000); }, &s);
    const int64_t wall = now_ns() - t0;
    CHECK(s.probed == 1);
    CHECK(s.participants == (ex.threads < 63 ? ex.threads : 63));
    std::printf("  64 rows of 200 us: %d participants, %.2f ms wall against 12.8 ms of work\n", s.participants, wall / 1e6);
    // Unequal rows: 600 that cost nothing, then 64 of 200 us. The cheap rows do not hide the dear ones.
    ParallelMapRangeOn(ex, p, 664, [](int32_t i) { return i < 600 ? 0.0 : spin_ns(200000); }, &s);
    CHECK(s.participants > 1);
    CHECK(s.probed <= 601);
    std::printf("  600 free rows then 64 of 200 us: probed %d, %d participants, chunk %d\n", s.probed, s.participants, s.chunk);
    // The same with 400,000 free rows first: enough for the caller to ask for threads while rows are still free.
    // The dear rows must not all land in one claim.
    {
        std::mutex m;
        std::vector<std::thread::id> dear;
        const int64_t t1 = now_ns();
        ParallelMapRangeOn(ex, p, 400064, [&](int32_t i) {
            if (i < 400000) return 0.0;
            { std::lock_guard<std::mutex> lock(m); dear.push_back(std::this_thread::get_id()); }
            return spin_ns(200000);
        }, &s);
        const double wall2 = (now_ns() - t1) / 1e6;
        std::sort(dear.begin(), dear.end());
        const size_t threadsOnDear = static_cast<size_t>(std::unique(dear.begin(), dear.end()) - dear.begin());
        CHECK(s.participants > 1);
        CHECK(threadsOnDear >= 2);
        std::printf("  400,000 free rows then 64 of 200 us: probed %d, %d participants, %d claims, dear rows on %zu threads, %.2f ms wall against 12.8 ms of work\n",
            s.probed, s.participants, s.claims, threadsOnDear, wall2);
    }
    // Dear rows first: 64 of 200 us, then 400,000 free ones. One row a claim at first, then claims grow.
    {
        const int64_t t1 = now_ns();
        ParallelMapRangeOn(ex, p, 400064, [](int32_t i) { return i < 64 ? spin_ns(200000) : 0.0; }, &s);
        std::printf("  64 rows of 200 us then 400,000 free: probed %d, %d participants, first claim %d, %d claims, %.2f ms wall against 12.8 ms of work\n",
            s.probed, s.participants, s.chunk, s.claims, (now_ns() - t1) / 1e6);
        CHECK(s.probed == 1);
        CHECK(s.chunk == 1);
    }
    // One thread: never parallel.
    ParallelExecutor one = ex;
    one.threads = 1;
    ParallelMapRangeOn(one, forced(), 100, [](int32_t i) { return i; }, &s);
    CHECK(s.participants == 1);
}

// Informational: what the function costs where it does not help.
// The cost of a row that a caller keeps between calls.
static void test_known_cost(const ParallelExecutor& ex)
{
    if (ex.threads < 2) return;
    ParallelPolicy p;
    p.grain_ns = 100000;
    double cost = 0;
    ParallelStats st;
    const auto dear = [](int32_t) { return spin_ns(20000); };
    ParallelMapRangeOn(ex, p, 200, dear, &st, &cost);
    CHECK(st.probed > 0 && cost > 10000);
    ParallelMapRangeOn(ex, p, 200, dear, &st, &cost);
    CHECK(st.probed == 0 && st.participants > 1);

    const double before = cost;
    bool caught = false;
    try { ParallelForRangeOn(ex, p, 200, [](int32_t i) { if (i == 50) throw std::runtime_error("row"); spin_ns(1000); }, nullptr, &cost); }
    catch (const std::runtime_error&) { caught = true; }
    CHECK(caught && cost == before);

    // A cost that no longer holds lasts for one call. Every row still runs once.
    const auto cheap = [](int32_t i) { return i * 2; };
    ParallelMapRangeOn(ex, p, 1000, cheap, &st, &cost);
    CHECK(cost < before / 10);
    const Array<int32_t> made = ParallelMapRangeOn(ex, p, 1000, cheap, &st, &cost);
    CHECK(st.participants == 1 && st.probed == 1000);
    bool right = made.count == 1000;
    for (int32_t i = 0; i < made.count; i++) right = right && made[i] == i * 2;
    CHECK(right);
}

static void report_costs(const ParallelExecutor& ex)
{
    const int n = 2000000;
    volatile int64_t sink = 0;
    const ArenaMark mark = arena_mark();
    int64_t t = now_ns();
    { const auto a = MapRange(n, [](int32_t i) { return i ^ (i >> 3); }); sink = sink + a[n - 1]; }
    const double serial = static_cast<double>(now_ns() - t) / n;
    arena_rollback(mark);
    ParallelPolicy never;
    never.grain_ns = INT64_MAX;
    t = now_ns();
    { const auto a = ParallelMapRangeOn(ex, never, n, [](int32_t i) { return i ^ (i >> 3); }); sink = sink + a[n - 1]; }
    const double probed = static_cast<double>(now_ns() - t) / n;
    arena_rollback(mark);
    std::printf("  trivial rows: MapRange %.2f ns a row, ParallelMapRange under the probe clock %.2f ns a row\n", serial, probed);

    // A dispatch that does nothing: wake the threads, run an empty body, join.
    const int rounds = 200;
    for (int k : { 2, ex.threads })
    {
        t = now_ns();
        for (int r = 0; r < rounds; ++r) ex.run(ex.self, k, [](void*, int) {}, nullptr);
        std::printf("  empty dispatch to %d participants: %.1f us\n", k, (now_ns() - t) / 1e3 / rounds);
    }
}

int main(int argc, char** argv)
{
    const int threads = argc > 1 ? std::atoi(argv[1]) : 8;
    ParallelPool pool(threads);
    const ParallelExecutor ex = pool.executor();
    std::printf("threads %d\n", threads);
    test_plan();
    test_equals_map_range(ex);
    test_each_row_once(ex);
    test_rows_allocate(ex);
    test_cleanups(ex);
    test_nested(ex);
    test_throws(ex, false);
    test_throws(ex, true);
    test_throw_ends_claims(ex);
    test_adopt_without_memory();
    test_random_hand_overs();
    test_large_requests_leave_the_room();
    test_an_emptied_arena_starts_in_a_usual_block();
    test_doubling_stops_at_the_largest_block();
    test_caller_keeps_the_roomiest_spare();
    test_caller_keeps_its_room();
    test_decision(ex);
    test_known_cost(ex);
    report_costs(ex);
    // The ambient form reads the executor the host set.
    parallel_ambient().executor = ex;
    parallel_ambient().policy = forced();
    const Array<int32_t> xs = MapRange(100, [](int32_t i) { return i; });
    const auto doubled = ParallelMap(xs, [](int32_t x) { return 2 * x; });
    CHECK(doubled.count == 100 && doubled[99] == 198);
    // Another thread has an ambient of its own, without an executor.
    bool own = false;
    std::thread([&] { own = parallel_ambient().executor.run == nullptr; }).join();
    CHECK(own && parallel_ambient().executor.run != nullptr);
    std::printf(g_failures ? "%d FAILED\n" : "ok\n", g_failures);
    return g_failures ? 1 : 0;
}
