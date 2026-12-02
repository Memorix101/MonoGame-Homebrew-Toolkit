/* What the Dreamcast system layer (dc_system.c) needs from the graphics backend (dc_pvr.c),
 * which also implements the mgrt_gfx_* functions of mgrt_platform.h. */
#ifndef DC_GFX_H
#define DC_GFX_H

#include <stdbool.h>

bool dc_gfx_init(void);
void dc_gfx_shutdown(void);

/* dc_audio.c */
void dc_audio_init(void);
void dc_audio_shutdown(void);

#endif
