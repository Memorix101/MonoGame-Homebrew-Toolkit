////////////////////////////////////////////////////////////////////////////
//
// MonoGame Homebrew Toolkit addition to the IL2C runtime (fix 55): Single/Double ToString() and
// ToString(string format) as .NET 8 formats them with the invariant culture.
//
// - ToString(), "R", "G": the shortest digits that parse back to the same value; scientific
//   ("1E+17", "1.5E-05") when the exponent is >= 17 (double) / >= 9 (float) or <= -5.
// - "F", "N", "E", "P" (+ precision): the exact binary value rounded by printf (an exact tie
//   goes to the even digit, as .NET does: 2.5.ToString("F0") is "2").
// - "G<n>": n significant digits, scientific when the exponent is >= n or <= -5.
// - Custom formats ("0.00", "#,##0.0#", "0.###"): the value is first rounded to 15 (double) or
//   7 (float) significant digits, then to the format's decimals, ties away from zero
//   (2.5.ToString("0") is "3"), as .NET does.
// NaN, Infinity and -Infinity print as such for every format.
//
////////////////////////////////////////////////////////////////////////////

#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "il2c_private.h"

#define MGRT_NUM_MAX 400

typedef struct {
    char text[MGRT_NUM_MAX];
    int  length;
} mgrt_buf;

static void put(mgrt_buf* b, char c) { if (b->length < MGRT_NUM_MAX - 1) b->text[b->length++] = c; }
static void puts_(mgrt_buf* b, const char* s) { while (*s) put(b, *s++); }

static System_String* to_string(mgrt_buf* b)
{
    wchar_t w[MGRT_NUM_MAX];
    int i;
    for (i = 0; i < b->length; i++) w[i] = (wchar_t)(unsigned char)b->text[i];
    w[b->length] = 0;
    return il2c_new_string(w);
}

// Decimal digits of |v| and the exponent e of the first digit (value = d.ddd x 10^e), from
// printf's %.Ne (correctly rounded, ties to even on exact ties).
static int digits_of(double v, int significant, char* digits, int* exponent)
{
    char tmp[64];
    int n = 0, i;
    snprintf(tmp, sizeof(tmp), "%.*e", significant - 1, fabs(v));
    for (i = 0; tmp[i] != 0 && tmp[i] != 'e'; i++)
        if (tmp[i] >= '0' && tmp[i] <= '9') digits[n++] = tmp[i];
    digits[n] = 0;
    *exponent = atoi(tmp + i + 1);
    return n;
}

// The shortest digits that read back as the same float (single) or double.
static int shortest_digits(double v, bool single, char* digits, int* exponent)
{
    int p, max = single ? 9 : 17;
    for (p = 1; p < max; p++)
    {
        char tmp[64];
        snprintf(tmp, sizeof(tmp), "%.*e", p - 1, fabs(v));
        if (single ? (strtof(tmp, NULL) == (float)fabs(v)) : (strtod(tmp, NULL) == fabs(v))) break;
    }
    int n = digits_of(v, p, digits, exponent);
    while (n > 1 && digits[n - 1] == '0') digits[--n] = 0;
    return n;
}

static void put_exponent(mgrt_buf* b, char e, int exponent, int minDigits)
{
    char tmp[16];
    int n, i;
    put(b, e);
    put(b, exponent < 0 ? '-' : '+');
    n = snprintf(tmp, sizeof(tmp), "%d", exponent < 0 ? -exponent : exponent);
    for (i = n; i < minDigits; i++) put(b, '0');
    puts_(b, tmp);
}

// "G" layout of given digits: fixed when -5 < exponent < limit, else d.dddE+xx.
static void layout_general(mgrt_buf* b, bool negative, const char* digits, int n, int exponent, int limit, char e)
{
    int i;
    if (negative) put(b, '-');
    if (exponent > -5 && exponent < limit)
    {
        if (exponent < 0)
        {
            put(b, '0');
            put(b, '.');
            for (i = -1; i > exponent; i--) put(b, '0');
            for (i = 0; i < n; i++) put(b, digits[i]);
        }
        else
        {
            for (i = 0; i <= exponent; i++) put(b, i < n ? digits[i] : '0');
            if (n > exponent + 1)
            {
                put(b, '.');
                for (i = exponent + 1; i < n; i++) put(b, digits[i]);
            }
        }
    }
    else
    {
        put(b, digits[0]);
        if (n > 1)
        {
            put(b, '.');
            for (i = 1; i < n; i++) put(b, digits[i]);
        }
        put_exponent(b, e, exponent, 2);
    }
}

static bool special(mgrt_buf* b, double v)
{
    if (v != v) { puts_(b, "NaN"); return true; }
    if (isinf(v)) { puts_(b, v < 0 ? "-Infinity" : "Infinity"); return true; }
    return false;
}

static void format_default(mgrt_buf* b, double v, bool single)
{
    char digits[32];
    int exponent, n;
    if (special(b, v)) return;
    if (v == 0) { if (signbit(v)) put(b, '-'); put(b, '0'); return; }
    n = shortest_digits(v, single, digits, &exponent);
    layout_general(b, v < 0, digits, n, exponent, single ? 9 : 17, 'E');
}

static void group_integer(mgrt_buf* b, const char* s, int n)
{
    int i;
    for (i = 0; i < n; i++)
    {
        if (i > 0 && (n - i) % 3 == 0) put(b, ',');
        put(b, s[i]);
    }
}

// F/N/P: fixed point with `decimals` (printf rounding), optional grouping.
static void format_fixed(mgrt_buf* b, double v, int decimals, bool grouping)
{
    char tmp[MGRT_NUM_MAX];
    int n, i, intLength;
    snprintf(tmp, sizeof(tmp), "%.*f", decimals, fabs(v));
    n = (int)strlen(tmp);
    if (signbit(v)) put(b, '-');
    for (intLength = 0; intLength < n && tmp[intLength] != '.'; intLength++) {}
    if (grouping) group_integer(b, tmp, intLength);
    else for (i = 0; i < intLength; i++) put(b, tmp[i]);
    for (i = intLength; i < n; i++) put(b, tmp[i]);
}

// Custom format: digits rounded to `precision` significant digits first.
static void format_custom(mgrt_buf* b, double v, bool single, const wchar_t* f)
{
    const wchar_t* section = f;
    const wchar_t* end;
    const wchar_t* p;
    char digits[MGRT_NUM_MAX];
    int n, exponent, intPlaceholders = 0, firstZero = -1, decimals = 0, minDecimals = 0, i;
    bool inDecimal = false, grouping = false, seen = false, percent = false;
    wchar_t quote = 0;

    // sections: positive;negative;zero
    {
        const wchar_t* sections[3];
        const wchar_t* ends[3];
        int count = 0;
        sections[0] = f;
        for (p = f; *p; p++)
        {
            if (quote) { if (*p == quote) quote = 0; continue; }
            if (*p == L'\'' || *p == L'"') { quote = *p; continue; }
            if (*p == L'\\') { if (p[1]) p++; continue; }
            if (*p == L';' && count < 2) { ends[count++] = p; sections[count] = p + 1; }
        }
        ends[count++] = p;
        if (v == 0 && count == 3 && ends[2] > sections[2]) { section = sections[2]; end = ends[2]; }
        else if (v < 0 && count >= 2 && ends[1] > sections[1]) { section = sections[1]; end = ends[1]; v = -v; }
        else { section = sections[0]; end = ends[0]; }
        quote = 0;
    }

    for (p = section; p < end; p++)
    {
        wchar_t c = *p;
        if (quote) { if (c == quote) quote = 0; continue; }
        if (c == L'\'' || c == L'"') { quote = c; continue; }
        if (c == L'\\') { if (p + 1 < end) p++; continue; }
        if (c == L'%') percent = true;
        if (c == L'.') { inDecimal = true; continue; }
        if (c == L'0' || c == L'#')
        {
            if (inDecimal) { decimals++; if (c == L'0') minDecimals = decimals; }
            else { if (c == L'0' && firstZero < 0) firstZero = intPlaceholders; intPlaceholders++; seen = true; }
            continue;
        }
        if (c == L',' && !inDecimal && seen) grouping = true;
    }
    if (percent) v *= 100.0;

    // digits rounded to the type's precision, then to `decimals`, ties away from zero
    if (v == 0) { digits[0] = '0'; digits[1] = 0; n = 1; exponent = 0; }
    else n = digits_of(v, single ? 7 : 15, digits, &exponent);
    {
        int keep = exponent + 1 + decimals;   // digits before the rounding position
        if (keep < 0) { n = 0; digits[0] = 0; }
        else if (keep < n)
        {
            bool up = digits[keep] >= '5';
            n = keep;
            digits[n] = 0;
            if (up)
            {
                int k = n - 1;
                while (k >= 0 && digits[k] == '9') { digits[k] = '0'; k--; }
                if (k >= 0) digits[k]++;
                else
                {
                    memmove(digits + 1, digits, (size_t)n + 1);
                    digits[0] = '1';
                    n++;
                    exponent++;
                }
            }
        }
        if (n == 0) { digits[0] = 0; }
    }

    // integer part digits
    {
        char intDigits[MGRT_NUM_MAX], fracDigits[MGRT_NUM_MAX];
        int intN = 0, fracN = 0, minDigits = firstZero >= 0 ? intPlaceholders - firstZero : 0, k;
        bool allZero = true;
        for (i = 0; i < n; i++) if (digits[i] != '0') allZero = false;
        if (n > 0)
        {
            for (i = 0; i <= exponent; i++) intDigits[intN++] = i < n ? digits[i] : '0';
            for (i = exponent + 1; i < n && fracN < decimals; i++)
                fracDigits[fracN++] = i < 0 ? '0' : digits[i];
            // leading fraction zeros for negative exponents
            if (exponent < -1)
            {
                fracN = 0;
                for (i = -1; i > exponent && fracN < decimals; i--) fracDigits[fracN++] = '0';
                for (i = 0; i < n && fracN < decimals; i++) fracDigits[fracN++] = digits[i];
            }
        }
        while (fracN < decimals) fracDigits[fracN++] = '0';
        while (fracN > minDecimals && fracDigits[fracN - 1] == '0') fracN--;
        // strip leading zeros of the integer part
        k = 0;
        while (k < intN && intDigits[k] == '0') k++;
        memmove(intDigits, intDigits + k, (size_t)(intN - k));
        intN -= k;
        {
            char padded[MGRT_NUM_MAX];
            int pn = 0, placeholder = 0;
            bool fracDone = false;
            for (i = intN; i < minDigits; i++) padded[pn++] = '0';
            for (i = 0; i < intN; i++) padded[pn++] = intDigits[i];

            int signAt = b->length, digitsAt;
            if ((v < 0 || signbit(v)) && section == f) put(b, '-');
            digitsAt = b->length;
            (void)allZero;
            quote = 0;
            inDecimal = false;
            for (p = section; p < end; p++)
            {
                wchar_t c = *p;
                if (quote) { if (c == quote) quote = 0; else put(b, (char)c); continue; }
                if (c == L'\'' || c == L'"') { quote = c; continue; }
                if (c == L'\\') { if (p + 1 < end) put(b, (char)*++p); continue; }
                if (c == L'.')
                {
                    if (!fracDone && fracN > 0)
                    {
                        put(b, '.');
                        for (i = 0; i < fracN; i++) put(b, fracDigits[i]);
                    }
                    fracDone = true;
                    inDecimal = true;
                    continue;
                }
                if (c == L'0' || c == L'#')
                {
                    if (inDecimal) continue;
                    if (grouping)
                    {
                        if (placeholder == 0) group_integer(b, padded, pn);
                    }
                    else
                    {
                        int position = intPlaceholders - placeholder - 1;
                        if (placeholder == 0) for (i = 0; i < pn - intPlaceholders; i++) put(b, padded[i]);
                        if (position < pn) put(b, padded[pn - 1 - position]);
                    }
                    placeholder++;
                    continue;
                }
                if (c == L',') continue;
                put(b, (char)c);
            }
            // "-" only in front of digits: (-0f).ToString("#.##") is "".
            if (digitsAt > signAt)
            {
                bool anyDigit = false;
                for (i = digitsAt; i < b->length; i++) if (b->text[i] >= '0' && b->text[i] <= '9') anyDigit = true;
                if (!anyDigit) { memmove(b->text + signAt, b->text + digitsAt, (size_t)(b->length - digitsAt)); b->length -= digitsAt - signAt; }
            }
        }
    }
}

static System_String* format_double(double v, bool single, System_String* format)
{
    mgrt_buf b;
    const wchar_t* f = format != NULL ? format->string_body__ : NULL;
    b.length = 0;
    if (f == NULL || f[0] == 0)
    {
        format_default(&b, v, single);
        return to_string(&b);
    }
    if (((f[0] >= L'A' && f[0] <= L'Z') || (f[0] >= L'a' && f[0] <= L'z')) &&
        (f[1] == 0 || (f[1] >= L'0' && f[1] <= L'9' && (f[2] == 0 || (f[2] >= L'0' && f[2] <= L'9' && f[3] == 0)))))
    {
        int precision = f[1] == 0 ? -1 : (f[2] == 0 ? f[1] - L'0' : (f[1] - L'0') * 10 + (f[2] - L'0'));
        if (special(&b, v)) return to_string(&b);
        switch (f[0])
        {
        case L'R': case L'r':
            format_default(&b, v, single);
            return to_string(&b);
        case L'G': case L'g':
            if (precision <= 0) { format_default(&b, v, single); return to_string(&b); }
            if (v == 0) { if (signbit(v)) put(&b, '-'); put(&b, '0'); return to_string(&b); }
            {
                char digits[64];
                int exponent, n = digits_of(v, precision, digits, &exponent);
                while (n > 1 && digits[n - 1] == '0') digits[--n] = 0;
                layout_general(&b, v < 0, digits, n, exponent, precision, f[0] == L'g' ? 'e' : 'E');
            }
            return to_string(&b);
        case L'F': case L'f':
            format_fixed(&b, v, precision < 0 ? 2 : precision, false);
            return to_string(&b);
        case L'N': case L'n':
            format_fixed(&b, v, precision < 0 ? 2 : precision, true);
            return to_string(&b);
        case L'P': case L'p':
            format_fixed(&b, v * 100.0, precision < 0 ? 2 : precision, true);
            puts_(&b, " %");
            return to_string(&b);
        case L'E': case L'e':
        {
            char tmp[MGRT_NUM_MAX];
            int i, exponent;
            snprintf(tmp, sizeof(tmp), "%.*e", precision < 0 ? 6 : precision, fabs(v));
            if (signbit(v)) put(&b, '-');
            for (i = 0; tmp[i] != 'e'; i++) put(&b, tmp[i]);
            exponent = atoi(tmp + i + 1);
            put_exponent(&b, f[0] == L'e' ? 'e' : 'E', exponent, 3);
            return to_string(&b);
        }
        default:
            il2c_throw_formatexception__();
        }
    }
    if (special(&b, v)) return to_string(&b);
    format_custom(&b, v, single, f);
    return to_string(&b);
}

System_String* il2c_mgrt_format_double(double value, bool single, System_String* format)
{
    return format_double(value, single, format);
}

System_String* System_Single_ToString__System_String(float* this__, System_String* format)
{
    il2c_assert(this__ != NULL);
    return format_double(*this__, true, format);
}

System_String* System_Double_ToString__System_String(double* this__, System_String* format)
{
    il2c_assert(this__ != NULL);
    return format_double(*this__, false, format);
}

// ToString() of float and double (replaces IL2C's printf("%.8g") / "%.17g").
System_String* il2c_mgrt_single_to_string(float value) { return format_double(value, true, NULL); }
System_String* il2c_mgrt_double_to_string(double value) { return format_double(value, false, NULL); }
