// A program that must survive what ends other programs: it defines both hooks of plato_config.hpp before the runtime.
#include <cstddef>
#include <cstdlib>

struct Stopped {};
static int blocks_taken = 0;
static bool out_of_memory = false;

[[noreturn]] static void stop() { throw Stopped{}; }
static void* take_block(std::size_t bytes)
{
    if (out_of_memory) return nullptr;
    ++blocks_taken;
    return std::malloc(bytes);
}

#define PLATO_STOP() stop()
#define PLATO_MALLOC(n) take_block(n)
#include "plato_cpu.hpp"
#include <cstdio>

template <class Work> static bool stops(Work work)
{
    try { work(); }
    catch (const Stopped&) { return true; }
    return false;
}

#define CHECK(c) do { if (!(c)) { std::printf("FAIL %d: %s\n", __LINE__, #c); return 1; } } while (0)

int main()
{
    using namespace plato;
    // Every block comes from the program's allocator.
    int* kept = arena_alloc<int>(1);
    *kept = 42;
    CHECK(blocks_taken == 1);
    arena_alloc<unsigned char>(64 * 1024 * 1024);
    CHECK(blocks_taken == 2);

    // No memory: the runtime stops through the program's hook, and goes on when there is memory again.
    out_of_memory = true;
    CHECK(stops([] { arena_alloc<unsigned char>(256 * 1024 * 1024); }));
    CHECK(blocks_taken == 2);
    out_of_memory = false;
    CHECK(!stops([] { arena_alloc<unsigned char>(256 * 1024 * 1024); }));
    CHECK(blocks_taken == 3 && *kept == 42);

    // A size that overflows, malformed UTF-8 and a JSON value of another kind.
    CHECK(stops([] { arena_alloc_bytes(std::numeric_limits<size_t>::max()); }));
    CHECK(stops([] { StringFromUtf8("\xff", 1); }));
    CHECK(stops([] { char16_t unit; from_json(Json::Number(1), unit); }));
    CHECK(*kept == 42);
    arena_reset();
    return 0;
}
