/* What psp_system.c needs from the graphics (psp_gu.c) and the sound (psp_audio.c). */
#ifndef PSP_GFX_H
#define PSP_GFX_H

#include <stdbool.h>

bool psp_gfx_init(void);
void psp_gfx_shutdown(void);
void psp_audio_init(void);
void psp_audio_shutdown(void);

#endif
