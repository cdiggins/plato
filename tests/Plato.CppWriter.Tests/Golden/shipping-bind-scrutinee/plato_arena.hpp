// arena: thread-local bump storage, marks, rollback and reset.
// A fragment of plato_cpu.hpp: included by it, in order, inside namespace plato. Not self-contained.

    // ---- Arena: thread-local storage with reverse-order destruction on rollback/reset ----

#ifdef _MSC_VER
#pragma warning(push)
#pragma warning(disable : 4324)  // padded by alignas(16): intended
#endif
    struct alignas(16) ArenaBlock
    {
        ArenaBlock* next;
        size_t cap;
        size_t used;
    };
#ifdef _MSC_VER
#pragma warning(pop)
#endif

    // Where the bytes of a block start.
    inline unsigned char* arena_block_bytes(ArenaBlock* b) { return reinterpret_cast<unsigned char*>(b) + sizeof(ArenaBlock); }

    // Every release of arena memory passes here: the block keeps its first `used` bytes.
    inline void arena_block_empty(ArenaBlock* b, size_t used)
    {
#ifdef __CUDACC__
        if (b->used > used) card::memory().forget(arena_block_bytes(b) + used, arena_block_bytes(b) + b->used);
#endif
        b->used = used;
    }

    inline void arena_block_free(ArenaBlock* b)
    {
        arena_block_empty(b, 0);
#ifdef __CUDACC__
        card::memory().arena_block_freed(b);
#endif
        std::free(b);
    }

    // Blocks that no arena of this thread uses: those of the turns of a loop (plato_passes.hpp) wait here for the next turn.
    struct ArenaSpares
    {
        ArenaBlock* head = nullptr;
        ~ArenaSpares()
        {
            while (head)
            {
                auto* next = head->next;
                arena_block_free(head);
                head = next;
            }
        }
        void put(ArenaBlock* b)
        {
            arena_block_empty(b, 0);
            b->next = head;
            head = b;
        }
        // The smallest block with room for `bytes`, or null.
        ArenaBlock* take(size_t bytes)
        {
            ArenaBlock** best = nullptr;
            for (ArenaBlock** at = &head; *at; at = &(*at)->next)
                if ((*at)->cap >= bytes && (!best || (*at)->cap < (*best)->cap))
                    best = at;
            if (!best) return nullptr;
            ArenaBlock* b = *best;
            *best = b->next;
            return b;
        }
    };
    inline ArenaSpares& arena_spares()
    {
        static thread_local ArenaSpares spares;
        return spares;
    }

    // An empty block with room for `bytes`: a spare one, or a new one of at least `usual` bytes.
    inline ArenaBlock* arena_block_make(size_t bytes, size_t usual)
    {
        ArenaBlock* b = arena_spares().take(bytes);
        if (!b)
        {
            const size_t cap = usual > bytes ? usual : bytes;
            if (cap > std::numeric_limits<size_t>::max() - sizeof(ArenaBlock)) PLATO_STOP();
            b = static_cast<ArenaBlock*>(PLATO_MALLOC(sizeof(ArenaBlock) + cap));
            if (!b) PLATO_STOP();
            b->cap = cap;
#ifdef __CUDACC__
            card::memory().arena_block(b, arena_block_bytes(b) + cap);
#endif
        }
        b->next = nullptr;
        b->used = 0;
        return b;
    }

    struct ArenaCleanup
    {
        void* data;
        int32_t count;
        void (*destroy)(void*, int32_t);
    };

    constexpr size_t arena_first_block = size_t(1) << 20;

    struct ArenaState
    {
        ArenaBlock* head = nullptr;
        ArenaBlock* tail = nullptr;
        ArenaBlock* cur = nullptr;
        ArenaBlock* prev = nullptr;   // the block before cur, null when cur is the first; without a cur it says nothing
        size_t bytes = 0;
        size_t peak = 0;
        size_t next_block = arena_first_block;
        size_t generation = 0;
        std::vector<ArenaCleanup> cleanups;

        ArenaState() = default;
        ArenaState(const ArenaState&) = delete;
        ArenaState& operator=(const ArenaState&) = delete;
        void destroy_from(size_t count)
        {
            while (cleanups.size() > count)
            {
                const auto cleanup = cleanups.back();
                cleanups.pop_back();
                cleanup.destroy(cleanup.data, cleanup.count);
            }
        }
        ~ArenaState()
        {
            destroy_from(0);
            while (head)
            {
                auto* next = head->next;
                arena_block_free(head);
                head = next;
            }
        }
    };

#if PLATO_ARENA_TLS_PTR
    // The pointer has a constant initializer, so reading it needs no guard; the state itself is created once per
    // thread by the slow path and destroyed at thread exit as before.
    inline thread_local ArenaState* arena_tls_state = nullptr;

#ifdef _MSC_VER
    __declspec(noinline)
#else
    __attribute__((noinline))
#endif
    inline ArenaState& arena_state_create()
    {
        static thread_local ArenaState s;
        arena_tls_state = &s;
        return s;
    }

    inline ArenaState& arena_state()
    {
        ArenaState* s = arena_tls_state;
        return s ? *s : arena_state_create();
    }
#else
    inline ArenaState& arena_state()
    {
        static thread_local ArenaState s;
        return s;
    }
#endif

#if PLATO_ARENA_LAZY_PEAK
    // The allocator does not touch peak: it is folded in before bytes can fall and on read.
    inline void arena_note_peak(ArenaState& s)
    {
        if (s.bytes > s.peak)
            s.peak = s.bytes;
    }
#endif

    // New blocks double in size up to this one. Memory is committed when a block is asked for, whether it is used or not, and
    // every thread asks for its own: with 256 MiB a process of 22 threads could commit gigabytes that nobody touches.
    constexpr size_t arena_largest_block = size_t(32) << 20;

    inline size_t arena_block_room(const ArenaBlock* b) { return b->cap - b->used; }

    // Takes the roomiest of the empty blocks behind the current one out of the chain, or null when there is none.
    inline ArenaBlock* arena_take_roomiest(ArenaState& s)
    {
        ArenaBlock* before = s.cur;
        if (!before || !before->next) return nullptr;
        for (ArenaBlock* b = s.cur->next; b->next; b = b->next)
            if (b->next->cap > before->next->cap) before = b;
        ArenaBlock* const taken = before->next;
        before->next = taken->next;
        if (s.tail == taken) s.tail = before;
        taken->next = nullptr;
        return taken;
    }

    // Puts an empty block straight behind the current one, or first in an arena without blocks.
    inline void arena_put_behind(ArenaState& s, ArenaBlock* b)
    {
        ArenaBlock*& link = s.cur ? s.cur->next : s.head;
        b->next = link;
        if (!link) s.tail = b;
        link = b;
    }

    // Makes a block of usual size the first of an arena whose blocks are all empty, when it has one. A block made for one large
    // request can stand first, and a host that frees what lies behind the current block would keep that one.
    inline void arena_usual_block_first(ArenaState& s)
    {
        if (!s.head || s.head->cap <= arena_largest_block) return;
        ArenaBlock* before = s.head;
        while (before->next && before->next->cap > arena_largest_block) before = before->next;
        ArenaBlock* const b = before->next;
        if (!b) return;
        before->next = b->next;
        if (s.tail == b) s.tail = before;
        b->next = s.head;
        s.head = b;
    }

    // An empty block with room for `bytes`: the roomiest of the chain, so that a small one does not run out at once, or a new
    // one when even that is too small. A next block of the first size or more is taken without a search: code that rolls back at
    // every row comes here at every row.
    inline ArenaBlock* arena_take_block(ArenaState& s, size_t bytes)
    {
        ArenaBlock* const next = s.cur ? s.cur->next : nullptr;
        if (next && next->cap >= bytes && next->cap >= arena_first_block)
        {
            s.cur->next = next->next;
            if (s.tail == next) s.tail = s.cur;
            return next;
        }
        if (ArenaBlock* b = arena_take_roomiest(s))
        {
            if (b->cap >= bytes) return b;
            arena_put_behind(s, b);
        }
        ArenaBlock* const b = arena_block_make(bytes, s.next_block);
        s.next_block = s.next_block < arena_largest_block / 2 ? s.next_block * 2 : arena_largest_block;
        return b;
    }

    // Allocates in another block; the current one lacks the room. The block with more room left is the current one afterwards.
    // When that is the old one, the other goes before it, where a rollback finds it (ArenaMark::prev).
#ifdef _MSC_VER
    __declspec(noinline)
#else
    __attribute__((noinline))
#endif
    inline unsigned char* arena_alloc_slow(ArenaState& s, size_t bytes)
    {
        ArenaBlock* const b = arena_take_block(s, bytes);
        b->used = bytes;
        if (s.cur && arena_block_room(s.cur) >= arena_block_room(b))
        {
            (s.prev ? s.prev->next : s.head) = b;
            b->next = s.cur;
            s.prev = b;
        }
        else
        {
            arena_put_behind(s, b);
            s.prev = s.cur;
            s.cur = b;
        }
        s.bytes += bytes;
#if !PLATO_ARENA_LAZY_PEAK
        if (s.bytes > s.peak)
            s.peak = s.bytes;
#endif
        return arena_block_bytes(b);
    }

#if !PLATO_ARENA_INLINE
    inline
#elif defined(_MSC_VER)
    __forceinline
#else
    __attribute__((always_inline)) inline
#endif
    unsigned char* arena_alloc_bytes(size_t bytes)
    {
        if (bytes > std::numeric_limits<size_t>::max() - 15) PLATO_STOP();
        bytes = (bytes + 15) & ~size_t(15);
        if (bytes == 0)
            return nullptr;
        ArenaState& s = arena_state();
        ArenaBlock* c = s.cur;
        if (c && arena_block_room(c) >= bytes)
        {
            unsigned char* p = arena_block_bytes(c) + c->used;
            c->used += bytes;
            s.bytes += bytes;
#if !PLATO_ARENA_LAZY_PEAK
            if (s.bytes > s.peak)
                s.peak = s.bytes;
#endif
            return p;
        }
        return arena_alloc_slow(s, bytes);
    }

    template <class T>
    inline T* arena_alloc(int32_t n)
    {
        static_assert(alignof(T) <= 16, "arena_alloc: over-aligned type");
        if (n <= 0)
            return nullptr;
        if (static_cast<size_t>(n) > std::numeric_limits<size_t>::max() / sizeof(T)) PLATO_STOP();
        T* p = reinterpret_cast<T*>(arena_alloc_bytes(sizeof(T) * static_cast<size_t>(n)));
#if PLATO_ARENA_UNINIT
        if constexpr (!std::is_trivially_default_constructible<T>::value && !std::is_trivially_copyable<T>::value)
#else
        if constexpr (!std::is_trivially_default_constructible<T>::value)
#endif
            for (int32_t i = 0; i < n; i++)
                new (p + i) T();
        if constexpr (!std::is_trivially_destructible<T>::value)
            arena_state().cleanups.push_back({ p, n, [](void* data, int32_t count) {
                auto* values = static_cast<T*>(data);
                while (count > 0) values[--count].~T();
            } });
        return p;
    }

    // Marks belong to this thread and remain valid only until reset or rollback past them.
    struct ArenaMark
    {
        ArenaState* owner;
        ArenaBlock* block;
        size_t used, bytes, cleanups, generation;
        ArenaBlock* prev;   // the block before `block`: what arena_adopt takes over and what a large request fills goes between the two
    };

    inline ArenaMark arena_mark()
    {
        auto& s = arena_state();
        return { &s, s.cur, s.cur ? s.cur->used : 0, s.bytes, s.cleanups.size(), s.generation, s.cur ? s.prev : nullptr };
    }

    inline void arena_rollback(const ArenaMark& mark)
    {
        auto& s = arena_state();
        if (mark.owner != &s || mark.generation != s.generation || mark.bytes > s.bytes
            || mark.cleanups > s.cleanups.size()) PLATO_STOP();
#if PLATO_ARENA_LAZY_PEAK
        arena_note_peak(s);
#endif
        s.destroy_from(mark.cleanups);
        // Every block after the current one is empty already (allocation fills only the current block; rollback
        // and reset empty the rest), so the walk ends there: a rollback costs the blocks it empties, not the chain.
        if (mark.block != s.cur)
            for (auto* block = mark.block ? mark.block->next : s.head; block; block = block->next)
            {
                arena_block_empty(block, 0);
                if (block == s.cur) break;
            }
        if (mark.block)
        {
            // Blocks put before mark.block since the mark lie between it and mark.prev; empty, they go behind it.
            ArenaBlock*& link = mark.prev ? mark.prev->next : s.head;
            if (link != mark.block)
            {
                ArenaBlock* const first = link;
                ArenaBlock* last = first;
                while (last->next != mark.block)
                {
                    arena_block_empty(last, 0);
                    last = last->next;
                }
                arena_block_empty(last, 0);
                link = mark.block;
                last->next = mark.block->next;
                mark.block->next = first;
                if (s.tail == mark.block) s.tail = last;
            }
            arena_block_empty(mark.block, mark.used);
        }
        else
            arena_usual_block_first(s);
        s.cur = mark.block ? mark.block : s.head;
        s.prev = mark.prev;
        s.bytes = mark.bytes;
    }

    inline void arena_reset()
    {
        ArenaState& s = arena_state();
#if PLATO_ARENA_LAZY_PEAK
        arena_note_peak(s);
#endif
        s.destroy_from(0);
        ++s.generation;
        for (ArenaBlock* b = s.head; b; b = b->next)
            arena_block_empty(b, 0);
        arena_usual_block_first(s);
        s.cur = s.head;
        s.prev = nullptr;
        s.bytes = 0;
    }

    inline size_t arena_bytes() { return arena_state().bytes; }
#if PLATO_ARENA_LAZY_PEAK
    inline size_t arena_peak_bytes()
    {
        auto& s = arena_state();
        arena_note_peak(s);
        return s.peak;
    }
#else
    inline size_t arena_peak_bytes() { return arena_state().peak; }
#endif
