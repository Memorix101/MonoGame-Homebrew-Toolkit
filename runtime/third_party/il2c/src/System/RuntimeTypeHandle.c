////////////////////////////////////////////////////////////////////////////
//
// MonoGame Homebrew Toolkit addition to the IL2C runtime (fix 41): typeof(T).
//
////////////////////////////////////////////////////////////////////////////

#include "il2c_private.h"

System_Type* System_Type_GetTypeFromHandle__System_RuntimeTypeHandle(System_RuntimeTypeHandle handle)
{
    System_Type* pType = il2c_get_uninitialized_object(System_Type);
    pType->type__ = handle.type__;
    return pType;
}

