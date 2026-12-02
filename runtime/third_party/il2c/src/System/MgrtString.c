////////////////////////////////////////////////////////////////////////////
//
// MonoGame Homebrew Toolkit addition to the IL2C runtime (fix 36): the String constructors.
// "newobj System.String::.ctor(...)" calls these with the constructor's arguments; they
// return the new string. Out-of-range arguments throw IndexOutOfRangeException (.NET throws
// ArgumentOutOfRangeException, which the IL2C runtime does not have).
//
////////////////////////////////////////////////////////////////////////////

#include "il2c_private.h"

static System_String* mgrt_string_from(const wchar_t* chars, int32_t length)
{
    if (length == 0) return *System_String_Empty_REF__;
    return il2c_new_string_with_length(chars, (uint32_t)length);
}

System_String* System_String__ctor__System_Array__System_Char_System_Int32_System_Int32(
    il2c_arraytype(System_Char)* value, int32_t startIndex, int32_t length)
{
    if (value == NULL) {
        if (startIndex == 0 && length == 0) return *System_String_Empty_REF__;
        il2c_throw_nullreferenceexception__();
    }
    if (startIndex < 0 || length < 0 || startIndex > value->Length - length)
        il2c_throw_indexoutofrangeexception__();
    if (length == 0) return *System_String_Empty_REF__;
    return mgrt_string_from(&il2c_array_item(value, System_Char, startIndex), length);
}

System_String* System_String__ctor__System_Array__System_Char(il2c_arraytype(System_Char)* value)
{
    if (value == NULL || value->Length == 0) return *System_String_Empty_REF__;
    return mgrt_string_from(&il2c_array_item(value, System_Char, 0), (int32_t)value->Length);
}

System_String* System_String__ctor__System_Char_System_Int32(wchar_t c, int32_t count)
{
    System_String* s;
    wchar_t buffer[64];
    wchar_t* chars = buffer;
    int32_t i;

    if (count < 0) il2c_throw_indexoutofrangeexception__();
    if (count == 0) return *System_String_Empty_REF__;
    if (count > 64) chars = (wchar_t*)il2c_malloc__(sizeof(wchar_t) * (size_t)count);
    for (i = 0; i < count; i++) chars[i] = c;
    s = mgrt_string_from(chars, count);
    if (chars != buffer) il2c_free__(chars);
    return s;
}

////////////////////////////////////////////////////////////////////////////
// String members the IL2C runtime lacks (fix 38). Ordinal comparisons: .NET's StartsWith /
// EndsWith / IndexOf(string) compare culture-sensitively, which gives the same results for
// the ASCII text of games. ToLower/ToUpper map ASCII and Latin-1 letters (invariant culture for
// those). Split follows .NET: empty entries are kept unless RemoveEmptyEntries, a null or empty
// separator list means white space.

#define MGRT_LEN(s) ((int32_t)il2c_wcslen((s)->string_body__))

#define MGRT_SPLIT_REMOVE_EMPTY 1
#define MGRT_SPLIT_TRIM 2

static bool mgrt_is_space(wchar_t c)
{
    return c == L' ' || (c >= 9 && c <= 13) || c == 0x85 || c == 0xA0 || c == 0x1680 ||
           (c >= 0x2000 && c <= 0x200A) || c == 0x2028 || c == 0x2029 || c == 0x202F ||
           c == 0x205F || c == 0x3000;
}

static int32_t mgrt_index_of(const wchar_t* s, int32_t length, const wchar_t* v, int32_t vlength, int32_t start)
{
    int32_t i, k;
    if (vlength == 0) return start;
    for (i = start; i + vlength <= length; i++) {
        for (k = 0; k < vlength && s[i + k] == v[k]; k++) {}
        if (k == vlength) return i;
    }
    return -1;
}

int32_t System_String_IndexOf__System_Char(System_String* this__, wchar_t value)
{
    const wchar_t* p = wcschr(this__->string_body__, value);
    return p != NULL && value != 0 ? (int32_t)(p - this__->string_body__) : -1;
}

int32_t System_String_IndexOf__System_Char_System_Int32(System_String* this__, wchar_t value, int32_t startIndex)
{
    int32_t length = MGRT_LEN(this__), i;
    if (startIndex < 0 || startIndex > length) il2c_throw_indexoutofrangeexception__();
    for (i = startIndex; i < length; i++)
        if (this__->string_body__[i] == value) return i;
    return -1;
}

int32_t System_String_IndexOf__System_String(System_String* this__, System_String* value)
{
    if (value == NULL) il2c_throw_nullreferenceexception__();
    return mgrt_index_of(this__->string_body__, MGRT_LEN(this__), value->string_body__, MGRT_LEN(value), 0);
}

int32_t System_String_IndexOf__System_String_System_Int32(System_String* this__, System_String* value, int32_t startIndex)
{
    int32_t length = MGRT_LEN(this__);
    if (value == NULL) il2c_throw_nullreferenceexception__();
    if (startIndex < 0 || startIndex > length) il2c_throw_indexoutofrangeexception__();
    return mgrt_index_of(this__->string_body__, length, value->string_body__, MGRT_LEN(value), startIndex);
}

int32_t System_String_LastIndexOf__System_Char(System_String* this__, wchar_t value)
{
    int32_t i;
    for (i = MGRT_LEN(this__) - 1; i >= 0; i--)
        if (this__->string_body__[i] == value) return i;
    return -1;
}

int32_t System_String_LastIndexOf__System_String(System_String* this__, System_String* value)
{
    int32_t length = MGRT_LEN(this__), vlength, i, k;
    if (value == NULL) il2c_throw_nullreferenceexception__();
    vlength = MGRT_LEN(value);
    if (vlength == 0) return length > 0 ? length - 1 : 0;
    for (i = length - vlength; i >= 0; i--) {
        for (k = 0; k < vlength && this__->string_body__[i + k] == value->string_body__[k]; k++) {}
        if (k == vlength) return i;
    }
    return -1;
}

bool System_String_Contains__System_String(System_String* this__, System_String* value)
{
    return System_String_IndexOf__System_String(this__, value) >= 0;
}

bool System_String_Contains__System_Char(System_String* this__, wchar_t value)
{
    return System_String_IndexOf__System_Char(this__, value) >= 0;
}

bool System_String_StartsWith__System_String(System_String* this__, System_String* value)
{
    int32_t vlength;
    if (value == NULL) il2c_throw_nullreferenceexception__();
    vlength = MGRT_LEN(value);
    return vlength <= MGRT_LEN(this__) && wcsncmp(this__->string_body__, value->string_body__, (size_t)vlength) == 0;
}

bool System_String_StartsWith__System_Char(System_String* this__, wchar_t value)
{
    return this__->string_body__[0] != 0 && this__->string_body__[0] == value;
}

bool System_String_EndsWith__System_String(System_String* this__, System_String* value)
{
    int32_t length = MGRT_LEN(this__), vlength;
    if (value == NULL) il2c_throw_nullreferenceexception__();
    vlength = MGRT_LEN(value);
    return vlength <= length && wcsncmp(this__->string_body__ + length - vlength, value->string_body__, (size_t)vlength) == 0;
}

bool System_String_EndsWith__System_Char(System_String* this__, wchar_t value)
{
    int32_t length = MGRT_LEN(this__);
    return length > 0 && this__->string_body__[length - 1] == value;
}

/* Builds a new string from a malloc'ed buffer and frees it. */
static System_String* mgrt_take(wchar_t* chars, int32_t length)
{
    System_String* s = mgrt_string_from(chars, length);
    il2c_free__(chars);
    return s;
}

System_String* System_String_Replace__System_Char_System_Char(System_String* this__, wchar_t oldChar, wchar_t newChar)
{
    int32_t length = MGRT_LEN(this__), i;
    wchar_t* chars;
    if (wcschr(this__->string_body__, oldChar) == NULL || oldChar == 0) return this__;
    chars = (wchar_t*)il2c_malloc__(sizeof(wchar_t) * (size_t)(length + 1));
    for (i = 0; i < length; i++) {
        wchar_t c = this__->string_body__[i];
        chars[i] = c == oldChar ? newChar : c;
    }
    return mgrt_take(chars, length);
}

System_String* System_String_Replace__System_String_System_String(System_String* this__, System_String* oldValue, System_String* newValue)
{
    const wchar_t* s = this__->string_body__;
    int32_t length = MGRT_LEN(this__), olength, nlength, count = 0, i, n = 0;
    wchar_t* chars;

    if (oldValue == NULL) il2c_throw_nullreferenceexception__();
    olength = MGRT_LEN(oldValue);
    if (olength == 0) il2c_throw_indexoutofrangeexception__();   /* .NET: ArgumentException */
    nlength = newValue != NULL ? MGRT_LEN(newValue) : 0;
    for (i = mgrt_index_of(s, length, oldValue->string_body__, olength, 0); i >= 0;
         i = mgrt_index_of(s, length, oldValue->string_body__, olength, i + olength))
        count++;
    if (count == 0) return this__;
    chars = (wchar_t*)il2c_malloc__(sizeof(wchar_t) * (size_t)(length + count * (nlength - olength) + 1));
    for (i = 0; i < length;) {
        if (i + olength <= length && wcsncmp(s + i, oldValue->string_body__, (size_t)olength) == 0) {
            int32_t k;
            for (k = 0; k < nlength; k++) chars[n++] = newValue->string_body__[k];
            i += olength;
        } else {
            chars[n++] = s[i++];
        }
    }
    return mgrt_take(chars, n);
}

static wchar_t mgrt_lower(wchar_t c)
{
    if ((c >= L'A' && c <= L'Z') || (c >= 0xC0 && c <= 0xDE && c != 0xD7)) return (wchar_t)(c + 32);
    return c;
}

static wchar_t mgrt_upper(wchar_t c)
{
    if ((c >= L'a' && c <= L'z') || (c >= 0xE0 && c <= 0xFE && c != 0xF7)) return (wchar_t)(c - 32);
    return c;
}

static System_String* mgrt_map(System_String* this__, wchar_t (*f)(wchar_t))
{
    int32_t length = MGRT_LEN(this__), i;
    wchar_t* chars;
    for (i = 0; i < length && f(this__->string_body__[i]) == this__->string_body__[i]; i++) {}
    if (i == length) return this__;
    chars = (wchar_t*)il2c_malloc__(sizeof(wchar_t) * (size_t)(length + 1));
    for (i = 0; i < length; i++) chars[i] = f(this__->string_body__[i]);
    return mgrt_take(chars, length);
}

System_String* System_String_ToLower(System_String* this__) { return mgrt_map(this__, mgrt_lower); }
System_String* System_String_ToUpper(System_String* this__) { return mgrt_map(this__, mgrt_upper); }
System_String* System_String_ToLowerInvariant(System_String* this__) { return mgrt_map(this__, mgrt_lower); }
System_String* System_String_ToUpperInvariant(System_String* this__) { return mgrt_map(this__, mgrt_upper); }

static bool mgrt_in(wchar_t c, il2c_arraytype(System_Char)* set)
{
    intptr_t i;
    if (set == NULL || set->Length == 0) return mgrt_is_space(c);
    for (i = 0; i < set->Length; i++)
        if (il2c_array_item(set, System_Char, i) == c) return true;
    return false;
}

static System_String* mgrt_trim(System_String* this__, il2c_arraytype(System_Char)* set, bool start, bool end)
{
    const wchar_t* s = this__->string_body__;
    int32_t length = MGRT_LEN(this__), a = 0, b = length;
    if (start) while (a < b && mgrt_in(s[a], set)) a++;
    if (end) while (b > a && mgrt_in(s[b - 1], set)) b--;
    if (a == 0 && b == length) return this__;
    return mgrt_string_from(s + a, b - a);
}

System_String* System_String_Trim(System_String* this__) { return mgrt_trim(this__, NULL, true, true); }
System_String* System_String_TrimStart(System_String* this__) { return mgrt_trim(this__, NULL, true, false); }
System_String* System_String_TrimEnd(System_String* this__) { return mgrt_trim(this__, NULL, false, true); }
System_String* System_String_Trim__System_Array__System_Char(System_String* this__, il2c_arraytype(System_Char)* trimChars)
{
    return mgrt_trim(this__, trimChars, true, true);
}
System_String* System_String_TrimStart__System_Array__System_Char(System_String* this__, il2c_arraytype(System_Char)* trimChars)
{
    return mgrt_trim(this__, trimChars, true, false);
}
System_String* System_String_TrimEnd__System_Array__System_Char(System_String* this__, il2c_arraytype(System_Char)* trimChars)
{
    return mgrt_trim(this__, trimChars, false, true);
}

static System_String* mgrt_pad(System_String* this__, int32_t totalWidth, wchar_t c, bool left)
{
    int32_t length = MGRT_LEN(this__), i;
    wchar_t* chars;
    if (totalWidth < 0) il2c_throw_indexoutofrangeexception__();
    if (totalWidth <= length) return this__;
    chars = (wchar_t*)il2c_malloc__(sizeof(wchar_t) * (size_t)(totalWidth + 1));
    for (i = 0; i < totalWidth; i++) chars[i] = c;
    for (i = 0; i < length; i++) chars[(left ? totalWidth - length : 0) + i] = this__->string_body__[i];
    return mgrt_take(chars, totalWidth);
}

System_String* System_String_PadLeft__System_Int32(System_String* this__, int32_t totalWidth) { return mgrt_pad(this__, totalWidth, L' ', true); }
System_String* System_String_PadLeft__System_Int32_System_Char(System_String* this__, int32_t totalWidth, wchar_t c) { return mgrt_pad(this__, totalWidth, c, true); }
System_String* System_String_PadRight__System_Int32(System_String* this__, int32_t totalWidth) { return mgrt_pad(this__, totalWidth, L' ', false); }
System_String* System_String_PadRight__System_Int32_System_Char(System_String* this__, int32_t totalWidth, wchar_t c) { return mgrt_pad(this__, totalWidth, c, false); }

/* Split by a set of separator characters (count == 0: white space) or one string. The parts
 * are collected first (positions), then the array and the strings are allocated with the
 * array held in a GC frame. */
static il2c_arraytype(System_String)* mgrt_split(System_String* this__, const wchar_t* chars, int32_t count,
                                               const wchar_t* sep, int32_t seplength, int32_t options)
{
    const wchar_t* s = this__->string_body__;
    int32_t length = MGRT_LEN(this__), i, parts = 0, start = 0, n = 0;
    int32_t* bounds = (int32_t*)il2c_malloc__(sizeof(int32_t) * 2 * (size_t)(length + 1));
    struct
    {
        const IL2C_EXECUTION_FRAME* pNext__;
        const uint16_t objRefCount__;
        const uint16_t valueCount__;
        il2c_arraytype(System_String)* result;
    } frame__ = { NULL, 1 };

    for (i = 0; i <= length;) {
        bool at_end = i == length, hit = false;
        int32_t skip = 1;
        if (!at_end) {
            if (sep != NULL) {
                hit = seplength > 0 && i + seplength <= length && wcsncmp(s + i, sep, (size_t)seplength) == 0;
                skip = seplength;
            } else if (count == 0) {
                hit = mgrt_is_space(s[i]);
            } else {
                int32_t k;
                for (k = 0; k < count && !hit; k++) hit = s[i] == chars[k];
            }
        }
        if (at_end || hit) {
            int32_t a = start, b = i;
            if (options & MGRT_SPLIT_TRIM) {
                while (a < b && mgrt_is_space(s[a])) a++;
                while (b > a && mgrt_is_space(s[b - 1])) b--;
            }
            if (!((options & MGRT_SPLIT_REMOVE_EMPTY) && a == b)) {
                bounds[parts * 2] = a;
                bounds[parts * 2 + 1] = b;
                parts++;
            }
            if (at_end) break;
            i += skip;
            start = i;
        } else {
            i++;
        }
    }

    il2c_link_execution_frame(&frame__);
    frame__.result = il2c_new_array(System_String, parts);
    for (n = 0; n < parts; n++) {
        System_String* part = mgrt_string_from(s + bounds[n * 2], bounds[n * 2 + 1] - bounds[n * 2]);
        il2c_array_item(frame__.result, System_String*, n) = part;
    }
    il2c_free__(bounds);
    il2c_return_unlink_with_objref(&frame__, frame__.result);
}

static il2c_arraytype(System_String)* mgrt_split_set(System_String* this__, il2c_arraytype(System_Char)* separator, int32_t options)
{
    wchar_t local[16];
    wchar_t* chars = local;
    int32_t count = separator != NULL ? (int32_t)separator->Length : 0, i;
    il2c_arraytype(System_String)* result;
    if (count > 16) chars = (wchar_t*)il2c_malloc__(sizeof(wchar_t) * (size_t)count);
    for (i = 0; i < count; i++) chars[i] = il2c_array_item(separator, System_Char, i);
    result = mgrt_split(this__, chars, count, NULL, 0, options);
    if (chars != local) il2c_free__(chars);
    return result;
}

il2c_arraytype(System_String)* System_String_Split__System_Array__System_Char(System_String* this__, il2c_arraytype(System_Char)* separator)
{
    return mgrt_split_set(this__, separator, 0);
}

il2c_arraytype(System_String)* System_String_Split__System_Array__System_Char_System_StringSplitOptions(System_String* this__, il2c_arraytype(System_Char)* separator, int32_t options)
{
    return mgrt_split_set(this__, separator, options);
}

il2c_arraytype(System_String)* System_String_Split__System_Char_System_StringSplitOptions(System_String* this__, wchar_t separator, int32_t options)
{
    return mgrt_split(this__, &separator, 1, NULL, 0, options);
}

il2c_arraytype(System_String)* System_String_Split__System_String_System_StringSplitOptions(System_String* this__, System_String* separator, int32_t options)
{
    if (separator == NULL || separator->string_body__[0] == 0) {
        /* .NET: the whole string as the only element */
        return mgrt_split(this__, L"", 0, L"", 0, options);
    }
    return mgrt_split(this__, NULL, 0, separator->string_body__, MGRT_LEN(separator), options);
}

System_String* System_String_Join__System_String_System_Array__System_String(System_String* separator, il2c_arraytype(System_String)* value)
{
    intptr_t i;
    int32_t total = 0, slength, n = 0;
    wchar_t* chars;
    if (value == NULL) il2c_throw_nullreferenceexception__();
    slength = separator != NULL ? MGRT_LEN(separator) : 0;
    for (i = 0; i < value->Length; i++) {
        System_String* s = il2c_array_item(value, System_String*, i);
        if (s != NULL) total += MGRT_LEN(s);
        if (i > 0) total += slength;
    }
    if (total == 0) return *System_String_Empty_REF__;
    chars = (wchar_t*)il2c_malloc__(sizeof(wchar_t) * (size_t)(total + 1));
    for (i = 0; i < value->Length; i++) {
        System_String* s = il2c_array_item(value, System_String*, i);
        int32_t k;
        if (i > 0) for (k = 0; k < slength; k++) chars[n++] = separator->string_body__[k];
        if (s != NULL) for (k = 0; s->string_body__[k] != 0; k++) chars[n++] = s->string_body__[k];
    }
    return mgrt_take(chars, n);
}

////////////////////////////////////////////////////////////////////////////
// String comparison (fix 54). String.Compare / CompareTo / Comparer<string>.Default compare like
// .NET's invariant culture for letters: case-insensitive first, lower case before upper case
// on ties ("a" < "A" < "b"); other characters (digits, punctuation) by code point, before
// letters. CompareOrdinal compares code points.

static int xr_sort_key(wchar_t c, int* caseRank)
{
    *caseRank = 0;
    if (c >= L'A' && c <= L'Z') { *caseRank = 1; return 0x10000 + (c - L'A') * 2; }
    if (c >= L'a' && c <= L'z') return 0x10000 + (c - L'a') * 2;
    if (c >= 0xC0 && c <= 0xDE && c != 0xD7) { *caseRank = 1; return 0x20000 + (c + 32); }
    if (c >= 0xE0 && c <= 0xFE && c != 0xF7) return 0x20000 + c;
    return c;
}

int32_t System_String_Compare__System_String_System_String(System_String* strA, System_String* strB)
{
    const wchar_t *a, *b;
    int32_t caseResult = 0;

    if (strA == strB) return 0;
    if (strA == NULL) return -1;
    if (strB == NULL) return 1;
    a = strA->string_body__;
    b = strB->string_body__;
    for (; *a != 0 && *b != 0; a++, b++)
    {
        int ca, cb;
        int ka = xr_sort_key(*a, &ca), kb = xr_sort_key(*b, &cb);
        if (ka != kb) return ka < kb ? -1 : 1;
        if (caseResult == 0 && ca != cb) caseResult = ca < cb ? -1 : 1;
    }
    if (*a != 0) return 1;
    if (*b != 0) return -1;
    return caseResult;
}

int32_t System_String_CompareOrdinal__System_String_System_String(System_String* strA, System_String* strB)
{
    const wchar_t *a, *b;
    if (strA == strB) return 0;
    if (strA == NULL) return -1;
    if (strB == NULL) return 1;
    a = strA->string_body__;
    b = strB->string_body__;
    for (; *a != 0 && *a == *b; a++, b++) {}
    return (int32_t)(uint16_t)*a - (int32_t)(uint16_t)*b;
}

int32_t System_String_CompareTo__System_String(System_String* this__, System_String* strB)
{
    return System_String_Compare__System_String_System_String(this__, strB);
}

// MonoGame Homebrew Toolkit (fix 62): the StringComparison overloads (the enum is the mini BCL's,
// framework/bcl/System/StringComparison.cs). CurrentCulture and InvariantCulture compare as
// Compare(string, string) above; Ordinal by UTF-16 code unit; the IgnoreCase forms fold case
// with ToUpperInvariant's mapping (ASCII and Latin-1). Null arguments and bad indices throw
// NullReferenceException / IndexOutOfRangeException (the runtime has no ArgumentException).
#define MGRT_CMP_IGNORE_CASE(c) ((c) == 1 || (c) == 3 || (c) == 5)
#define MGRT_CMP_ORDINAL(c) ((c) == 4 || (c) == 5)

static bool mgrt_char_eq(wchar_t a, wchar_t b, bool ignore)
{
    return a == b || (ignore && mgrt_upper(a) == mgrt_upper(b));
}

int32_t System_String_Compare__System_String_System_String_System_StringComparison(System_String* strA, System_String* strB, int32_t comparison)
{
    const wchar_t *a, *b;
    const bool     ignore = MGRT_CMP_IGNORE_CASE(comparison);

    if (comparison < 0 || comparison > 5) comparison = 4;   /* .NET: ArgumentException */
    if (!ignore) {
        return MGRT_CMP_ORDINAL(comparison) ? System_String_CompareOrdinal__System_String_System_String(strA, strB)
                                            : System_String_Compare__System_String_System_String(strA, strB);
    }
    if (strA == strB) return 0;
    if (strA == NULL) return -1;
    if (strB == NULL) return 1;
    a = strA->string_body__;
    b = strB->string_body__;
    if (MGRT_CMP_ORDINAL(comparison)) {
        for (; *a != 0 && mgrt_upper(*a) == mgrt_upper(*b); a++, b++) {}
        return (int32_t)(uint16_t)mgrt_upper(*a) - (int32_t)(uint16_t)mgrt_upper(*b);
    }
    for (; *a != 0 && *b != 0; a++, b++) {
        int ca, cb;
        const int ka = xr_sort_key(*a, &ca), kb = xr_sort_key(*b, &cb);
        if (ka != kb) return ka < kb ? -1 : 1;
    }
    if (*a != 0) return 1;
    if (*b != 0) return -1;
    return 0;
}

int32_t System_String_Compare__System_String_System_String_System_Boolean(System_String* strA, System_String* strB, bool ignoreCase)
{
    return System_String_Compare__System_String_System_String_System_StringComparison(strA, strB, ignoreCase ? 1 : 0);
}

bool System_String_Equals__System_String_System_String_System_StringComparison(System_String* a, System_String* b, int32_t comparison)
{
    const wchar_t *p, *q;
    const bool     ignore = MGRT_CMP_IGNORE_CASE(comparison);
    if (comparison < 0 || comparison > 5) comparison = 4;   /* .NET: ArgumentException */
    if (a == b) return true;
    if (a == NULL || b == NULL) return false;
    for (p = a->string_body__, q = b->string_body__; *p != 0 && *q != 0; p++, q++)
        if (!mgrt_char_eq(*p, *q, ignore)) return false;
    return *p == 0 && *q == 0;
}

bool System_String_Equals__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison)
{
    return System_String_Equals__System_String_System_String_System_StringComparison(this__, value, comparison);
}

static int32_t mgrt_index_of_cmp(System_String* s, System_String* v, int32_t start, int32_t comparison)
{
    const int32_t length = MGRT_LEN(s);
    const bool    ignore = MGRT_CMP_IGNORE_CASE(comparison);
    int32_t       vlength, i, k;
    if (v == NULL) il2c_throw_nullreferenceexception__();
    if (start < 0 || start > length) il2c_throw_indexoutofrangeexception__();
    vlength = MGRT_LEN(v);
    if (vlength == 0) return start;
    for (i = start; i + vlength <= length; i++) {
        for (k = 0; k < vlength && mgrt_char_eq(s->string_body__[i + k], v->string_body__[k], ignore); k++) {}
        if (k == vlength) return i;
    }
    return -1;
}

int32_t System_String_IndexOf__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison)
{
    return mgrt_index_of_cmp(this__, value, 0, comparison);
}

int32_t System_String_IndexOf__System_String_System_Int32_System_StringComparison(System_String* this__, System_String* value, int32_t startIndex, int32_t comparison)
{
    return mgrt_index_of_cmp(this__, value, startIndex, comparison);
}

int32_t System_String_LastIndexOf__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison)
{
    const int32_t length = MGRT_LEN(this__);
    const bool    ignore = MGRT_CMP_IGNORE_CASE(comparison);
    int32_t       vlength, i, k;
    if (value == NULL) il2c_throw_nullreferenceexception__();
    vlength = MGRT_LEN(value);
    if (vlength == 0) return length > 0 ? length - 1 : 0;
    for (i = length - vlength; i >= 0; i--) {
        for (k = 0; k < vlength && mgrt_char_eq(this__->string_body__[i + k], value->string_body__[k], ignore); k++) {}
        if (k == vlength) return i;
    }
    return -1;
}

bool System_String_Contains__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison)
{
    return mgrt_index_of_cmp(this__, value, 0, comparison) >= 0;
}

bool System_String_StartsWith__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison)
{
    const int32_t vlength = value != NULL ? MGRT_LEN(value) : 0;
    const bool    ignore = MGRT_CMP_IGNORE_CASE(comparison);
    int32_t       k;
    if (value == NULL) il2c_throw_nullreferenceexception__();
    if (vlength > MGRT_LEN(this__)) return false;
    for (k = 0; k < vlength; k++)
        if (!mgrt_char_eq(this__->string_body__[k], value->string_body__[k], ignore)) return false;
    return true;
}

bool System_String_EndsWith__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison)
{
    const int32_t length = MGRT_LEN(this__);
    const int32_t vlength = value != NULL ? MGRT_LEN(value) : 0;
    const bool    ignore = MGRT_CMP_IGNORE_CASE(comparison);
    int32_t       k;
    if (value == NULL) il2c_throw_nullreferenceexception__();
    if (vlength > length) return false;
    for (k = 0; k < vlength; k++)
        if (!mgrt_char_eq(this__->string_body__[length - vlength + k], value->string_body__[k], ignore)) return false;
    return true;
}

// MonoGame Homebrew Toolkit (fix 62): .NET Core's single-char Trim overloads (C# prefers them).
static System_String* mgrt_trim_char(System_String* this__, wchar_t c, bool start, bool end)
{
    const wchar_t* s = this__->string_body__;
    int32_t length = MGRT_LEN(this__), a = 0, b = length;
    if (start) while (a < b && s[a] == c) a++;
    if (end) while (b > a && s[b - 1] == c) b--;
    if (a == 0 && b == length) return this__;
    return mgrt_string_from(s + a, b - a);
}

System_String* System_String_Trim__System_Char(System_String* this__, wchar_t trimChar) { return mgrt_trim_char(this__, trimChar, true, true); }
System_String* System_String_TrimStart__System_Char(System_String* this__, wchar_t trimChar) { return mgrt_trim_char(this__, trimChar, true, false); }
System_String* System_String_TrimEnd__System_Char(System_String* this__, wchar_t trimChar) { return mgrt_trim_char(this__, trimChar, false, true); }
