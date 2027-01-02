// File transport only. The Plato writer owns names, ordering and content.
#include "cpu.cpp"
#include "../benchmark/paired.hpp"
#include <algorithm>
#include <filesystem>
#include <fstream>
#include <iterator>

int main(int argc, char** argv)
{
    if (argc < 5) return 2;
    std::ifstream source(argv[1], std::ios::binary);
    std::ifstream config(argv[3]);
    if (!source || !config) return 2;
    const std::string bytes(std::istreambuf_iterator<char>{source}, {});
    const std::string defaults(std::istreambuf_iterator<char>{config}, {});
    std::vector<p_CpuArtifact> headers;
    for (int i = 5; i < argc; ++i) {
        std::ifstream stream(argv[i]);
        if (!stream) return 2;
        headers.emplace_back(std::filesystem::path(argv[i]).filename().string(),
            std::string(std::istreambuf_iterator<char>{stream}, {}));
    }
    auto compile = [&] {
        auto result = p_CpuWrite(p_ParseSource(bytes), defaults);
        if (!result.empty()) result.insert(result.end(), headers.begin(), headers.end());
        return result;
    };
    const auto files = compile();
    if (files.empty()) return 1;
    for (const auto& file : files) {
        std::ofstream out(std::filesystem::path(argv[2]) / file.p_Name, std::ios::binary);
        if (!(out << file.p_Content).flush()) return 2;
    }
    const auto trials = std::stoi(argv[4]);
    if (!trials) return 0;
    return measure_trials(trials, true, compile, [&](const auto& actual) {
        return std::equal(files.begin(), files.end(), actual.begin(), actual.end(),
            [](const auto& a, const auto& b) { return a.BootValues() == b.BootValues(); });
    });
}
