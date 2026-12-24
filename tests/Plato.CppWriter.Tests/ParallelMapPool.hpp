// ParallelMapPool.hpp: a fixed set of waiting threads behind a plato::ParallelExecutor, for the tests of
// ParallelMapRange (ParallelMapCheck.cpp, ParallelMapTests.cs). A host brings its own pool.
//
// run(participants, body, context) calls body(context, slot) once for every slot in 0..participants-1 and returns
// when every call has returned. The caller takes slot 0 and then every slot no thread has taken yet, so a call never
// waits for a thread that is slow to wake. Only as many threads are woken as there are slots left for them.
// One run at a time: run is not reentrant, which ParallelMapRange guarantees by keeping nested calls serial.
#pragma once
#include "plato_cpu.hpp"
#include <condition_variable>
#include <mutex>
#include <thread>
#include <vector>

namespace plato
{
    class ParallelPool
    {
    public:
        // threads counts the caller: threads - 1 are started.
        explicit ParallelPool(int threads) : threads_(threads < 1 ? 1 : threads)
        {
            for (int i = 1; i < threads_; ++i)
                workers_.emplace_back([this] { loop(); });
        }
        ~ParallelPool()
        {
            {
                std::lock_guard<std::mutex> lock(m_);
                stop_ = true;
            }
            wake_.notify_all();
            for (auto& w : workers_) w.join();
        }
        ParallelPool(const ParallelPool&) = delete;
        ParallelPool& operator=(const ParallelPool&) = delete;

        int threads() const { return threads_; }

        ParallelExecutor executor()
        {
            ParallelExecutor e;
            e.threads = threads_;
            e.self = this;
            e.run = [](void* self, int participants, void (*body)(void*, int), void* context) {
                static_cast<ParallelPool*>(self)->run(participants, body, context);
            };
            return e;
        }

        void run(int participants, void (*body)(void*, int), void* context)
        {
            if (participants <= 0)
                return;
            if (participants == 1 || threads_ <= 1)
            {
                for (int j = 0; j < participants; ++j) body(context, j);
                return;
            }
            {
                std::lock_guard<std::mutex> lock(m_);
                body_ = body;
                context_ = context;
                total_ = participants;
                next_ = 1;
                running_ = 0;
            }
            const int wanted = participants - 1;
            if (wanted >= threads_ - 1) wake_.notify_all();
            else for (int i = 0; i < wanted; ++i) wake_.notify_one();
            body(context, 0);
            std::unique_lock<std::mutex> lock(m_);
            while (next_ < total_)
            {
                const int slot = next_++;
                lock.unlock();
                body(context, slot);
                lock.lock();
            }
            done_.wait(lock, [this] { return running_ == 0; });
            body_ = nullptr;
            total_ = 0;
        }

    private:
        void loop()
        {
            std::unique_lock<std::mutex> lock(m_);
            for (;;)
            {
                wake_.wait(lock, [this] { return stop_ || next_ < total_; });
                if (stop_)
                    return;
                const int slot = next_++;
                ++running_;
                auto* body = body_;
                void* context = context_;
                lock.unlock();
                body(context, slot);
                lock.lock();
                if (--running_ == 0)
                    done_.notify_one();
            }
        }

        int threads_;
        std::vector<std::thread> workers_;
        std::mutex m_;
        std::condition_variable wake_, done_;
        void (*body_)(void*, int) = nullptr;
        void* context_ = nullptr;
        int total_ = 0, next_ = 0, running_ = 0;
        bool stop_ = false;
    };
}
