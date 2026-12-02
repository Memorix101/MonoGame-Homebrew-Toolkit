////////////////////////////////////////////////////////////////////////////
//
// MonoGame Homebrew Toolkit addition to the IL2C runtime (fix 50): System.OverflowException.
//
////////////////////////////////////////////////////////////////////////////

#include "il2c_private.h"

IL2C_CONST_STRING(il2c_overflow_message, L"Arithmetic operation resulted in an overflow.");

il2c_noreturn__ void il2c_throw_overflowexception__(void)
{
    System_OverflowException* ex = il2c_get_uninitialized_object(System_OverflowException);
    System_OverflowException__ctor__System_String(ex, il2c_overflow_message);
    il2c_throw(ex);
}

IL2C_RUNTIME_TYPE_BEGIN(System_OverflowException, "System.OverflowException", IL2C_TYPE_REFERENCE, sizeof(System_OverflowException), System_SystemException, 0, 0)
IL2C_RUNTIME_TYPE_END();
