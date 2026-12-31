#pragma once
#include <charconv>
#include <algorithm>

// UTF-16 ordering is ordinal and independent of the host locale.
inline bool p_LessThanOrEquals(p_Character a, p_Character b) { return a <= b; }
inline bool p_LessThanOrEquals(const p_String& a, const p_String& b)
{
    return !std::lexicographical_compare(b.begin(), b.end(), a.begin(), a.end());
}

inline p_String p_Substring(const p_String& text, p_Integer start, p_Integer count)
{
    const auto from = std::max<std::int64_t>(0, start);
    const auto end = std::min<std::int64_t>(text.size(), std::int64_t(start) + count);
    if (end <= from) return {};
#ifdef PLATO_BOOT_ARENA
    return p_String(text.substr(from, end - from));
#else
    return p_String(text.data() + from, static_cast<std::size_t>(end - from));
#endif
}

// from_chars reports overflow and underflow alike. On that rare path,
// distinguish them using the position of the first significant digit.
inline bool BootUnderflow(std::string_view magnitude)
{
    const auto e = magnitude.find_first_of("eE");
    const auto digits = magnitude.substr(0, e);
    const auto first = digits.find_first_not_of("0.");
    if (first == digits.npos) return true;
    const auto point = std::min(digits.find('.'), digits.size());
    std::int64_t exponent = 0;
    if (e != magnitude.npos) {
        const auto start = magnitude.data() + e + 1;
        const auto parsed = std::from_chars(start + (*start == '+'), magnitude.data() + magnitude.size(), exponent);
        if (parsed.ec == std::errc::result_out_of_range) return *start == '-';
    }
    return exponent < std::int64_t(first) - std::int64_t(point) + (first < point);
}

// Both byte views and numeric UTF-16 text use the same decimal grammar.
// Require full consumption and reject the non-finite forms accepted by C++.
inline bool BootParseNumber(std::string_view text, p_Number& result)
{
    result = 0;
    const bool negative = !text.empty() && text.front() == '-';
    if (negative || (!text.empty() && text.front() == '+')) text.remove_prefix(1);
    if (text.empty() || text.front() == '-') return false;
    const auto last = text.data() + text.size();
    p_Number value = 0;
    const auto parsed = std::from_chars(text.data(), last, value);
    if (parsed.ptr != last) return false;
    if (parsed.ec == std::errc::result_out_of_range) {
        if (!BootUnderflow(text)) return false;
        value = 0;
    } else if (parsed.ec != std::errc{} || !std::isfinite(value)) return false;
    result = negative ? -value : value;
    return true;
}

inline std::string BootAsciiDigits(const p_String& text)
{
    std::string ascii;
    ascii.reserve(text.size());
    for (auto unit : text) {
        if (unit > 127) return {};
        ascii.push_back(static_cast<char>(unit));
    }
    return ascii;
}

inline bool BootParseInteger(std::string_view text, p_Integer& result)
{
    result = 0;
    if (!text.empty() && text.front() == '+') {
        text.remove_prefix(1);
        if (!text.empty() && text.front() == '-') return false;
    }
    if (text.empty()) return false;
    p_Integer value;
    const auto end = text.data() + text.size();
    const auto parsed = std::from_chars(text.data(), end, value);
    if (parsed.ec != std::errc{} || parsed.ptr != end) return false;
    result = value;
    return true;
}

inline bool p_IsNumberText(const p_String& s)
{
    p_Number value;
    return BootParseNumber(BootAsciiDigits(s), value);
}
inline p_Number p_NumberFromText(const p_String& s)
{
    p_Number value;
    BootParseNumber(BootAsciiDigits(s), value);
    return value;
}
inline bool p_IsIntegerText(const p_String& s)
{
    p_Integer value;
    return BootParseInteger(BootAsciiDigits(s), value);
}
inline p_Integer p_IntegerFromText(const p_String& s)
{
    p_Integer value;
    BootParseInteger(BootAsciiDigits(s), value);
    return value;
}

// The invariant .NET round-trip form uses plain digits for exponents
// -4 through 16. Keep the shortest digits returned by to_chars.
inline p_String p_NumberToShortestString(p_Number x)
{
    if (std::isnan(x)) return u"NaN"_plato;
    if (std::isinf(x)) return x < 0 ? u"-Infinity"_plato : u"Infinity"_plato;
    if (x == 0) return std::signbit(x) ? u"-0"_plato : u"0"_plato;
    char data[32];
    const auto end = std::to_chars(data, data + sizeof data, x, std::chars_format::scientific).ptr;
    auto e = std::find(data, end, 'e');
    int exponent = 0;
    std::from_chars(e + 1 + (e[1] == '+'), end, exponent);
    if (exponent < -4 || exponent >= 17) {
        *e = 'E';
        return p_ToText(p_Bytes(data, end - data));
    }
    auto digits = data + (x < 0);
    const auto n = std::remove(digits, e, '.') - digits;
    std::string text = x < 0 ? "-" : "";
    const auto point = exponent + 1;
    if (point <= 0) text.append("0.").append(-point, '0').append(digits, n);
    else if (point >= n) text.append(digits, n).append(point - n, '0');
    else text.append(digits, point).append(".").append(digits + point, n - point);
    return p_ToText(text);
}
