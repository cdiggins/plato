// Compiles one Plato file to LLVM IR, or to C++ if the output ends in .cpp. With --serve it stays running, reads "input<TAB>output" lines, and answers each with
// "ok <microseconds>" or "error <message>". The time covers reading, compiling and writing.
#include "plato_types.hpp"
#include "plato_functions.hpp"
#include <chrono>
#include <fstream>
#include <iostream>
#include <iterator>
#include <string>

static bool compile(const std::string& input, const std::string& output, std::string& message)
{
    std::ifstream file(input, std::ios::binary);
    if (!file) {
        message = "cannot read " + input;
        return false;
    }
    const std::string bytes{std::istreambuf_iterator<char>(file), {}};
    const auto source = plato::make_bytes(bytes.data(), static_cast<int32_t>(bytes.size()));
    const bool cpp = output.size() > 4 && output.compare(output.size() - 4, 4, ".cpp") == 0;
    const auto result = cpp ? plato::CoreCompile(source) : plato::CoreCompileLlvmSource(source);
    if (result.Kind == result.Kind_Err) {
        const auto& error = result.As_Err.Error;
        message = input + " bytes [" + std::to_string(error.Start) + ", " + std::to_string(error.End) + "): expected "
            + plato::StringToUtf8(error.Expected) + ", found " + plato::StringToUtf8(error.Found);
        return false;
    }
    std::ofstream out(output, std::ios::binary);
    out << plato::StringToUtf8(result.As_Ok.Value);
    out.close();
    if (!out) message = "cannot write " + output;
    return bool(out);
}

int main(int argc, char** argv)
{
    std::string message;
    if (argc == 2 && std::string(argv[1]) == "--serve") {
        for (std::string line; std::getline(std::cin, line);) {
            const auto tab = line.find('\t');
            const auto start = std::chrono::steady_clock::now();
            const bool done = tab != std::string::npos && compile(line.substr(0, tab), line.substr(tab + 1), message);
            const std::chrono::duration<double, std::micro> time = std::chrono::steady_clock::now() - start;
            if (done) std::cout << "ok " << static_cast<long long>(time.count()) << std::endl;
            else std::cout << "error " << (tab == std::string::npos ? "no tab in the request" : message) << std::endl;
        }
        return 0;
    }
    if (argc != 3) {
        std::cerr << "usage: corellvm input.plato output.ll|output.cpp\n       corellvm --serve\n";
        return 2;
    }
    if (compile(argv[1], argv[2], message)) return 0;
    std::cerr << message << '\n';
    return 1;
}
