// File transport only. The Plato writer owns names, ordering and content.
#include "cpu.cpp"
#include <filesystem>
#include <fstream>
#include <iterator>

int main(int argc, char** argv)
{
    if (argc != 4) return 2;
    std::ifstream source(argv[1], std::ios::binary);
    std::ifstream config(argv[3]);
    if (!source || !config) return 2;
    const std::string bytes(std::istreambuf_iterator<char>{source}, {});
    const std::string defaults(std::istreambuf_iterator<char>{config}, {});
    const auto files = p_CpuWrite(p_ParseSource(bytes), defaults);
    if (files.empty()) return 1;
    for (const auto& file : files) {
        std::ofstream out(std::filesystem::path(argv[2]) / file.p_Name, std::ios::binary);
        if (!(out << file.p_Content).flush()) return 2;
    }
}
