// passes: loops over the cells of a grid on threads or on a graphics card, and the memory such loops take turns in.
// A fragment of plato_cpu.hpp: included by it, in order, inside namespace plato. Not self-contained.
// Called by code written with --cpp-passes.
//
// A pass function is a struct that CppWriter writes for the callback of a ParallelMapRange. It holds by value what the callback
// uses, visit_arrays(v, pass) shows v each array among that, and Pass::on_card says whether a card can run it. The program that cl
// compiles runs every pass on threads. The one that nvcc compiles launches a kernel for the passes a card can run.

    // Calls v(array) for each array in a value. The writer adds an overload for each struct that holds arrays.
    template <class V, class T> inline void visit_arrays(V&, T&) {}
    template <class V, class T> inline void visit_arrays(V& v, Array<T>& xs) { v(xs); }

#ifdef __CUDACC__
    namespace card
    {
        // Whether a card can run F. Callbacks that are not pass functions, such as lambdas, run on the host.
        template <class F, class = void> struct runs : std::false_type {};
        template <class F> struct runs<F, std::enable_if_t<F::on_card>> : std::true_type {};

        // Changes the arrays of a pass from addresses of the host to addresses of the card.
        struct ToCard
        {
            Launch& launch;
            template <class T> void operator()(Array<T>& xs) const
            {
                if (xs.count > 0)
                    xs.data = static_cast<const T*>(launch.on_card.for_kernel(reinterpret_cast<const void*>(xs.data.at), sizeof(T) * static_cast<size_t>(xs.count)));
            }
        };
        // Fetches the arrays of a pass, so that its cells read them without asking where they are.
        struct ToHost
        {
            template <class T> void operator()(Array<T>& xs) const { xs.data = static_cast<const T*>(xs.data); }
        };

        constexpr int32_t cells_per_block = 256;
        inline int32_t blocks_for(int32_t n) { return (n - 1) / cells_per_block + 1; }

        template <class R, class F> __global__ void fill(R* to, int32_t n, F f)
        {
            const int32_t i = static_cast<int32_t>(blockIdx.x * blockDim.x + threadIdx.x);
            if (i < n) to[i] = f(i);
        }
        template <class T, class C, class F> __global__ void revise(T* xs, int32_t n, C chosen, F f)
        {
            const int32_t i = static_cast<int32_t>(blockIdx.x * blockDim.x + threadIdx.x);
            if (i < n && chosen(i)) xs[i] = f(Array<T>(xs, n), i);
        }
    }
#endif

    // What a cell of F cost when this thread last ran F. A solver runs the same few passes in every step.
    template <class F> inline double& cell_ns()
    {
        static thread_local double ns = 0;
        return ns;
    }
    template <class F>
    inline auto PassMapRangeOnThreads(int32_t n, F f)
    {
        const ParallelAmbient& a = parallel_ambient();
        double& ns = cell_ns<F>();
        return ParallelMapRangeOn(a.executor, a.policy, n, std::move(f), a.stats, &ns);
    }

    // ParallelMapRange(n, f) for a pass function f.
    template <class F>
    inline auto PassMapRange(int32_t n, F f) -> Array<std::decay_t<decltype(f(int32_t(0)))>>
    {
#ifdef __CUDACC__
        using R = std::decay_t<decltype(f(int32_t(0)))>;
        if constexpr (card::runs<F>::value)
        {
            static_assert(std::is_trivially_copyable<R>::value, "a card writes plain values");
            if (n <= 0)
                return make_array_empty<R>();
            const size_t bytes = sizeof(R) * static_cast<size_t>(n);
            auto* p = reinterpret_cast<const R*>(arena_alloc_bytes(bytes));
            card::Launch launch;
            const card::ToCard to_card{ launch };
            visit_arrays(to_card, f);
            card::fill<<<card::blocks_for(n), card::cells_per_block>>>(static_cast<R*>(launch.on_card.for_result(const_cast<R*>(p), bytes)), n, f);
            card::must(cudaGetLastError());
            Array<R> made(p, n);
            made.data.at |= card::absent;
            return made;
        }
        else
        {
            card::ToHost to_host;
            visit_arrays(to_host, f);
            return PassMapRangeOnThreads(n, std::move(f));
        }
#else
        return PassMapRangeOnThreads(n, std::move(f));
#endif
    }

    // xs = ParallelRevise(xs, chosen, f), for a loop that uses xs for nothing else. The first call copies xs, which other
    // names may share, and sets `own`; later ones write f(xs, i) over the chosen places.
    template <class T, class C, class F>
    inline void PassRevise(Array<T>& xs, bool& own, C chosen, F f)
    {
        const int32_t n = xs.count;
        if (n <= 0)
            return;
#ifdef __CUDACC__
        const size_t bytes = sizeof(T) * static_cast<size_t>(n);
        if constexpr (card::runs<C>::value && card::runs<F>::value)
        {
            const T* p = own ? nullptr : reinterpret_cast<const T*>(arena_alloc_bytes(bytes));
            card::Launch launch;
            const card::ToCard to_card{ launch };
            Array<T> on_card = xs;
            to_card(on_card);
            if (!own)
            {
                void* copy = launch.on_card.for_result(const_cast<T*>(p), bytes);
                card::must(cudaMemcpy(copy, reinterpret_cast<const void*>(on_card.data.at), bytes, cudaMemcpyDeviceToDevice));
                xs = Array<T>(p, n);
                on_card.data = static_cast<const T*>(copy);
                own = true;
            }
            else
                launch.on_card.changed_on_card(reinterpret_cast<const void*>(xs.data.at));
            xs.data.at |= card::absent;
            visit_arrays(to_card, chosen);
            visit_arrays(to_card, f);
            card::revise<<<card::blocks_for(n), card::cells_per_block>>>(reinterpret_cast<T*>(on_card.data.at), n, chosen, f);
            card::must(cudaGetLastError());
            return;
        }
        card::ToHost to_host;
        to_host(xs);
        visit_arrays(to_host, chosen);
        visit_arrays(to_host, f);
        if (own)
            card::memory().forget(static_cast<const T*>(xs.data), static_cast<const T*>(xs.data) + n);
#endif
        if (!own)
        {
            T* p = arena_alloc<T>(n);
            const T* from = xs.data;
            ParallelForRange(n, [p, from](int32_t i) { p[i] = from[i]; });
            xs = Array<T>(p, n);
            own = true;
        }
        T* to = const_cast<T*>(static_cast<const T*>(xs.data));
        const Array<T> now = xs;
        const ParallelAmbient& a = parallel_ambient();
        ParallelForRangeOn(a.executor, a.policy, n, [=](int32_t i) { if (chosen(i)) to[i] = f(now, i); }, a.stats, &cell_ns<F>());
    }

    // ParallelRevise(xs, chosen, f) for pass functions, where the array that comes in must stay as it is.
    template <class T, class C, class F>
    inline Array<T> PassRevised(Array<T> xs, C chosen, F f)
    {
        bool own = false;
        PassRevise(xs, own, std::move(chosen), std::move(f));
        return xs;
    }

    // ---- The memory of a loop whose turns allocate ----
    //
    //     loop_turns turns;
    //     while (...)
    //     {
    //         loop_turn turn(turns);
    //         ...                      // allocates in the arena of this turn
    //         turn.keep(state, now);   // every variable that lives on after the turn
    //     }
    //
    // A turn that finds the loop is over calls turn.cancel() and leaves; it must not have changed the variables.
    //
    // Two arenas serve the turns alternately. A turn may read what the turn before it made; keep copies those of its arrays that
    // the variables still hold, so nothing older is needed. When the loop ends, the caller's arena takes over the last turn's.
    // The variables may hold arrays of plain values only: keep does not look inside elements.

    inline bool arena_owns(const ArenaState& s, const void* p)
    {
        const auto* at = static_cast<const unsigned char*>(p);
        for (ArenaBlock* b = s.head; b; b = b->next)
        {
            if (at >= arena_block_bytes(b) && at < arena_block_bytes(b) + b->used) return true;
            if (b == s.cur) break;
        }
        return false;
    }

    // Empties a state and gives its blocks to whichever arena of this thread asks next.
    inline void arena_release(ArenaState& s)
    {
        s.destroy_from(0);
        while (s.head)
        {
            ArenaBlock* next = s.head->next;
            arena_spares().put(s.head);
            s.head = next;
        }
        s.tail = s.cur = s.prev = nullptr;
        s.bytes = 0;
        s.next_block = ArenaState().next_block;
        ++s.generation;
    }

    template <class T>
    inline Array<T> array_copy(Array<T> xs)
    {
#ifdef __CUDACC__
        if (xs.data.at & card::absent)
        {
            const size_t bytes = sizeof(T) * static_cast<size_t>(xs.count);
            auto* p = reinterpret_cast<const T*>(arena_alloc_bytes(bytes));
            card::Launch launch;
            const void* from = launch.on_card.for_kernel(reinterpret_cast<const void*>(xs.data.at), bytes);
            card::must(cudaMemcpy(launch.on_card.for_result(const_cast<T*>(p), bytes), from, bytes, cudaMemcpyDeviceToDevice));
            Array<T> made(p, xs.count);
            made.data.at |= card::absent;
            return made;
        }
#endif
        T* p = arena_alloc<T>(xs.count);
        const T* from = xs.data;
        std::copy(from, from + xs.count, p);
        return Array<T>(p, xs.count);
    }

    class loop_turns
    {
    public:
        // The caller's empty blocks go to the turns; without that, a caller that rolls back and starts over would collect blocks.
        loop_turns()
        {
            ArenaState& caller = arena_state();
            ArenaBlock* b = caller.cur ? caller.cur->next : nullptr;
            if (!b) return;
            caller.cur->next = nullptr;
            caller.tail = caller.cur;
            while (b)
            {
                ArenaBlock* next = b->next;
                arena_spares().put(b);
                b = next;
            }
        }
        ~loop_turns()
        {
            arena_release(states_[1 - last_]);
            arena_adopt(arena_state(), states_[last_]);
        }
        loop_turns(const loop_turns&) = delete;
        loop_turns& operator=(const loop_turns&) = delete;

    private:
        friend class loop_turn;
        ArenaState states_[2];
        int last_ = 0;
    };

    class loop_turn
    {
    public:
        explicit loop_turn(loop_turns& turns) : turns_(turns), exchange_(arena_state(), emptied(turns)) {}
        ~loop_turn() { if (!cancelled_) turns_.last_ = 1 - turns_.last_; }
        void cancel() { cancelled_ = true; }
        loop_turn(const loop_turn&) = delete;
        loop_turn& operator=(const loop_turn&) = delete;

        template <class... Ts>
        void keep(Ts&... values) const
        {
            const Keep keep{ turns_.states_[turns_.last_] };
            (visit_arrays(keep, values), ...);
        }

    private:
        struct Keep
        {
            const ArenaState& before;
            template <class T> void operator()(Array<T>& xs) const
            {
                if (xs.count > 0 && arena_owns(before, address(xs.data)))
                    xs = array_copy(xs);
            }
#ifdef __CUDACC__
            template <class T> static const void* address(const ArrayData<T>& data) { return reinterpret_cast<const void*>(data.at & ~card::absent); }
#else
            static const void* address(const void* data) { return data; }
#endif
        };

        static ArenaState& emptied(loop_turns& turns)
        {
            ArenaState& s = turns.states_[1 - turns.last_];
            arena_release(s);
            return s;
        }

        bool cancelled_ = false;
        loop_turns& turns_;
        ArenaExchange exchange_;
    };
