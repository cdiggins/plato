// card: copies of arrays in the memory of a graphics card. Empty unless nvcc compiles the program.
// A fragment of plato_cpu.hpp: included by it, in order, inside namespace plato. Not self-contained.
//
// An array keeps the address the arena gave it, whichever machine filled it. The result of a kernel exists only on the card at
// first; the high bit of its address (card::absent) says so, and the first read on the host fetches the whole array. An
// array of the host goes to the card when a kernel first uses it. Arrays never change, so both copies stay valid until
// the arena releases the address, which it reports with card::forget.
//
// All copies happen in the order of the calls (the default stream of CUDA), so memory that forget releases may be given to the next
// kernel while an earlier one still runs.

#ifdef __CUDACC__
    namespace card
    {
        constexpr uintptr_t absent = uintptr_t(1) << 63;

        inline void must(cudaError_t e)
        {
            if (e == cudaSuccess) return;
            std::fprintf(stderr, "CUDA: %s\n", cudaGetErrorString(e));
            PLATO_STOP();
        }

        struct Copy
        {
            size_t bytes;
            unsigned char* on_card;
            bool on_host;
        };

        // The functions that Launch calls need the lock that it holds; the others take the lock themselves.
        class Memory
        {
        public:
            // The address on the card of `bytes` bytes that the host knows at p; copies them there when they are not on it.
            // Memory outside the arena can change without notice, so its copy lasts for one launch.
            void* for_kernel(const void* p, size_t bytes)
            {
                const auto at = reinterpret_cast<uintptr_t>(p) & ~absent;
                const auto held = find(at);
                if (held != copies_.end() && at + bytes <= held->first + held->second.bytes)
                    return held->second.on_card + (at - held->first);
                unsigned char* to = take(bytes);
                must(cudaMemcpy(to, reinterpret_cast<const void*>(at), bytes, cudaMemcpyHostToDevice));
                if (in_arena(at)) hold_copy(at, { bytes, to, true });
                else passing_.push_back({ bytes, to, true });
                return to;
            }

            // Room on the card for `bytes` bytes that a kernel will write. The host knows them at p.
            void* for_result(void* p, size_t bytes)
            {
                const auto at = reinterpret_cast<uintptr_t>(p) & ~absent;
                unsigned char* to = take(bytes);
                hold_copy(at, { bytes, to, false });
                return to;
            }

            // For arrays that a kernel changes in place: the host's copy is out of date.
            void changed_on_card(const void* p)
            {
                const auto held = find(reinterpret_cast<uintptr_t>(p) & ~absent);
                if (held == copies_.end()) PLATO_STOP();
                held->second.on_host = false;
                epoch_.fetch_add(1);
            }

            std::unique_lock<std::mutex> begin_launch() { return std::unique_lock<std::mutex>(lock_); }
            void end_launch()
            {
                for (const auto& c : passing_) spare_[c.bytes].push_back(c.on_card);
                passing_.clear();
            }

            // The address of an absent array, or of a place in one, after making sure that the host has its elements.
            const void* for_host(uintptr_t marked)
            {
                struct Seen { uintptr_t from, to; size_t epoch; };
                static thread_local Seen seen{ 0, 0, 0 };
                const uintptr_t at = marked & ~absent;
                if (at >= seen.from && at < seen.to && seen.epoch == epoch_.load(std::memory_order_acquire))
                    return reinterpret_cast<const void*>(at);
                std::lock_guard<std::mutex> hold(lock_);
                const auto held = find(at);
                if (held == copies_.end()) PLATO_STOP();
                if (!held->second.on_host)
                {
                    must(cudaMemcpy(reinterpret_cast<void*>(held->first), held->second.on_card, held->second.bytes, cudaMemcpyDeviceToHost));
                    held->second.on_host = true;
                }
                seen = { held->first, held->first + held->second.bytes, epoch_.load() };
                return reinterpret_cast<const void*>(at);
            }

            // The arena released the addresses from `from` up to `to`.
            void forget(const void* from, const void* to)
            {
                if (count_.load(std::memory_order_acquire) == 0) return;
                std::lock_guard<std::mutex> hold(lock_);
                auto held = copies_.lower_bound(reinterpret_cast<uintptr_t>(from));
                while (held != copies_.end() && held->first < reinterpret_cast<uintptr_t>(to))
                    held = drop(held);
            }

            void arena_block(const void* from, const void* to)
            {
                std::lock_guard<std::mutex> hold(lock_);
                blocks_[reinterpret_cast<uintptr_t>(from)] = reinterpret_cast<uintptr_t>(to);
            }
            void arena_block_freed(const void* from)
            {
                std::lock_guard<std::mutex> hold(lock_);
                blocks_.erase(reinterpret_cast<uintptr_t>(from));
            }

            // Bytes taken from the card, in use or kept for the next array of the same size.
            size_t bytes()
            {
                std::lock_guard<std::mutex> hold(lock_);
                return taken_;
            }

        private:
            using Copies = std::map<uintptr_t, Copy>;

            // The copy whose addresses contain `at`.
            Copies::iterator find(uintptr_t at)
            {
                auto held = copies_.upper_bound(at);
                if (held == copies_.begin()) return copies_.end();
                --held;
                return at < held->first + held->second.bytes ? held : copies_.end();
            }
            bool in_arena(uintptr_t at) const
            {
                auto block = blocks_.upper_bound(at);
                return block != blocks_.begin() && at < (--block)->second;
            }
            Copies::iterator drop(Copies::iterator held)
            {
                spare_[held->second.bytes].push_back(held->second.on_card);
                count_.fetch_sub(1);
                epoch_.fetch_add(1);
                return copies_.erase(held);
            }
            void hold_copy(uintptr_t at, const Copy& copy)
            {
                // The kernel being prepared may have been given the old copy, so that one waits for end_launch.
                const auto old = copies_.find(at);
                if (old != copies_.end())
                {
                    passing_.push_back(old->second);
                    count_.fetch_sub(1);
                    epoch_.fetch_add(1);
                    copies_.erase(old);
                }
                copies_[at] = copy;
                count_.fetch_add(1);
            }
            // The passes of a solver ask for the same few sizes again and again, so a released array waits for one of its size.
            unsigned char* take(size_t bytes)
            {
                auto& same = spare_[bytes];
                if (!same.empty())
                {
                    unsigned char* p = same.back();
                    same.pop_back();
                    return p;
                }
                void* p = nullptr;
                if (cudaMalloc(&p, bytes) != cudaSuccess)
                {
                    cudaGetLastError();
                    for (auto& size : spare_)
                    {
                        for (auto* q : size.second) must(cudaFree(q));
                        taken_ -= size.first * size.second.size();
                        size.second.clear();
                    }
                    must(cudaMalloc(&p, bytes));
                }
                taken_ += bytes;
                return static_cast<unsigned char*>(p);
            }

            std::mutex lock_;
            Copies copies_;
            std::vector<Copy> passing_;   // copies that become spare when the launch ends
            std::map<size_t, std::vector<unsigned char*>> spare_;
            std::map<uintptr_t, uintptr_t> blocks_;
            size_t taken_ = 0;
            std::atomic<size_t> count_{ 0 }, epoch_{ 1 };
        };

        // Never destroyed: arenas of threads that end late still report to it, and the driver frees the card's memory with the process.
        inline Memory& memory()
        {
            static Memory& m = *new Memory;
            return m;
        }

        // From the first question for an address on the card to the launch of the kernel that uses it. No other thread changes
        // what is where in between. The arena reports to the same lock, so nothing is allocated during a launch.
        class Launch
        {
        public:
            Launch() : on_card(memory()), hold_(on_card.begin_launch()) {}
            ~Launch() { on_card.end_launch(); }
            Launch(const Launch&) = delete;
            Launch& operator=(const Launch&) = delete;
            Memory& on_card;
        private:
            std::unique_lock<std::mutex> hold_;
        };
    }

    // The place of an array's elements: an address of the host with the mark card::absent, or inside a kernel one of the card.
    template <class T>
    struct ArrayData
    {
        uintptr_t at = 0;
        ArrayData() = default;
        PLATO_CELL ArrayData(const T* p) : at(reinterpret_cast<uintptr_t>(p)) {}
        PLATO_CELL operator const T*() const
        {
#ifndef __CUDA_ARCH__
            if (at & card::absent)
                return static_cast<const T*>(card::memory().for_host(at));
#endif
            return reinterpret_cast<const T*>(at);
        }
        // The place i elements further on, without a read.
        PLATO_CELL ArrayData from(int32_t i) const
        {
            ArrayData r;
            r.at = at + static_cast<uintptr_t>(i) * sizeof(T);
            return r;
        }
    };
    template <class T> PLATO_CELL inline ArrayData<T> array_from(ArrayData<T> data, int32_t i) { return data.from(i); }
#else
    template <class T> using ArrayData = const T*;
    template <class T> inline const T* array_from(const T* data, int32_t i) { return data + i; }
#endif
