////////////////////////////////////////////////////////////////////////////
//
// IL2C - A translator for ECMA-335 CIL/MSIL to C language.
// Copyright (c) Kouji Matsui (@kozy_kekyo, @kekyo@mastodon.cloud)
//
// Licensed under Apache-v2: https://opensource.org/licenses/Apache-2.0
//
////////////////////////////////////////////////////////////////////////////

#include "il2c_private.h"

/////////////////////////////////////////////////////////////
// System.Array

int32_t System_Array_getLength(System_Array* this__)
{
    il2c_assert(this__ != NULL);
    il2c_assert(this__->vptr0__ == &System_Array_VTABLE__);
    il2c_assert(this__->elementType__ != NULL);
    il2c_assert(this__->Length >= 0);

    return (int32_t)(this__->Length);
}

int32_t System_Array_GetLowerBound__System_Int32(System_Array* this__, int32_t dimension)
{
    il2c_assert(this__ != NULL);
    il2c_assert(this__->vptr0__ == &System_Array_VTABLE__);
    il2c_assert(this__->elementType__ != NULL);
    il2c_assert(this__->Length >= 0);

    // TODO: MD array not implemented.
    if (il2c_unlikely__(dimension != 0))
    {
        il2c_throw_indexoutofrangeexception__();
    }

    // TODO: bind range not implemented.
    return 0;
}

int32_t System_Array_GetUpperBound__System_Int32(System_Array* this__, int32_t dimension)
{
    il2c_assert(this__ != NULL);
    il2c_assert(this__->vptr0__ == &System_Array_VTABLE__);
    il2c_assert(this__->elementType__ != NULL);
    il2c_assert(this__->Length >= 0);

    // TODO: MD array not implemented.
    if (il2c_unlikely__(dimension != 0))
    {
        il2c_throw_indexoutofrangeexception__();
    }

    // TODO: bind range not implemented.
    return (int32_t)(this__->Length - 1);
}

/////////////////////////////////////////////////
// Array special functions

#if defined(IL2C_USE_LINE_INFORMATION)
System_Array* il2c_new_array__(
    IL2C_RUNTIME_TYPE elementType, intptr_t length, const char* pFile, int line)
#else
System_Array* il2c_new_array__(
    IL2C_RUNTIME_TYPE elementType, intptr_t length)
#endif
{
    il2c_assert(elementType != NULL);
    
    if (il2c_unlikely__(length < 0))
    {
        // throw OverflowException
        il2c_assert(0);
    }

    const uintptr_t elementSize = il2c_sizeof__(elementType);
    il2c_assert(elementSize >= 1);

    // -1 is "uint8_t Item[1]"
    const uintptr_t size = (uintptr_t)sizeof(System_Array) + ((uintptr_t)length) * elementSize;
    
#if defined(IL2C_USE_LINE_INFORMATION)
    IL2C_REF_HEADER* pHeader = il2c_get_uninitialized_object_internal__(
        il2c_typeof(System_Array),
        size,
        pFile,
        line);
    IL2C_THREAD_CONTEXT* pThreadContext = il2c_acquire_thread_context__(
        pFile, line);
#else
    IL2C_REF_HEADER* pHeader = il2c_get_uninitialized_object_internal__(
        il2c_typeof(System_Array),
        size);
    IL2C_THREAD_CONTEXT* pThreadContext = il2c_acquire_thread_context__();
#endif

    System_Array* arr = (System_Array*)(pHeader + 1);
    pThreadContext->pTemporaryReferenceAnchor = (System_Object*)arr;

    il2c_assert(arr->vptr0__ == &System_Array_VTABLE__);

    arr->elementType__ = elementType;
    arr->Length = length;

    // Marked instance is initialized. (and will handle by GC)
    il2c_ior(&pHeader->characteristic, IL2C_CHARACTERISTIC_INITIALIZED);

    return arr;
}

/////////////////////////////////////////////////
// VTable and runtime type info declarations

// MonoGame Homebrew Toolkit (fix 59): whether values of a type can hold references. Arrays of
// value types without any (byte[], float[], Vector3[], vertex arrays) were marked element by
// element, which made every collection walk all of them (61 ms per GC on the Dreamcast with a
// few models loaded).
static bool il2c_value_type_has_references__(IL2C_RUNTIME_TYPE type)
{
    const IL2C_MARK_TARGET* pMarkTarget;
    uintptr_t index;
    if (!(type->flags & IL2C_TYPE_VALUE)) return true;
    if ((type->flags & IL2C_TYPE_WITH_MARK_HANDLER) == IL2C_TYPE_WITH_MARK_HANDLER) return true;
    pMarkTarget = (const IL2C_MARK_TARGET*)(type + 1);
    for (index = 0; index < type->markTarget; index++, pMarkTarget++)
    {
        if (pMarkTarget->valueType == NULL) return true;
        if (pMarkTarget->valueType != type && il2c_value_type_has_references__(pMarkTarget->valueType)) return true;
    }
    return false;
}

static void System_Array_MarkHandler__(System_Array* arr)
{
    il2c_assert(arr != NULL);
    il2c_assert(arr->vptr0__ == &System_Array_VTABLE__);

    intptr_t index;
    if (arr->elementType__->flags & IL2C_TYPE_VALUE)
    {
        if (!il2c_value_type_has_references__(arr->elementType__)) return;
        for (index = 0; il2c_likely__(index < arr->Length); index++)
        {
            void* pValue = il2c_array_itemptr__(arr, (uint32_t)(arr->elementType__->bodySize), index);
            il2c_default_mark_handler_for_value_type__(pValue, arr->elementType__);
        }
    }
    else
    {
        for (index = 0; il2c_likely__(index < arr->Length); index++)
        {
            void* pReference = il2c_array_item(arr, void*, index);
            if (pReference != NULL)
            {
                il2c_default_mark_handler_for_objref__(pReference);
            }
        }
    }
}

IL2C_RUNTIME_TYPE_BEGIN(
    System_Array,
    "System.Array",
    IL2C_TYPE_REFERENCE | IL2C_TYPE_VARIABLE | IL2C_TYPE_WITH_MARK_HANDLER,
    0,
    System_Object,
    System_Array_MarkHandler__,
    0)
IL2C_RUNTIME_TYPE_END();

/////////////////////////////////////////////////
// MonoGame Homebrew Toolkit (fix 69): isinst/castclass to an array type: an array whose element
// type is the target's (exact; no array covariance).

void* mgrt_array_isinst(void* pReference, IL2C_RUNTIME_TYPE elementType, bool check)
{
    if (pReference == NULL) return NULL;
    if (il2c_get_header__(pReference)->type == il2c_typeof(System_Array) &&
        ((System_Array*)pReference)->elementType__ == elementType)
        return pReference;
    if (check) il2c_throw_invalidcastexception__();
    return NULL;
}
