#pragma once
#include <fstream>

// Keep the merged buffer and file-relative offsets stable. Plato identifies
// the optional header before the next file can extend the document.
static bool append_source(std::string& bytes, const char* name)
{
    std::ifstream file(name, std::ios::binary | std::ios::ate);
    const auto length = file.tellg();
    if (length < 0 || length > INT32_MAX - static_cast<int64_t>(bytes.size()))
        return false;
    const auto start = bytes.size();
    bytes.resize(start + static_cast<size_t>(length));
    if (!file.seekg(0).read(bytes.data() + start, length)) return false;
#ifdef PLATO_SELF_HOSTED
    boot::Arena scope;
    const auto header = p_BootModuleHeader(bytes, p_ByteOffset(static_cast<p_Integer>(start)));
    for (auto i = header.p_Start.p_Value; i < header.p_End.p_Value; ++i)
        if (bytes[i] != '\r' && bytes[i] != '\n') bytes[i] = ' ';
#endif
    return true;
}
