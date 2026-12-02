// MonoGame Homebrew Toolkit: bare single-threaded platform (Dreamcast, PSP, Wii).
// Selected with -DIL2C_RETRO. No threads, no signals, no dynamic loading.

#ifndef IL2C_PRIVATE_RETRO_H__
#define IL2C_PRIVATE_RETRO_H__

#pragma once

#if defined(IL2C_RETRO)

#define IL2C_NO_THREADING
#define IL2C_USE_ITOW

#include "heap.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#include <stdbool.h>
#include <wchar.h>

#include "gcc.h"
#include "strings.h"
#include "no-threading.h"

extern void il2c_sleep(uint32_t milliseconds);

#endif

#endif
