/* What the parts of the Xbox platform layer need from each other: xbox_system.c (start-up,
 * input, saves) starts the graphics (xbox_gl.c) and the sound (xbox_audio.c). */
#ifndef XBOX_GFX_H
#define XBOX_GFX_H

#include <stdbool.h>

bool xbox_gfx_init(void);
void xbox_gfx_shutdown(void);

void xbox_audio_init(void);
void xbox_audio_shutdown(void);

#endif
