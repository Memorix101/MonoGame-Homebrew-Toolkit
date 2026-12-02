////////////////////////////////////////////////////////////////////////////
//
// MonoGame Homebrew Toolkit additions to the IL2C runtime (fix 46): Array.Copy / Array.Clear,
// Single/Double IsNaN / IsInfinity / IsFinite / Parse, Environment.Exit.
//
////////////////////////////////////////////////////////////////////////////

#include <math.h>
#include <stdlib.h>

#include <errno.h>
#include <string.h>
#include "il2c_private.h"

// Array.Copy between arrays of the same element type (what games use; .NET also converts
// between compatible element types). Overlapping ranges copy as if through a buffer.
void System_Array_Copy__System_Array_System_Int32_System_Array_System_Int32_System_Int32(
    System_Array* sourceArray, int32_t sourceIndex, System_Array* destinationArray, int32_t destinationIndex, int32_t length)
{
    uint32_t size;
    if (sourceArray == NULL || destinationArray == NULL) il2c_throw_nullreferenceexception__();
    if (sourceArray->elementType__ != destinationArray->elementType__) il2c_throw_invalidcastexception__();
    if (length < 0 || sourceIndex < 0 || destinationIndex < 0 ||
        sourceIndex > sourceArray->Length - length || destinationIndex > destinationArray->Length - length)
        il2c_throw_indexoutofrangeexception__();
    if (length == 0) return;
    size = il2c_sizeof__(sourceArray->elementType__);
    memmove(il2c_array_item0ptr__(destinationArray) + (size_t)destinationIndex * size,
            il2c_array_item0ptr__(sourceArray) + (size_t)sourceIndex * size,
            (size_t)length * size);
}

void System_Array_Copy__System_Array_System_Array_System_Int32(System_Array* sourceArray, System_Array* destinationArray, int32_t length)
{
    System_Array_Copy__System_Array_System_Int32_System_Array_System_Int32_System_Int32(sourceArray, 0, destinationArray, 0, length);
}

void System_Array_Clear__System_Array_System_Int32_System_Int32(System_Array* array, int32_t index, int32_t length)
{
    uint32_t size;
    if (array == NULL) il2c_throw_nullreferenceexception__();
    if (index < 0 || length < 0 || index > array->Length - length) il2c_throw_indexoutofrangeexception__();
    size = il2c_sizeof__(array->elementType__);
    memset(il2c_array_item0ptr__(array) + (size_t)index * size, 0, (size_t)length * size);
}

void System_Array_Clear__System_Array(System_Array* array)
{
    if (array == NULL) il2c_throw_nullreferenceexception__();
    System_Array_Clear__System_Array_System_Int32_System_Int32(array, 0, (int32_t)array->Length);
}

bool System_Single_IsNaN__System_Single(float f) { return f != f; }
bool System_Single_IsInfinity__System_Single(float f) { return isinf(f) != 0; }
bool System_Single_IsPositiveInfinity__System_Single(float f) { return isinf(f) && f > 0; }
bool System_Single_IsNegativeInfinity__System_Single(float f) { return isinf(f) && f < 0; }
bool System_Single_IsFinite__System_Single(float f) { return isfinite(f) != 0; }
bool System_Double_IsNaN__System_Double(double d) { return d != d; }
bool System_Double_IsInfinity__System_Double(double d) { return isinf(d) != 0; }
bool System_Double_IsPositiveInfinity__System_Double(double d) { return isinf(d) && d > 0; }
bool System_Double_IsNegativeInfinity__System_Double(double d) { return isinf(d) && d < 0; }
bool System_Double_IsFinite__System_Double(double d) { return isfinite(d) != 0; }

// Number parsing as .NET with the invariant culture (fix 58; IL2C's version did not reset
// errno, so an earlier failing C call made valid numbers fail, and it accepted trailing text):
// whitespace around, a leading sign, digits with one decimal point, an exponent; "NaN",
// "Infinity", "-Infinity" ("∞" too). The whole string must be the number.
static int mgrt_trim(System_String* s, char* out, int size)
{
    const wchar_t* p;
    int n = 0, end;
    if (s == NULL) return -1;
    p = s->string_body__;
    while (*p == L' ' || (*p >= 9 && *p <= 13)) p++;
    for (; *p != 0; p++) {
        if (n >= size - 1) return -1;
        if (*p > 127 && *p != 0x221E) return -1;
        out[n++] = *p == 0x221E ? 'I' : (char)*p;   /* ∞ */
    }
    end = n;
    while (end > 0 && (out[end - 1] == ' ' || (out[end - 1] >= 9 && out[end - 1] <= 13))) end--;
    out[end] = 0;
    return end;
}

bool mgrt_parse_double(System_String* s, double* result)
{
    char buf[128];
    const char* p;
    char* endp;
    int n = mgrt_trim(s, buf, sizeof(buf)), digits = 0;
    bool negative = false;

    if (n <= 0) return false;
    p = buf;
    if (*p == '+' || *p == '-') { negative = *p == '-'; p++; }
    if (strcmp(p, "NaN") == 0 && p == buf) { *result = NAN; return true; }
    if (strcmp(p, "Infinity") == 0 || strcmp(p, "I") == 0) { *result = negative ? -INFINITY : INFINITY; return true; }
    /* only digits, one '.', and an exponent: no hex, no "inf"/"nan" spellings of C */
    {
        const char* q = p;
        while (*q >= '0' && *q <= '9') { q++; digits++; }
        if (*q == '.') { q++; while (*q >= '0' && *q <= '9') { q++; digits++; } }
        if (digits == 0) return false;
        if (*q == 'e' || *q == 'E') {
            q++;
            if (*q == '+' || *q == '-') q++;
            if (!(*q >= '0' && *q <= '9')) return false;
            while (*q >= '0' && *q <= '9') q++;
        }
        if (*q != 0) return false;
    }
    errno = 0;
    *result = strtod(p, &endp);
    if (*endp != 0) return false;
    if (negative) *result = -*result;
    return true;   /* overflow gives +-HUGE_VAL = Infinity, as .NET Core 3.0+ */
}

bool mgrt_parse_int64(System_String* s, int64_t* result)
{
    char buf[64];
    const char* p;
    int n = mgrt_trim(s, buf, sizeof(buf));
    bool negative = false;
    uint64_t value = 0;

    if (n <= 0) return false;
    p = buf;
    if (*p == '+' || *p == '-') { negative = *p == '-'; p++; }
    if (*p == 0) return false;
    for (; *p != 0; p++) {
        if (*p < '0' || *p > '9') return false;
        if (value > (UINT64_MAX - 9) / 10) return false;
        value = value * 10 + (uint64_t)(*p - '0');
    }
    if (negative ? value > (uint64_t)INT64_MAX + 1u : value > (uint64_t)INT64_MAX) return false;
    *result = negative ? (int64_t)(0 - value) : (int64_t)value;
    return true;
}

// Invariant culture, as games written for en-US expect ("1.5"); FormatException as .NET.
float System_Single_Parse__System_String(System_String* s)
{
    float result;
    if (s == NULL) il2c_throw_nullreferenceexception__();
    if (!System_Single_TryParse__System_String_System_Single_REF(s, &result)) il2c_throw_formatexception__();
    return result;
}

// With an IFormatProvider (CultureInfo.InvariantCulture, framework/bcl): the invariant culture
// is the only one, so the provider is ignored (fix 57).
float System_Single_Parse__System_String_System_IFormatProvider(System_String* s, System_IFormatProvider* provider)
{
    (void)provider;
    return System_Single_Parse__System_String(s);
}

double System_Double_Parse__System_String(System_String* s)
{
    double result;
    if (s == NULL) il2c_throw_nullreferenceexception__();
    if (!System_Double_TryParse__System_String_System_Double_REF(s, &result)) il2c_throw_formatexception__();
    return result;
}

double System_Double_Parse__System_String_System_IFormatProvider(System_String* s, System_IFormatProvider* provider)
{
    (void)provider;
    return System_Double_Parse__System_String(s);
}

int32_t System_Int32_Parse__System_String(System_String* s)
{
    int32_t result;
    if (s == NULL) il2c_throw_nullreferenceexception__();
    if (!System_Int32_TryParse__System_String_System_Int32_REF(s, &result)) il2c_throw_formatexception__();
    return result;
}

int32_t System_Int32_Parse__System_String_System_IFormatProvider(System_String* s, System_IFormatProvider* provider)
{
    (void)provider;
    return System_Int32_Parse__System_String(s);
}

System_String* System_Single_ToString__System_IFormatProvider(float* this__, System_IFormatProvider* provider)
{
    (void)provider;
    return System_Single_ToString(this__);
}

System_String* System_Single_ToString__System_String_System_IFormatProvider(float* this__, System_String* format, System_IFormatProvider* provider)
{
    (void)provider;
    return System_Single_ToString__System_String(this__, format);
}

System_String* System_Double_ToString__System_IFormatProvider(double* this__, System_IFormatProvider* provider)
{
    (void)provider;
    return System_Double_ToString(this__);
}

System_String* System_Double_ToString__System_String_System_IFormatProvider(double* this__, System_String* format, System_IFormatProvider* provider)
{
    (void)provider;
    return System_Double_ToString__System_String(this__, format);
}

System_String* System_Int32_ToString__System_IFormatProvider(int32_t* this__, System_IFormatProvider* provider)
{
    (void)provider;
    return System_Int32_ToString(this__);
}

System_String* System_Int32_ToString__System_String_System_IFormatProvider(int32_t* this__, System_String* format, System_IFormatProvider* provider)
{
    (void)provider;
    return System_Int32_ToString__System_String(this__, format);
}

void System_Environment_Exit__System_Int32(int32_t exitCode)
{
    extern void mgrt_save_flush(void) __attribute__((weak));   /* runtime/core: unsaved files */
    if (mgrt_save_flush != NULL) mgrt_save_flush();
    fflush(stdout);
    exit(exitCode);
}

extern int64_t mgrt_bcl_timestamp_us(void);

int32_t System_Environment_get_TickCount(void) { return (int32_t)(mgrt_bcl_timestamp_us() / 1000); }
int64_t System_Environment_get_TickCount64(void) { return mgrt_bcl_timestamp_us() / 1000; }
int32_t System_Environment_get_ProcessorCount(void) { return 1; }

// "\n": the PC build runs on Linux, the consoles have no other convention.
IL2C_CONST_STRING(mgrt_newline__, L"\n");
System_String* System_Environment_get_NewLine(void) { return mgrt_newline__; }

// MonoGame Homebrew Toolkit (fix 61): the bit patterns of float/double for the mini BCL's
// BitConverter and BinaryReader/BinaryWriter (C# cannot reinterpret without unsafe code).
int32_t mgrt_single_bits(float value) { int32_t bits; memcpy(&bits, &value, 4); return bits; }
float mgrt_bits_single(int32_t bits) { float value; memcpy(&value, &bits, 4); return value; }
int64_t mgrt_double_bits(double value) { int64_t bits; memcpy(&bits, &value, 8); return bits; }
double mgrt_bits_double(int64_t bits) { double value; memcpy(&value, &bits, 8); return value; }
