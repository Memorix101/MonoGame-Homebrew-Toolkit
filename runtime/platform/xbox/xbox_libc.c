/* What the runtime needs of the C library and nxdk's only has as stubs (they stop in an
 * assertion) or leaves out: reading floating-point numbers (strtod, strtof and the wide
 * versions), the wide integer conversions, and snprintf's %e and %f (nxdk's prints nothing for
 * them), exp2f (a stub) and pow (nxdk's keeps the result in a float). xbox_stdio.h, included
 * before every source, points the names here.
 *
 * Both directions are exact: the runtime's number formatting (System.Single/Double.ToString,
 * the shortest digits that read back the same) relies on printf rounding correctly and on
 * strtod returning the nearest value. Numbers are taken apart into a fraction of two big
 * integers and divided; slow next to a C library's tables, and small. */
#include <math.h>
#include <stdarg.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#undef snprintf
#undef strtod
#undef strtof
#undef wcstod
#undef wcstof
#undef wcstol
#undef wcstoul
#undef wcstoll
#undef wcstoull
#undef exp2f
#undef pow
#include <stdio.h>

/* --- big integers ----------------------------------------------------------------------------
 * Unsigned, 32-bit limbs, the lowest first. 2688 bits: a double's range is 2^-1074 .. 2^1024,
 * times the digits asked for or read. What does not fit is cut off at the top (inputs are
 * limited so that it does). */

#define LIMBS 84

typedef struct {
    uint32_t d[LIMBS];
    int      n;   /* limbs in use; the top one is not zero */
} Big;

static void big_set(Big *a, uint64_t v)
{
    a->n = 0;
    while (v != 0) { a->d[a->n++] = (uint32_t)v; v >>= 32; }
}

static void big_mul_small(Big *a, uint32_t m)
{
    uint64_t carry = 0;
    int      i;
    for (i = 0; i < a->n; i++) {
        carry += (uint64_t)a->d[i] * m;
        a->d[i] = (uint32_t)carry;
        carry >>= 32;
    }
    if (carry != 0 && a->n < LIMBS) a->d[a->n++] = (uint32_t)carry;
}

static void big_add_small(Big *a, uint32_t v)
{
    uint64_t carry = v;
    int      i;
    for (i = 0; i < a->n && carry != 0; i++) {
        carry += a->d[i];
        a->d[i] = (uint32_t)carry;
        carry >>= 32;
    }
    if (carry != 0 && a->n < LIMBS) a->d[a->n++] = (uint32_t)carry;
}

static void big_mul_pow10(Big *a, int e)
{
    static const uint32_t pow10[9] = { 1, 10, 100, 1000, 10000, 100000, 1000000, 10000000, 100000000 };
    for (; e >= 9; e -= 9) big_mul_small(a, 1000000000u);
    if (e > 0) big_mul_small(a, pow10[e]);
}

static void big_shl(Big *a, int bits)
{
    const int limbs = bits / 32, b = bits % 32;
    if (a->n == 0) return;
    if (b != 0) {
        uint32_t carry = 0;
        int      i;
        for (i = 0; i < a->n; i++) {
            const uint32_t v = a->d[i];
            a->d[i] = (v << b) | carry;
            carry = v >> (32 - b);
        }
        if (carry != 0 && a->n < LIMBS) a->d[a->n++] = carry;
    }
    if (limbs > 0) {
        if (a->n + limbs > LIMBS) a->n = LIMBS - limbs;
        if (a->n < 0) { a->n = 0; return; }
        memmove(a->d + limbs, a->d, (size_t)a->n * 4u);
        memset(a->d, 0, (size_t)limbs * 4u);
        a->n += limbs;
    }
}

static int big_cmp(const Big *a, const Big *b)
{
    int i;
    if (a->n != b->n) return a->n < b->n ? -1 : 1;
    for (i = a->n - 1; i >= 0; i--)
        if (a->d[i] != b->d[i]) return a->d[i] < b->d[i] ? -1 : 1;
    return 0;
}

/* a -= b, for a >= b */
static void big_sub(Big *a, const Big *b)
{
    int64_t borrow = 0;
    int     i;
    for (i = 0; i < a->n; i++) {
        int64_t v = (int64_t)a->d[i] - (i < b->n ? (int64_t)b->d[i] : 0) + borrow;
        borrow = v < 0 ? -1 : 0;
        a->d[i] = (uint32_t)v;
    }
    while (a->n > 0 && a->d[a->n - 1] == 0) a->n--;
}

static int big_bits(const Big *a)
{
    uint32_t top;
    int      bits;
    if (a->n == 0) return 0;
    top = a->d[a->n - 1];
    bits = (a->n - 1) * 32;
    while (top != 0) { bits++; top >>= 1; }
    return bits;
}

/* q = num / den, r = num % den, a bit at a time */
static void big_divmod(const Big *num, const Big *den, Big *q, Big *r)
{
    int i;
    memset(q, 0, sizeof(*q));
    r->n = 0;
    for (i = big_bits(num) - 1; i >= 0; i--) {
        /* r = r * 2 + the next bit of num */
        uint32_t carry = (num->d[i / 32] >> (i % 32)) & 1u;
        int      k;
        for (k = 0; k < r->n; k++) {
            const uint32_t v = r->d[k];
            r->d[k] = (v << 1) | carry;
            carry = v >> 31;
        }
        if (carry != 0 && r->n < LIMBS) r->d[r->n++] = carry;
        if (big_cmp(r, den) >= 0) {
            big_sub(r, den);
            q->d[i / 32] |= 1u << (i % 32);
            if (i / 32 + 1 > q->n) q->n = i / 32 + 1;
        }
    }
}

/* a /= d, returns the remainder */
static uint32_t big_div_small(Big *a, uint32_t d)
{
    uint64_t rem = 0;
    int      i;
    for (i = a->n - 1; i >= 0; i--) {
        const uint64_t v = (rem << 32) | a->d[i];
        a->d[i] = (uint32_t)(v / d);
        rem = v % d;
    }
    while (a->n > 0 && a->d[a->n - 1] == 0) a->n--;
    return (uint32_t)rem;
}

/* --- numbers to digits ------------------------------------------------------------------------ */

/* v (finite, >= 0) as mantissa * 2^exponent */
static uint64_t split(double v, int *exponent)
{
    uint64_t bits, m;
    int      biased;
    memcpy(&bits, &v, sizeof(bits));
    biased = (int)((bits >> 52) & 0x7FFu);
    m = bits & ((1ull << 52) - 1);
    if (biased == 0) {
        *exponent = -1074;
    } else {
        m |= 1ull << 52;
        *exponent = biased - 1075;
    }
    return m;
}

/* The decimal digits of v / 10^pos rounded to an integer (halves to even); returns their
 * count ("0" for zero). `out` holds at least 400 characters. */
static int round_digits(double v, int pos, char *out)
{
    static Big n, d, q, r;   /* (not on the stack: 4 x 340 bytes; the callers are not reentrant) */
    char       tmp[400];
    int        e, len = 0, i, c;
    big_set(&n, split(v, &e));
    big_set(&d, 1);
    if (e >= 0) big_shl(&n, e); else big_shl(&d, -e);
    if (pos >= 0) big_mul_pow10(&d, pos); else big_mul_pow10(&n, -pos);
    big_divmod(&n, &d, &q, &r);
    big_shl(&r, 1);
    c = big_cmp(&r, &d);
    if (c > 0 || (c == 0 && q.n > 0 && (q.d[0] & 1u) != 0)) {
        if (q.n == 0) big_set(&q, 1); else big_add_small(&q, 1);
    }
    while (q.n > 0 && len + 9 <= (int)sizeof(tmp)) {
        uint32_t chunk = big_div_small(&q, 1000000000u);
        for (i = 0; i < 9; i++) { tmp[len++] = (char)('0' + chunk % 10u); chunk /= 10u; }
    }
    while (len > 1 && tmp[len - 1] == '0') len--;
    if (len == 0) tmp[len++] = '0';
    for (i = 0; i < len; i++) out[i] = tmp[len - 1 - i];
    out[len] = 0;
    return len;
}

static bool special(double v, char *out)
{
    uint64_t bits;
    memcpy(&bits, &v, sizeof(bits));
    if (((bits >> 52) & 0x7FFu) != 0x7FFu) return false;
    strcpy(out, (bits & ((1ull << 52) - 1)) != 0 ? "nan" : "inf");
    return true;
}

/* %.{precision}e of v >= 0 into out (at least 440 characters) */
static void format_e(double v, int precision, bool upper, char *out)
{
    char digits[400];
    int  k = 0, n, i, e;
    if (special(v, out)) return;
    if (precision > 40) precision = 40;
    if (v == 0.0) {
        memset(digits, '0', (size_t)precision + 1);
        digits[precision + 1] = 0;
    } else {
        /* the exponent of the first digit: from the leading bit's, then corrected by the count */
        uint64_t m = split(v, &e);
        double   estimate;
        while ((m >> 1) != 0) { m >>= 1; e++; }
        estimate = (double)e * 0.30102999566398120;
        k = (int)estimate;
        if (estimate < 0.0 && (double)k != estimate) k--;
        for (i = 0; i < 6; i++) {
            n = round_digits(v, k - precision, digits);
            if (n > precision + 1) k++;
            else if (n < precision + 1) k--;
            else break;
        }
    }
    n = 0;
    out[n++] = digits[0];
    if (precision > 0) {
        out[n++] = '.';
        memcpy(out + n, digits + 1, (size_t)precision);
        n += precision;
    }
    out[n++] = upper ? 'E' : 'e';
    out[n++] = k < 0 ? '-' : '+';
    if (k < 0) k = -k;
    if (k >= 100) out[n++] = (char)('0' + k / 100);
    out[n++] = (char)('0' + k / 10 % 10);
    out[n++] = (char)('0' + k % 10);
    out[n] = 0;
}

/* %.{decimals}f of v >= 0 into out (at least 440 characters) */
static void format_f(double v, int decimals, char *out)
{
    char digits[400];
    int  n, i, o = 0;
    if (special(v, out)) return;
    if (decimals > 60) decimals = 60;
    n = round_digits(v, -decimals, digits);
    if (n <= decimals) {   /* 0.00ddd */
        out[o++] = '0';
        out[o++] = '.';
        for (i = n; i < decimals; i++) out[o++] = '0';
        memcpy(out + o, digits, (size_t)n);
        o += n;
    } else {
        memcpy(out, digits, (size_t)(n - decimals));
        o = n - decimals;
        if (decimals > 0) {
            out[o++] = '.';
            memcpy(out + o, digits + n - decimals, (size_t)decimals);
            o += decimals;
        }
    }
    out[o] = 0;
}

/* --- snprintf ---------------------------------------------------------------------------------
 * %e, %E and %f with a precision (no width or flags: the runtime uses none), everything else
 * through nxdk's snprintf, one conversion at a time. */

typedef struct {
    char  *out;
    size_t size, used;
} Sink;

static void emit(Sink *s, const char *text, size_t n)
{
    size_t i;
    for (i = 0; i < n; i++, s->used++)
        if (s->used + 1 < s->size) s->out[s->used] = text[i];
}

int mgrt_xbox_vsnprintf(char *buffer, size_t size, const char *format, va_list args)
{
    Sink        s = { buffer, size, 0 };
    const char *p = format;
    while (*p != 0) {
        char        spec[32], text[440];
        const char *start = p;
        int         n = 0, width = -1, precision = -1, longs = 0;
        bool        size_t_arg = false;
        if (*p != '%') {
            while (*p != 0 && *p != '%') p++;
            emit(&s, start, (size_t)(p - start));
            continue;
        }
        p++;
        if (*p == '%') { emit(&s, "%", 1); p++; continue; }
        spec[n++] = '%';
        while (*p == '-' || *p == '+' || *p == ' ' || *p == '#' || *p == '0') { if (n < 20) spec[n++] = *p; p++; }
        if (*p == '*') { width = va_arg(args, int); p++; }
        else if (*p >= '0' && *p <= '9') { width = 0; while (*p >= '0' && *p <= '9') width = width * 10 + (*p++ - '0'); }
        if (*p == '.') {
            p++;
            precision = 0;
            if (*p == '*') { precision = va_arg(args, int); p++; }
            else while (*p >= '0' && *p <= '9') precision = precision * 10 + (*p++ - '0');
        }
        while (*p == 'l' || *p == 'h' || *p == 'z' || *p == 'j' || *p == 't' || *p == 'L') {
            if (*p == 'l') longs++;
            else if (*p == 'j') longs = 2;
            else if (*p == 'z' || *p == 't') size_t_arg = true;
            p++;
        }
        if (*p == 'e' || *p == 'E' || *p == 'f' || *p == 'F') {
            double v = va_arg(args, double);
            uint64_t bits;
            memcpy(&bits, &v, sizeof(bits));
            if ((bits >> 63) != 0) {
                emit(&s, "-", 1);
                bits &= ~(1ull << 63);
                memcpy(&v, &bits, sizeof(v));
            }
            if (precision < 0) precision = 6;
            if (*p == 'f' || *p == 'F') format_f(v, precision, text);
            else format_e(v, precision, *p == 'E', text);
            emit(&s, text, strlen(text));
            p++;
            continue;
        }
        /* the conversion as nxdk's snprintf reads it, with width and precision written out */
        if (width >= 0) n += snprintf(spec + n, 8, "%d", width > 999 ? 999 : width);
        if (precision >= 0) n += snprintf(spec + n, 8, ".%d", precision > 999 ? 999 : precision);
        if (longs >= 2) { spec[n++] = 'l'; spec[n++] = 'l'; }
        else if (longs == 1) spec[n++] = 'l';
        spec[n++] = *p;
        spec[n] = 0;
        switch (*p) {
        case 'd': case 'i': case 'u': case 'x': case 'X': case 'o': case 'c':
            if (longs >= 2) n = snprintf(text, sizeof(text), spec, va_arg(args, long long));
            else if (longs == 1) n = snprintf(text, sizeof(text), spec, va_arg(args, long));
            else if (size_t_arg) n = snprintf(text, sizeof(text), spec, (unsigned)va_arg(args, size_t));
            else n = snprintf(text, sizeof(text), spec, va_arg(args, int));
            break;
        case 's': {
            /* strings may be longer than `text`: straight to the output */
            const char *str = va_arg(args, const char *);
            size_t      len;
            if (str == NULL) str = "(null)";
            len = strlen(str);
            if (precision >= 0 && (size_t)precision < len) len = (size_t)precision;
            for (n = (int)len; n < width; n++) emit(&s, " ", 1);
            emit(&s, str, len);
            n = 0;
            break;
        }
        case 'p':
            n = snprintf(text, sizeof(text), spec, va_arg(args, void *));
            break;
        default:   /* not a conversion this knows: as it is written */
            emit(&s, start, (size_t)(p - start) + (*p != 0 ? 1u : 0u));
            n = 0;
            break;
        }
        if (n > 0) emit(&s, text, (size_t)n < sizeof(text) ? (size_t)n : sizeof(text) - 1);
        if (*p != 0) p++;
    }
    if (size > 0) buffer[s.used < size ? s.used : size - 1] = 0;
    return (int)s.used;
}

int mgrt_xbox_snprintf(char *buffer, size_t size, const char *format, ...)
{
    va_list args;
    int     n;
    va_start(args, format);
    n = mgrt_xbox_vsnprintf(buffer, size, format, args);
    va_end(args);
    return n;
}

/* --- digits to numbers ------------------------------------------------------------------------ */

/* mantissa * 2^exponent (mantissa up to 2^53) as a double */
static double make_double(uint64_t m, int e, bool negative)
{
    uint64_t bits;
    double   v;
    if (m == 0) {
        bits = 0;
    } else {
        if ((m >> 53) != 0) { m >>= 1; e++; }
        while ((m >> 52) == 0 && e > -1074) { m <<= 1; e--; }
        if ((m >> 52) == 0) bits = m;                                   /* subnormal */
        else if (e + 1075 >= 2047) bits = 0x7FFull << 52;               /* infinity */
        else bits = ((uint64_t)(e + 1075) << 52) | (m & ((1ull << 52) - 1));
    }
    if (negative) bits |= 1ull << 63;
    memcpy(&v, &bits, sizeof(v));
    return v;
}

static bool same_word(const char *s, const char *word)
{
    for (; *word != 0; s++, word++)
        if ((*s | 0x20) != *word) return false;
    return true;
}

/* The nearest number with `precision` bits whose exponents go from emin to emax (53, -1022,
 * 1023: a double; 24, -126, 127: a float, exact in the double returned). Of a number written
 * with more than MAX_DIGITS digits the rest only counts as "a little more" (which can only
 * matter for one written to sit within 10^-120 of the middle between two numbers). */
#define MAX_DIGITS 120
static double parse(const char *text, char **end, int precision, int emin, int emax)
{
    static Big  n, d, q, r;
    const char *p = text, *digits_end;
    bool        negative = false, any = false, sticky = false, point = false;
    int         count = 0, e10 = 0, shift, bits, x, lead, kept, drop;
    uint64_t    top, mant;

    if (end != NULL) *end = (char *)text;
    while (*p == ' ' || (*p >= '\t' && *p <= '\r')) p++;
    if (*p == '+' || *p == '-') negative = *p++ == '-';
    if (same_word(p, "inf")) {
        if (end != NULL) *end = (char *)(p + (same_word(p, "infinity") ? 8 : 3));
        return make_double(1ull << 52, 2000, negative);
    }
    if (same_word(p, "nan")) {
        uint64_t nan_bits = 0x7FF8ull << 48;
        double   v;
        if (end != NULL) *end = (char *)(p + 3);
        memcpy(&v, &nan_bits, sizeof(v));
        return v;
    }
    big_set(&n, 0);
    for (;; p++) {
        if (*p == '.' && !point) { point = true; continue; }
        if (*p < '0' || *p > '9') break;
        any = true;
        if (count < MAX_DIGITS) {
            if (n.n > 0 || *p != '0') {
                big_mul_small(&n, 10);
                if (n.n == 0) big_set(&n, (uint64_t)(*p - '0')); else big_add_small(&n, (uint32_t)(*p - '0'));
                count++;
            }
            if (point) e10--;
        } else {   /* more digits than can matter: only whether they are all zero */
            if (*p != '0') sticky = true;
            if (!point) e10++;
        }
    }
    if (!any) return 0.0;
    digits_end = p;
    if (*p == 'e' || *p == 'E') {
        const char *q10 = p + 1;
        bool        minus = false;
        int         value = 0;
        if (*q10 == '+' || *q10 == '-') minus = *q10++ == '-';
        if (*q10 >= '0' && *q10 <= '9') {
            for (; *q10 >= '0' && *q10 <= '9'; q10++)
                if (value < 100000) value = value * 10 + (*q10 - '0');
            e10 += minus ? -value : value;
            digits_end = q10;
        }
    }
    if (end != NULL) *end = (char *)digits_end;
    if (n.n == 0) return make_double(0, 0, negative);
    if (e10 + count > 310) return make_double(1ull << 52, 2000, negative);
    if (e10 + count < -330) return make_double(0, 0, negative);

    /* n / d = digits * 10^e10, n shifted so that the quotient has 64 bits or one more */
    big_set(&d, 1);
    if (e10 >= 0) big_mul_pow10(&n, e10); else big_mul_pow10(&d, -e10);
    shift = 64 + big_bits(&d) - big_bits(&n);
    if (shift < 0) shift = 0;
    big_shl(&n, shift);
    big_divmod(&n, &d, &q, &r);
    if (r.n != 0) sticky = true;
    bits = big_bits(&q);   /* 64 or 65, or more when shift was cut to 0 */
    /* the top 64 bits of q; the value is top * 2^x */
    {
        const int low = bits - 64;
        int       i;
        top = 0;
        for (i = 0; i < 64; i++)
            if ((q.d[(low + i) / 32] >> ((low + i) % 32)) & 1u) top |= 1ull << i;
        for (i = 0; i < low; i++)
            if ((q.d[i / 32] >> (i % 32)) & 1u) { sticky = true; break; }
        x = low - shift;
    }
    lead = x + 63;                                  /* the exponent of the leading bit */
    kept = lead < emin ? precision - (emin - lead) : precision;
    drop = 64 - kept;
    if (drop > 64) return make_double(0, 0, negative);
    if (drop == 64) {
        mant = (top >> 63) != 0 && ((top << 1) != 0 || sticky) ? 1 : 0;
    } else {
        const bool half = ((top >> (drop - 1)) & 1u) != 0;
        const bool rest = (top & ((1ull << (drop - 1)) - 1)) != 0 || sticky;
        mant = top >> drop;
        if (half && (rest || (mant & 1u) != 0)) mant++;
    }
    /* past the largest number of the type: infinity */
    {
        uint64_t m = mant;
        int      e = x + drop, high = 0;
        while ((m >> high) > 1) high++;
        if (mant != 0 && e + high > emax) return make_double(1ull << 52, 2000, negative);
    }
    return make_double(mant, x + drop, negative);
}

double mgrt_xbox_strtod(const char *text, char **end)
{
    return parse(text, end, 53, -1022, 1023);
}

float mgrt_xbox_strtof(const char *text, char **end)
{
    return (float)parse(text, end, 24, -126, 127);
}

/* The wide versions: the characters a number can have, as bytes. */
static int narrow(const wchar_t *text, char *out, int size)
{
    int n = 0;
    for (; n < size - 1 && text[n] != 0 && text[n] < 0x80; n++) out[n] = (char)text[n];
    out[n] = 0;
    return n;
}

double mgrt_xbox_wcstod(const wchar_t *text, wchar_t **end)
{
    char   bytes[160], *stop;
    double v;
    narrow(text, bytes, (int)sizeof(bytes));
    v = parse(bytes, &stop, 53, -1022, 1023);
    if (end != NULL) *end = (wchar_t *)text + (stop - bytes);
    return v;
}

float mgrt_xbox_wcstof(const wchar_t *text, wchar_t **end)
{
    char   bytes[160], *stop;
    double v;
    narrow(text, bytes, (int)sizeof(bytes));
    v = parse(bytes, &stop, 24, -126, 127);
    if (end != NULL) *end = (wchar_t *)text + (stop - bytes);
    return (float)v;
}

long mgrt_xbox_wcstol(const wchar_t *text, wchar_t **end, int base)
{
    char bytes[160], *stop;
    long v;
    narrow(text, bytes, (int)sizeof(bytes));
    v = strtol(bytes, &stop, base);
    if (end != NULL) *end = (wchar_t *)text + (stop - bytes);
    return v;
}

unsigned long mgrt_xbox_wcstoul(const wchar_t *text, wchar_t **end, int base)
{
    char          bytes[160], *stop;
    unsigned long v;
    narrow(text, bytes, (int)sizeof(bytes));
    v = strtoul(bytes, &stop, base);
    if (end != NULL) *end = (wchar_t *)text + (stop - bytes);
    return v;
}

long long mgrt_xbox_wcstoll(const wchar_t *text, wchar_t **end, int base)
{
    char      bytes[160], *stop;
    long long v;
    narrow(text, bytes, (int)sizeof(bytes));
    v = strtoll(bytes, &stop, base);
    if (end != NULL) *end = (wchar_t *)text + (stop - bytes);
    return v;
}

unsigned long long mgrt_xbox_wcstoull(const wchar_t *text, wchar_t **end, int base)
{
    char               bytes[160], *stop;
    unsigned long long v;
    narrow(text, bytes, (int)sizeof(bytes));
    v = strtoull(bytes, &stop, base);
    if (end != NULL) *end = (wchar_t *)text + (stop - bytes);
    return v;
}

/* --- math --------------------------------------------------------------------------------------- */

float mgrt_xbox_exp2f(float x)
{
    return (float)exp((double)x * 0.69314718055994530942);
}

double mgrt_xbox_pow(double x, double y)
{
    double r;
    if (y == 0.0 || x == 1.0) return 1.0;
    if (x < 0.0 && y != trunc(y)) return NAN;
    if (x == 0.0) return y > 0.0 ? 0.0 : HUGE_VAL;
    if (y == trunc(y) && fabs(y) <= 1024.0) {   /* whole powers by squaring: exact where the result is */
        unsigned n = (unsigned)fabs(y);
        double   base = x;
        r = 1.0;
        while (n != 0) {
            if (n & 1u) r *= base;
            base *= base;
            n >>= 1;
        }
        return y < 0.0 ? 1.0 / r : r;
    }
    r = exp(y * log(fabs(x)));
    if (x < 0.0 && fmod(y, 2.0) != 0.0) r = -r;
    return r;
}
