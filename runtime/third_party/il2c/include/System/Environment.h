////////////////////////////////////////////////////////////////////////////
//
// MonoGame Homebrew Toolkit addition to the IL2C runtime (fix 46): System.Environment, the members
// games use (src/System/MgrtNumbers.c).
//
////////////////////////////////////////////////////////////////////////////

#ifndef System_Environment_H__
#define System_Environment_H__

#pragma once

#include <il2c.h>

#ifdef __cplusplus
extern "C" {
#endif

extern /* static */ void System_Environment_Exit__System_Int32(int32_t exitCode);
extern /* static */ int32_t System_Environment_get_TickCount(void);
extern /* static */ int64_t System_Environment_get_TickCount64(void);
extern /* static */ System_String* System_Environment_get_NewLine(void);
extern /* static */ int32_t System_Environment_get_ProcessorCount(void);

#ifdef __cplusplus
}
#endif

#endif
