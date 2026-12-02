////////////////////////////////////////////////////////////////////////////
//
// MonoGame Homebrew Toolkit addition to the IL2C runtime (see tools/translator/il2c/README.md):
// Int32/Int64/UInt32 ToString(string format), as .NET formats integers with the invariant
// culture (games run with en-US numbers on every console).
//
// Standard formats: D/d, G/g, X/x, N/n, F/f with an optional precision. Custom formats:
// '0' and '#' placeholders, ',' grouping, '.' with following '0's, literals ('...', "...",
// '\'), up to three ';' sections (positive; negative; zero). Not supported (formatted as
// literal or ignored): '%', '‰', 'E' exponents, scaling commas.
//
////////////////////////////////////////////////////////////////////////////

#include "il2c_private.h"

#define MGRT_FMT_MAX 160

typedef struct {
    wchar_t text[MGRT_FMT_MAX];
    int     length;
} mgrt_fmt_buffer;

static void mgrt_put(mgrt_fmt_buffer* b, wchar_t c)
{
    if (b->length < MGRT_FMT_MAX - 1) b->text[b->length++] = c;
}

static void mgrt_put_grouped(mgrt_fmt_buffer* b, const wchar_t* digits, int count)
{
    int i;
    for (i = 0; i < count; i++) {
        if (i > 0 && (count - i) % 3 == 0) mgrt_put(b, L',');
        mgrt_put(b, digits[i]);
    }
}

static System_String* mgrt_result(mgrt_fmt_buffer* b)
{
    b->text[b->length] = 0;
    return il2c_new_string(b->text);
}

// Formats one ';' section [start, end) of a custom format for the magnitude `digits`.
static void mgrt_custom_section(mgrt_fmt_buffer* b, const wchar_t* start, const wchar_t* end,
                              const wchar_t* digits, int ndigits, bool zero, bool sign)
{
    const wchar_t* p;
    int placeholders = 0, first_zero = -1, decimal_zeros = 0;
    bool in_decimal = false, grouping = false, seen_placeholder = false;
    wchar_t quote = 0;

    // Pass 1: the shape of the integer part.
    for (p = start; p < end; p++) {
        wchar_t c = *p;
        if (quote) { if (c == quote) quote = 0; continue; }
        if (c == L'\'' || c == L'"') { quote = c; continue; }
        if (c == L'\\') { if (p + 1 < end) p++; continue; }
        if (c == L'.') { in_decimal = true; continue; }
        if (c == L'0' || c == L'#') {
            if (in_decimal) { if (c == L'0') decimal_zeros++; }
            else {
                if (c == L'0' && first_zero < 0) first_zero = placeholders;
                placeholders++;
                seen_placeholder = true;
            }
            continue;
        }
        if (c == L',' && !in_decimal && seen_placeholder) grouping = true;
    }

    {
        int min_digits = first_zero >= 0 ? placeholders - first_zero : 0;
        wchar_t padded[48];
        int n = 0, i, k = 0;
        bool decimal_done = false;

        if (!(zero && min_digits == 0)) {
            for (i = ndigits; i < min_digits && n < 40; i++) padded[n++] = L'0';
            for (i = 0; i < ndigits; i++) padded[n++] = digits[i];
        }
        if (sign && n > 0) mgrt_put(b, L'-');

        quote = 0;
        in_decimal = false;
        for (p = start; p < end; p++) {
            wchar_t c = *p;
            if (quote) { if (c == quote) quote = 0; else mgrt_put(b, c); continue; }
            if (c == L'\'' || c == L'"') { quote = c; continue; }
            if (c == L'\\') { if (p + 1 < end) mgrt_put(b, *++p); continue; }
            if (c == L'.') {
                if (!decimal_done && decimal_zeros > 0) {
                    mgrt_put(b, L'.');
                    for (i = 0; i < decimal_zeros; i++) mgrt_put(b, L'0');
                }
                decimal_done = true;
                in_decimal = true;
                continue;
            }
            if (c == L'0' || c == L'#') {
                if (in_decimal) continue;
                if (grouping) {
                    if (k == 0) mgrt_put_grouped(b, padded, n);
                } else {
                    int position = placeholders - k - 1;   // digit position from the right
                    if (k == 0) for (i = 0; i < n - placeholders; i++) mgrt_put(b, padded[i]);
                    if (position < n) mgrt_put(b, padded[n - 1 - position]);
                }
                k++;
                continue;
            }
            if (c == L',') continue;
            mgrt_put(b, c);
        }
    }
}

System_String* il2c_xr_format_integer(int64_t value, bool is_unsigned, int bits, System_String* format)
{
    const wchar_t* f = (format != NULL) ? format->string_body__ : NULL;
    mgrt_fmt_buffer b;
    wchar_t digits[24];
    int ndigits = 0, i;
    uint64_t magnitude;
    bool negative = false;

    b.length = 0;
    if (is_unsigned) magnitude = (uint64_t)value;
    else if (value < 0) { negative = true; magnitude = (uint64_t)(-(value + 1)) + 1u; }
    else magnitude = (uint64_t)value;
    {
        wchar_t tmp[24];
        int t = 0;
        uint64_t m = magnitude;
        do { tmp[t++] = (wchar_t)(L'0' + (int)(m % 10u)); m /= 10u; } while (m != 0u);
        while (t > 0) digits[ndigits++] = tmp[--t];
    }

    if (f == NULL || f[0] == 0) {
        if (negative) mgrt_put(&b, L'-');
        for (i = 0; i < ndigits; i++) mgrt_put(&b, digits[i]);
        return mgrt_result(&b);
    }

    // Standard format: one letter and an optional precision of up to two digits.
    if (((f[0] >= L'A' && f[0] <= L'Z') || (f[0] >= L'a' && f[0] <= L'z')) &&
        (f[1] == 0 || (f[1] >= L'0' && f[1] <= L'9' && (f[2] == 0 || (f[2] >= L'0' && f[2] <= L'9' && f[3] == 0))))) {
        int precision = f[1] == 0 ? -1 : (f[2] == 0 ? f[1] - L'0' : (f[1] - L'0') * 10 + (f[2] - L'0'));
        switch (f[0]) {
        case L'D': case L'd': case L'G': case L'g':
            if (negative) mgrt_put(&b, L'-');
            for (i = ndigits; i < precision; i++) mgrt_put(&b, L'0');
            for (i = 0; i < ndigits; i++) mgrt_put(&b, digits[i]);
            return mgrt_result(&b);
        case L'X': case L'x': {
            uint64_t u = (uint64_t)value;
            wchar_t hex[20];
            int nh = 0;
            const wchar_t* set = f[0] == L'X' ? L"0123456789ABCDEF" : L"0123456789abcdef";
            if (bits < 64) u &= ((uint64_t)1 << bits) - 1u;
            do { hex[nh++] = set[u & 15u]; u >>= 4; } while (u != 0u);
            for (i = nh; i < precision; i++) mgrt_put(&b, L'0');
            while (nh > 0) mgrt_put(&b, hex[--nh]);
            return mgrt_result(&b);
        }
        case L'N': case L'n': case L'F': case L'f':
            if (precision < 0) precision = 2;
            if (negative) mgrt_put(&b, L'-');
            if (f[0] == L'N' || f[0] == L'n') mgrt_put_grouped(&b, digits, ndigits);
            else for (i = 0; i < ndigits; i++) mgrt_put(&b, digits[i]);
            if (precision > 0) {
                mgrt_put(&b, L'.');
                for (i = 0; i < precision; i++) mgrt_put(&b, L'0');
            }
            return mgrt_result(&b);
        default:
            il2c_throw_formatexception__();
        }
    }

    // Custom format: sections positive;negative;zero.
    {
        const wchar_t* sections[3];
        const wchar_t* ends[3];
        int count = 0;
        const wchar_t* p = f;
        wchar_t quote = 0;
        sections[0] = f;
        for (; *p; p++) {
            if (quote) { if (*p == quote) quote = 0; continue; }
            if (*p == L'\'' || *p == L'"') { quote = *p; continue; }
            if (*p == L'\\') { if (p[1]) p++; continue; }
            if (*p == L';' && count < 2) { ends[count++] = p; sections[count] = p + 1; }
        }
        ends[count++] = p;

        if (magnitude == 0u && count == 3 && ends[2] > sections[2])
            mgrt_custom_section(&b, sections[2], ends[2], digits, ndigits, true, false);
        else if (negative && count >= 2 && ends[1] > sections[1])
            mgrt_custom_section(&b, sections[1], ends[1], digits, ndigits, magnitude == 0u, false);
        else
            mgrt_custom_section(&b, sections[0], ends[0], digits, ndigits, magnitude == 0u, negative);
    }
    return mgrt_result(&b);
}

System_String* System_Int32_ToString__System_String(int32_t* this__, System_String* format)
{
    il2c_assert(this__ != NULL);
    return il2c_xr_format_integer(*this__, false, 32, format);
}

System_String* System_Int64_ToString__System_String(int64_t* this__, System_String* format)
{
    il2c_assert(this__ != NULL);
    return il2c_xr_format_integer(*this__, false, 64, format);
}

System_String* System_UInt32_ToString__System_String(uint32_t* this__, System_String* format)
{
    il2c_assert(this__ != NULL);
    return il2c_xr_format_integer((int64_t)*this__, true, 32, format);
}

// Seed of `new System.Random()` (framework/bcl/System/Random.cs): MGRT_SEED, a fixed seed in
// the deterministic test mode (MGRT_FRAMES), otherwise the clock.
#include <stdlib.h>
#include <time.h>

int32_t mgrt_bcl_random_seed(void)
{
    const char* seed = getenv("MGRT_SEED");
    if (seed != NULL) return (int32_t)strtol(seed, NULL, 10);
    if (getenv("MGRT_FRAMES") != NULL) return 1;
    return (int32_t)((uint32_t)time(NULL) * 2654435761u ^ (uint32_t)clock());
}

// Clock of System.Diagnostics.Stopwatch (framework/bcl): microseconds, monotonic.
#if defined(_arch_dreamcast)
#include <kos/timer.h>   // KallistiOS (static inline)
int64_t mgrt_bcl_timestamp_us(void)
{
    return (int64_t)timer_us_gettime64();
}
#else
int64_t mgrt_bcl_timestamp_us(void)
{
    struct timespec ts;
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return (int64_t)ts.tv_sec * 1000000 + ts.tv_nsec / 1000;
}
#endif
