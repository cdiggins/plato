// parallel: ParallelMapRange, a MapRange whose rows may run on several threads.
// A fragment of plato_cpu.hpp: included by it, in order, inside namespace plato. Not self-contained.
//
// Contract. ParallelMapRange(n, f) returns the array MapRange(n, f) returns, for a row function f that is a pure
// function of its index: f runs exactly once for every index 0..n-1, on some thread, in no stated order, and row i
// of the result is f(i). Everything the rows allocate ends in the caller's arena, so a mark the caller took before
// the call rolls all of it back, as it would after MapRange. A call made from inside a row runs on that row's thread.
// If a row throws, no thread claims more rows, one of the exceptions reaches the caller, what other threads allocated for the
// rows is destroyed, and every thread has its own arena back. What the caller allocated leaves with a rollback, as it does
// when a MapRange throws; the empty blocks it lent to the threads are freed.
//
// What it decides, in three steps, each a pure function below.
//   1. Whether to ask for threads. The rows start on the caller under a clock. Each time the probe time has passed
//      with rows left, the cost of the rows in that window says how many threads the rest is worth (EstimateRowNs,
//      PlanParallel); if the answer is one, the next window starts. Cheap rows never wake a thread, and dear rows
//      that follow cheap ones are noticed one window late at most.
//   2. How many rows a thread takes at once. Never more than a fixed share of the rows that are left (GuidedCap), so
//      the last rows are always spread over the threads.
//   3. How that changes. A thread times each claim and takes more rows next time when the claim was short and fewer
//      when it was long (NextClaim), so cheap rows are taken in bulk and dear rows one at a time.
// Rows of equal cost are the case this is tuned for; rows of unequal cost cost at most one claim on one thread.
// The price on the serial path is one clock read per row, or per batch of rows whose cost is known.
// A caller that makes the same call again and again can keep the cost of a row between calls (known_row_ns). Such a call
// starts at step 2, so a short loop does not spend most of its time under the clock of one thread.
//
// What it needs. Threads from a ParallelExecutor: the prelude starts none. Until the host sets one
// (parallel_ambient), every call is MapRange. A host thread that runs rows of the host's own parallel loops holds
// a ParallelScope meanwhile, so that a call from it stays on it.

    // ---- Who supplies the threads ----

    struct ParallelExecutor
    {
        // Threads that can run rows at once, the caller's among them. 1 or less: every call stays serial.
        int threads = 1;
        void* self = nullptr;
        // Calls body(context, slot) once for every slot in 0..participants-1, each call on one thread, the calling
        // thread among them, and returns when every call has returned. Which thread runs which slot is not stated.
        // A call may throw. run then waits for every call that has started, starts no more after that, and rethrows one
        // of the exceptions on the calling thread: context and what it points to are gone once run has returned or thrown.
        void (*run)(void* self, int participants, void (*body)(void* context, int slot), void* context) = nullptr;
    };

    // ---- When to use them ----

    struct ParallelPolicy
    {
        // The length of one window of rows the caller runs alone before it asks whether the rest is worth threads.
        // A call that ends sooner never wakes a thread. 0: ask after every row.
        int64_t probe_ns = 100000;
        // The least estimated work that is worth one more thread. 0 or less: every thread is worth using.
        int64_t grain_ns = 100000;
        // How long one claim of rows should take: long enough that the shared counter is not what threads wait on,
        // short enough that no thread sits on rows another could run. 0 or less: one row a claim.
        int64_t claim_ns = 50000;
        // No claim takes more than 1 / (threads * claims_per_thread) of the rows that are left.
        int32_t claims_per_thread = 8;
    };

    // participants is the number of threads the remaining rows are worth (1: finish on the caller);
    // chunk is the rows a thread's first claim asks for.
    struct ParallelPlan
    {
        int participants = 1;
        int32_t chunk = 1;
    };

    // The cost of one remaining row, estimated from a window of `window_rows` rows that took `window_ns`, the last of
    // them `last_row_ns`: the larger of the window's mean and its last row. With rows of equal cost the two agree;
    // when dear rows follow cheap ones the last row is the better guess, and guessing high costs one wasted wake-up
    // where guessing low would leave the rest of the rows on one thread.
    inline double EstimateRowNs(double window_ns, int32_t window_rows, double last_row_ns)
    {
        const double mean = window_rows > 0 ? window_ns / window_rows : 0.0;
        return mean > last_row_ns ? mean : last_row_ns;
    }

    // The most rows one claim may take when `remaining` rows are left for `participants` threads: an equal share
    // divided by claims_per_thread, at least one.
    inline int64_t GuidedCap(int64_t remaining, int participants, const ParallelPolicy& policy)
    {
        const int64_t claims = policy.claims_per_thread > 0 ? policy.claims_per_thread : 1;
        const int64_t cap = remaining / ((participants > 0 ? participants : 1) * claims);
        return cap < 1 ? 1 : cap;
    }

    // The rows a thread asks for after a claim of `rows` rows took `elapsed_ns`: the number that would have taken
    // claim_ns at that rate, at most twice the last claim and at least one. The caller of this still applies GuidedCap.
    inline int64_t NextClaim(int64_t rows, double elapsed_ns, const ParallelPolicy& policy)
    {
        if (rows < 1) rows = 1;
        if (policy.claim_ns <= 0)
            return 1;
        const int64_t twice = rows * 2;
        if (elapsed_ns <= 0.0)
            return twice;
        const double fit = static_cast<double>(rows) * static_cast<double>(policy.claim_ns) / elapsed_ns;
        if (fit >= static_cast<double>(twice))
            return twice;
        return fit < 1.0 ? 1 : static_cast<int64_t>(fit);
    }

    // The plan for `remaining` rows that are estimated to cost `row_ns` each, with `threads` available.
    // Pure: the same arguments give the same plan. remaining <= 1 or threads <= 1 gives the serial plan.
    inline ParallelPlan PlanParallel(int32_t remaining, double row_ns, int threads, const ParallelPolicy& policy)
    {
        ParallelPlan plan;
        if (remaining <= 1 || threads <= 1)
            return plan;
        if (row_ns < 0.0) row_ns = 0.0;
        double worth = policy.grain_ns > 0 ? row_ns * remaining / static_cast<double>(policy.grain_ns) : threads;
        if (worth > threads) worth = threads;
        if (worth > remaining) worth = remaining;
        if (worth < 2.0)
            return plan;
        plan.participants = static_cast<int>(worth);
        const int64_t cap = GuidedCap(remaining, plan.participants, policy);
        int64_t chunk = cap;
        if (policy.claim_ns <= 0)
            chunk = 1;
        else if (row_ns > 0.0)
        {
            const double fit = static_cast<double>(policy.claim_ns) / row_ns;
            if (fit < static_cast<double>(cap))
                chunk = fit < 1.0 ? 1 : static_cast<int64_t>(fit);
        }
        plan.chunk = static_cast<int32_t>(chunk);
        return plan;
    }

    // What one call did, for measurement. Not part of the result.
    struct ParallelStats
    {
        int32_t rows = 0;          // n
        int32_t probed = 0;        // rows the caller ran alone before threads were asked, or all of them
        int64_t probe_ns = 0;      // what they took
        int32_t windows = 0;       // times the caller asked whether the rest was worth threads
        double row_ns = 0;         // the estimate the last answer rested on
        int participants = 1;      // threads the plan asked for
        int32_t chunk = 0;         // rows the first claims asked for
        int32_t claims = 0;        // claims made, all threads
        int64_t adopted_bytes = 0; // arena bytes other threads allocated and the caller took over
        int32_t adopted_blocks = 0;
    };

    // ---- Nesting ----

    // Nonzero on a thread that is running rows of some parallel call. A call made there stays on that thread.
    inline thread_local int parallel_depth = 0;

    struct ParallelScope
    {
        ParallelScope() { ++parallel_depth; }
        ~ParallelScope() { --parallel_depth; }
        ParallelScope(const ParallelScope&) = delete;
        ParallelScope& operator=(const ParallelScope&) = delete;
    };

    // ---- Arena hand-over ----

    // Exchanges everything two arena states hold. Marks taken on one before the exchange are valid on it again
    // after the states are exchanged back, and not in between.
    inline void arena_exchange(ArenaState& a, ArenaState& b)
    {
        std::swap(a.head, b.head);
        std::swap(a.tail, b.tail);
        std::swap(a.cur, b.cur);
        std::swap(a.prev, b.prev);
        std::swap(a.bytes, b.bytes);
        std::swap(a.peak, b.peak);
        std::swap(a.next_block, b.next_block);
        std::swap(a.generation, b.generation);
        a.cleanups.swap(b.cleanups);
    }

    // Exchanges two arena states for as long as it lives, so that they are exchanged back when a row throws, too.
    struct ArenaExchange
    {
        ArenaState& mine;
        ArenaState& other;
        ArenaExchange(ArenaState& mine_, ArenaState& other_) : mine(mine_), other(other_) { arena_exchange(mine, other); }
        ~ArenaExchange()
        {
#if PLATO_ARENA_LAZY_PEAK
            arena_note_peak(mine);
#endif
            arena_exchange(mine, other);
        }
        ArenaExchange(const ArenaExchange&) = delete;
        ArenaExchange& operator=(const ArenaExchange&) = delete;
    };

    // Shares the empty blocks that follow into's current block among the states slots[0..count-1], in turn, so that threads
    // allocating for `into` start in memory `into` already owns. `into` keeps the roomiest for its own rows: without one it
    // would ask for a new block. Returns the number of blocks lent. arena_adopt gives every one of
    // them back; without it they are freed with the slots.
    inline int arena_lend_spares(ArenaState& into, ArenaState* slots, int count)
    {
        if (!into.cur || count <= 0)
            return 0;
        ArenaBlock* const own = arena_take_roomiest(into);
        ArenaBlock* spare = into.cur->next;
        into.cur->next = nullptr;
        into.tail = into.cur;
        if (own) arena_put_behind(into, own);
        int lent = 0;
        for (; spare; ++lent)
        {
            ArenaBlock* b = spare;
            spare = b->next;
            b->next = nullptr;
            b->used = 0;
            ArenaState& s = slots[lent % count];
            if (s.tail) s.tail->next = b; else { s.head = s.cur = b; s.prev = nullptr; }
            s.tail = b;
        }
        return lent;
    }

    // Hands everything `from` holds to `into` and leaves `from` empty: the blocks keep their addresses, so every pointer
    // into them stays valid, and a rollback of `into` to an earlier mark empties them and runs their cleanups. Of the two
    // current blocks the one with more room stays current: were it always from's, a caller of many parallel loops would
    // leave most of a large block behind at each. Returns the number of blocks moved. Throws std::bad_alloc, with both unchanged, when
    // into's cleanup list cannot grow.
    inline int32_t arena_adopt(ArenaState& into, ArenaState& from)
    {
        // First, because it is the only step that can fail.
        into.cleanups.insert(into.cleanups.end(), from.cleanups.begin(), from.cleanups.end());
        from.cleanups.clear();
        int32_t blocks = 0;
        if (from.head)
        {
            for (ArenaBlock* b = from.head; b; b = b->next) ++blocks;
            const bool filled = from.bytes > 0;
            if (into.cur && filled && arena_block_room(into.cur) >= arena_block_room(from.cur))
            {
                // The blocks that hold something go before the current one; those left stay in `from` for the step below.
                ArenaBlock* const spare = from.cur->next;
                (into.prev ? into.prev->next : into.head) = from.head;
                from.cur->next = into.cur;
                into.prev = from.cur;
                from.head = spare;
            }
            else if (filled || !into.cur)
            {
                ArenaBlock* const after = into.cur ? into.cur->next : nullptr;
                (into.cur ? into.cur->next : into.head) = from.head;
                into.prev = from.prev ? from.prev : into.cur;
                into.cur = from.cur;
                if (!after) into.tail = from.tail;
                from.tail->next = after;
                from.head = nullptr;
            }
            // Blocks that hold nothing go behind the current one as spares.
            if (from.head)
            {
                from.tail->next = into.cur->next;
                if (!into.cur->next) into.tail = from.tail;
                into.cur->next = from.head;
            }
        }
        into.bytes += from.bytes;
#if !PLATO_ARENA_LAZY_PEAK
        if (into.bytes > into.peak) into.peak = into.bytes;
#endif
        from.head = from.tail = from.cur = from.prev = nullptr;
        from.bytes = 0;
        return blocks;
    }

    // ---- The call ----

    namespace parallel_detail
    {
        inline int64_t now_ns()
        {
            return std::chrono::duration_cast<std::chrono::nanoseconds>(std::chrono::steady_clock::now().time_since_epoch()).count();
        }

        // The clock rows and claims are timed with: the processor's time stamp counter where there is one (a third
        // of the cost of the system clock here), the system clock elsewhere. ns_per_tick is measured once per
        // process against the system clock over about 0.2 ms.
#if defined(_M_X64) || defined(__x86_64__)
        inline uint64_t ticks() { return __rdtsc(); }
        inline double measure_ns_per_tick()
        {
            const int64_t t0 = now_ns();
            const uint64_t c0 = ticks();
            int64_t t1 = t0;
            while (t1 - t0 < 200000) t1 = now_ns();
            const uint64_t c1 = ticks();
            return c1 > c0 ? static_cast<double>(t1 - t0) / static_cast<double>(c1 - c0) : 1.0;
        }
        inline double ns_per_tick() { static const double v = measure_ns_per_tick(); return v; }
#else
        inline uint64_t ticks() { return static_cast<uint64_t>(now_ns()); }
        inline double ns_per_tick() { return 1.0; }
#endif

        // The first block a thread without a lent block asks the heap for. Small, because one call can leave one
        // part-filled block per thread behind until the caller rolls back.
        constexpr size_t first_block = size_t(1) << 16;

        // Calls (*f)(i) for the rows from `first` to `end`.
        template <class F>
        struct Job
        {
            F* f;
            int64_t end;
            int32_t chunk;
            int participants;
            const ParallelPolicy* policy;
            double tick_ns;
            ArenaState* caller;
            ArenaState* slots;
            std::atomic<int64_t> next;
            std::atomic<int32_t> claims{ 0 };
            std::atomic<uint64_t> busy{ 0 };   // ticks spent in rows, all threads

            Job(F* f_, int64_t first, int64_t end_, const ParallelPlan& plan, const ParallelPolicy* policy_,
                double tick_ns_, ArenaState* caller_, ArenaState* slots_)
                : f(f_), end(end_), chunk(plan.chunk), participants(plan.participants), policy(policy_),
                  tick_ns(tick_ns_), caller(caller_), slots(slots_), next(first) {}

            // Leaves no rows to claim once a thread is done, whether it found none left or a row threw.
            struct EndClaims
            {
                Job& job;
                ~EndClaims() { job.next.store(job.end, std::memory_order_relaxed); }
            };

            void claim_rows()
            {
                const EndClaims ends{ *this };
                int64_t want = chunk;
                int32_t made = 0;
                uint64_t spent = 0;
                for (;;)
                {
                    int64_t lo = next.load(std::memory_order_relaxed), take = 0;
                    do
                    {
                        if (lo >= end)
                        {
                            claims.fetch_add(made, std::memory_order_relaxed);
                            busy.fetch_add(spent, std::memory_order_relaxed);
                            return;
                        }
                        const int64_t cap = GuidedCap(end - lo, participants, *policy);
                        take = want < cap ? want : cap;
                    } while (!next.compare_exchange_weak(lo, lo + take, std::memory_order_relaxed));
                    ++made;
                    const uint64_t t0 = ticks();
                    for (int64_t i = lo; i < lo + take; ++i)
                        (*f)(static_cast<int32_t>(i));
                    const uint64_t took = ticks() - t0;
                    spent += took;
                    want = NextClaim(take, static_cast<double>(took) * tick_ns, *policy);
                }
            }

            static void body(void* context, int slot)
            {
                Job& job = *static_cast<Job*>(context);
                if (job.next.load(std::memory_order_relaxed) >= job.end)
                    return;
                ParallelScope scope;
                ArenaState& mine = arena_state();
                if (&mine == job.caller)
                {
                    job.claim_rows();
                    return;
                }
                // This thread allocates into the slot's blocks while it runs rows; its own arena waits in the slot.
                ArenaExchange exchange(mine, job.slots[slot]);
                job.claim_rows();
            }
        };
    }

    // Calls f(i) once for every i in 0..n-1, as the contract above says of rows. f leaves its result where no other row looks.
    // known_row_ns: what a row cost in an earlier call of the same kind, or 0; the call replaces it with what a row cost now.
    template <class F>
    inline void ParallelForRangeOn(const ParallelExecutor& executor, const ParallelPolicy& policy, int32_t n, F f,
                                   ParallelStats* stats = nullptr, double* known_row_ns = nullptr)
    {
        if (stats) { *stats = ParallelStats{}; stats->rows = n < 0 ? 0 : n; }
        if (n <= 0)
            return;
        if (n < 2 || executor.threads <= 1 || !executor.run || parallel_depth != 0)
        {
            for (int32_t i = 0; i < n; ++i)
                f(i);
            if (stats) stats->probed = n;
            return;
        }

        const double tick_ns = parallel_detail::ns_per_tick();
        const uint64_t window_ticks = policy.probe_ns > 0 ? static_cast<uint64_t>(static_cast<double>(policy.probe_ns) / tick_ns) : 0;
        const uint64_t start = parallel_detail::ticks();
        uint64_t window_start = start, last = start;
        int32_t done = 0, window_rows = 0, windows = 0;
        double row_ns = known_row_ns ? *known_row_ns : 0;
        ParallelPlan plan;
        if (row_ns > 0)
            plan = PlanParallel(n, row_ns, executor.threads, policy);
        // The clock costs as much as a cheap row, so rows known to be cheap are timed in batches of about a tenth of a window.
        const double fit = row_ns > 0 ? static_cast<double>(policy.probe_ns) / 10 / row_ns : 1;
        const int32_t batch = fit <= 1 ? 1 : fit >= n ? n : static_cast<int32_t>(fit);
        while (done < n && plan.participants <= 1)
        {
            const int32_t rows = batch < n - done ? batch : n - done;
            for (int32_t i = 0; i < rows; ++i)
                f(done + i);
            done += rows;
            window_rows += rows;
            if (done == n)
                break;
            const uint64_t t = parallel_detail::ticks();
            if (t - window_start >= window_ticks)
            {
                ++windows;
                row_ns = EstimateRowNs(static_cast<double>(t - window_start) * tick_ns, window_rows, static_cast<double>(t - last) * tick_ns / rows);
                plan = PlanParallel(n - done, row_ns, executor.threads, policy);
                if (plan.participants > 1)
                    break;
                window_start = t;
                window_rows = 0;
            }
            last = t;
        }
        if (stats)
        {
            stats->probed = done;
            stats->probe_ns = static_cast<int64_t>(static_cast<double>(parallel_detail::ticks() - start) * tick_ns);
            stats->windows = windows;
            stats->row_ns = row_ns;
            stats->participants = done < n ? plan.participants : 1;
            stats->chunk = done < n ? plan.chunk : 0;
        }
        if (done == n)
        {
            if (known_row_ns) *known_row_ns = static_cast<double>(parallel_detail::ticks() - start) * tick_ns / n;
            return;
        }

        ArenaState& caller = arena_state();
        const int participants = plan.participants;
        // One state per slot; the slot the caller runs stays empty. Heap, because ArenaState owns a vector.
        std::unique_ptr<ArenaState[]> slots(new ArenaState[static_cast<size_t>(participants)]);
        for (int j = 0; j < participants; ++j) slots[j].next_block = parallel_detail::first_block;
        arena_lend_spares(caller, slots.get(), participants);

        parallel_detail::Job<F> job(&f, done, n, plan, &policy, tick_ns, &caller, slots.get());
        executor.run(executor.self, participants, &parallel_detail::Job<F>::body, &job);

        for (int j = 0; j < participants; ++j)
        {
            const int64_t bytes = static_cast<int64_t>(slots[j].bytes);
            const int32_t blocks = arena_adopt(caller, slots[j]);
            if (stats) { stats->adopted_bytes += bytes; stats->adopted_blocks += blocks; }
        }
        if (known_row_ns) *known_row_ns = static_cast<double>(job.busy.load(std::memory_order_relaxed)) * tick_ns / (n - done);
        if (stats) stats->claims = job.claims.load(std::memory_order_relaxed);
    }

    // ParallelMapRange with the executor and the policy given: no ambient state is read.
    template <class F>
    inline auto ParallelMapRangeOn(const ParallelExecutor& executor, const ParallelPolicy& policy, int32_t n, F f,
                                   ParallelStats* stats = nullptr, double* known_row_ns = nullptr) -> Array<std::decay_t<decltype(f(int32_t(0)))>>
    {
        using R = std::decay_t<decltype(f(int32_t(0)))>;
        R* p = arena_alloc<R>(n);
        ParallelForRangeOn(executor, policy, n, [p, &f](int32_t i) { p[i] = f(i); }, stats, known_row_ns);
        return Array<R>{ p, n < 0 ? 0 : n };
    }

    // ---- The ambient executor and policy, for callers that cannot pass them: generated code ----

    struct ParallelAmbient
    {
        ParallelExecutor executor;
        ParallelPolicy policy;
        ParallelStats* stats = nullptr;   // when set, every call overwrites it
    };

    // Each thread has its own, so two hosts in one process do not take each other's threads. Set by the host on the thread
    // that calls the generated code, before it does, and not changed while a call is running.
    inline ParallelAmbient& parallel_ambient()
    {
        static thread_local ParallelAmbient ambient;
        return ambient;
    }

    template <class F>
    inline void ParallelForRange(int32_t n, F f)
    {
        const ParallelAmbient& a = parallel_ambient();
        ParallelForRangeOn(a.executor, a.policy, n, std::move(f), a.stats);
    }

    template <class F>
    inline auto ParallelMapRange(int32_t n, F f) -> Array<std::decay_t<decltype(f(int32_t(0)))>>
    {
        const ParallelAmbient& a = parallel_ambient();
        return ParallelMapRangeOn(a.executor, a.policy, n, std::move(f), a.stats);
    }

    // ParallelMap(xs, f): row i is f(xs[i]).
    template <class T, class F>
    inline auto ParallelMap(Array<T> xs, F f) -> Array<std::decay_t<decltype(f(xs.data[0]))>>
    {
        return ParallelMapRange(xs.count, [&](int32_t i) { return f(xs.data[i]); });
    }
