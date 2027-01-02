#pragma once
#include <chrono>
#include <iostream>

// Warm both workers before starting the alternating request protocol.
// Neither IPC nor checking the returned product is timed.
template<class Run, class Verify>
int measure_trials(int trials, bool paired, Run run, Verify verify)
{
    using clock = std::chrono::steady_clock;
    for (int i = -3; i < trials; ++i) {
        if (paired && i >= 0 && std::cin.get() != 'r') return 2;
        const auto start = clock::now();
        const auto actual = run();
        const auto elapsed = clock::now() - start;
        if (!verify(actual)) return 1;
        if (i >= 0)
            std::cout << "ns " << std::chrono::duration_cast<std::chrono::nanoseconds>(elapsed).count() << std::endl;
    }
    return 0;
}
