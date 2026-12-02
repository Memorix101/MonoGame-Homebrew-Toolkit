////////////////////////////////////////////////////////////////////////////
//
// IL2C - A translator for ECMA-335 CIL/MSIL to C language.
// Copyright (c) Kouji Matsui (@kozy_kekyo, @kekyo@mastodon.cloud)
//
// Licensed under Apache-v2: https://opensource.org/licenses/Apache-2.0
//
////////////////////////////////////////////////////////////////////////////

#include "il2c_private.h"
#include <stdio.h>
#include <string.h>

static bool mgrt_type_name(const char* name, char* out, size_t size, char* args, size_t args_size);

/////////////////////////////////////////////////////////////
// System.Type

//IL2C_CONST_STRING(System_Type_ToString_Header, L"Type: ");
System_String* System_Type_ToString(System_Type* this__)
{
    il2c_assert(this__ != NULL);
    il2c_assert(this__->type__ != NULL);

    // System.Type.ToString() implementation has concatenation for "Type: " header, but the System.RuntimeType do not.
    // fix 71: generic copies as .NET's ToString, "A.List`1[Int32]"
    char full[256], args[192], out[512];
    if (!mgrt_type_name(this__->type__->pTypeName, full, sizeof(full), args, sizeof(args)))
        return System_Type_get_FullName(this__);
    snprintf(out, sizeof(out), "%s[%s]", full, args);
    return il2c_new_string_from_utf8(out);
    //return System_String_Concat_5(
    //    System_Type_ToString_Header,
    //    System_Type_get_FullName(this__));
}

int32_t System_Type_GetHashCode(System_Type* this__)
{
    il2c_assert(this__ != NULL);
    il2c_assert(this__->type__ != NULL);

    return (int32_t)(intptr_t)(this__->type__);
}

bool System_Type_Equals__System_Type(System_Type* this__, System_Type* obj)
{
    il2c_assert(this__ != NULL);
    il2c_assert(this__->type__ != NULL);

    if (obj == NULL)
    {
        return false;
    }

    return this__->type__ == obj->type__;
}

bool System_Type_Equals__System_Object(System_Type* this__, System_Object* obj)
{
    il2c_assert(this__ != NULL);
    il2c_assert(this__->type__ != NULL);

    System_Type* rhs = il2c_isinst(obj, System_Type);
    if (rhs == NULL)
    {
        return false;
    }

    return this__->type__ == rhs->type__;
}

System_String* System_Type_get_FullName(System_Type* this__)
{
    il2c_assert(this__ != NULL);
    il2c_assert(this__->type__ != NULL);
    il2c_assert(this__->type__->pTypeName != NULL);

    /* fix 71: generic copies as .NET names them, "A.List`1[[Int32]]" */
    char full[256], args[192], out[512];
    if (!mgrt_type_name(this__->type__->pTypeName, full, sizeof(full), args, sizeof(args)))
        return il2c_new_string_from_utf8(this__->type__->pTypeName);
    size_t o = (size_t)snprintf(out, sizeof(out), "%s[[", full);
    for (const char* p = args; *p != 0 && o + 4 < sizeof(out); p++)
    {
        if (*p == ',') { out[o++] = ']'; out[o++] = ','; out[o++] = '['; }
        else out[o++] = *p;
    }
    snprintf(out + o, sizeof(out) - o, "]]");
    return il2c_new_string_from_utf8(out);
}

System_Type* System_Type_get_BaseType(System_Type* this__)
{
    il2c_assert(this__ != NULL);
    il2c_assert(this__->type__ != NULL);

    if (this__->type__->baseType == NULL)
    {
        return NULL;
    }

    System_Type* pType = il2c_get_uninitialized_object(System_Type);
    pType->type__ = this__->type__->baseType;

    return pType;
}

/////////////////////////////////////////////////
// VTable and runtime type info declarations

System_Type_VTABLE_DECL__ System_Type_VTABLE__ = {
    0, // Adjustor offset
    (bool(*)(void*, System_Object*))System_Type_Equals__System_Object,
    (void(*)(void*))System_Object_Finalize,
    (int32_t(*)(void*))System_Type_GetHashCode,
    (System_String* (*)(void*))System_Type_ToString,
    (System_Type*(*)(void*))System_Type_get_BaseType,
    (System_String*(*)(void*))System_Type_get_FullName,
    (System_String*(*)(void*))System_Type_get_Name,
    (System_String*(*)(void*))System_Type_get_Namespace,
};

IL2C_RUNTIME_TYPE_BEGIN(
    System_Type,
    "System.Type",
    IL2C_TYPE_REFERENCE,
    sizeof(System_Type),
    System_Object,
    0, 0)
IL2C_RUNTIME_TYPE_END();

// MonoGame Homebrew Toolkit: Type == and != (reference equality first, then Equals(Type)).
bool System_Type_op_Equality__System_Type_System_Type(System_Type* left, System_Type* right)
{
    if (left == right) return true;
    if (left == NULL || right == NULL) return false;
    return System_Type_Equals__System_Type(left, right);
}

bool System_Type_op_Inequality__System_Type_System_Type(System_Type* left, System_Type* right)
{
    return !System_Type_op_Equality__System_Type_System_Type(left, right);
}

/////////////////////////////////////////////////
// MonoGame Homebrew Toolkit (fix 71): Type.Name, Namespace; FullName and ToString of generic types.
// Runtime type names are .NET's for plain and nested types ("A.B+C"); the generic copies
// mgrtlink makes are named "A.List(Int32)". .NET's names: Name "List`1", FullName
// "A.List`1[[...]]" (here with the arguments as the copy names them, without assemblies),
// ToString "A.List`1[...]".

// Writes the name without arguments ("A.List`1+Enumerator") to out; args (if not NULL) gets
// the first argument list ("Int32,String"). Returns whether the name is generic.
static bool mgrt_type_name(const char* name, char* out, size_t size, char* args, size_t args_size)
{
    size_t o = 0, a = 0;
    int depth = 0, count = 0;
    bool generic = false, first_args = true;
    for (const char* p = name; *p != 0; p++)
    {
        char c = *p;
        if (c == '(')
        {
            if (depth == 0) { count = 1; generic = true; }
            depth++;
            if (depth == 1) continue;
        }
        else if (c == ')')
        {
            depth--;
            if (depth == 0)
            {
                o += (size_t)snprintf(out + o, o < size ? size - o : 0, "`%d", count);
                first_args = false;
                continue;
            }
        }
        else if (c == ',' && depth == 1) count++;
        if (depth == 0) { if (o + 1 < size) out[o++] = c; }
        else if (first_args && args != NULL && a + 1 < args_size) args[a++] = c;
    }
    if (o >= size) o = size - 1;
    out[o] = 0;
    if (args != NULL) args[a < args_size ? a : args_size - 1] = 0;
    return generic;
}

System_String* System_Type_get_Name(System_Type* this__)
{
    char full[256];
    il2c_assert(this__ != NULL && this__->type__ != NULL);
    mgrt_type_name(this__->type__->pTypeName, full, sizeof(full), NULL, 0);
    const char* last = full;
    for (const char* p = full; *p != 0; p++)
        if (*p == '.' || *p == '+') last = p + 1;
    return il2c_new_string_from_utf8(last);
}

System_String* System_Type_get_Namespace(System_Type* this__)
{
    char full[256];
    il2c_assert(this__ != NULL && this__->type__ != NULL);
    mgrt_type_name(this__->type__->pTypeName, full, sizeof(full), NULL, 0);
    char* plus = strchr(full, '+');   /* nested: the outermost type's namespace */
    if (plus != NULL) *plus = 0;
    char* dot = strrchr(full, '.');
    if (dot == NULL) return NULL;
    *dot = 0;
    return il2c_new_string_from_utf8(full);
}
