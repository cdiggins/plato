#include "plato_types.hpp"
#include "plato_functions.hpp"
#include <iostream>
int main() {
    if (!plato::Law_CorePipelineFactorial()) return 1;
    std::cout << plato::StringToUtf8(plato::CoreFactorialCpp());
}
